using FeeLedger.Api.Features.Payments;
using FeeLedger.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using Scalar.AspNetCore;
using StackExchange.Redis;

// Container health check without curl in the image: `dotnet FeeLedger.Api.dll --healthcheck`.
if (args.Contains("--healthcheck"))
{
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    var port = Environment.GetEnvironmentVariable("HEALTHCHECK_PORT") ?? "8080";
    try
    {
        using var response = await http.GetAsync(new Uri($"http://127.0.0.1:{port}/health/live"));
        return response.IsSuccessStatusCode ? 0 : 1;
    }
    catch (HttpRequestException)
    {
        return 1;
    }
    catch (TaskCanceledException)
    {
        return 1;
    }
}

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// One JSON object per log line outside development, with the request id from the logging scope.
if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o =>
    {
        o.IncludeScopes = true;
        o.UseUtcTimestamp = true;
        o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
    });
}

var postgres = config.GetConnectionString("Postgres")
               ?? throw new InvalidOperationException("ConnectionStrings:Postgres is not configured.");
builder.Services.AddDbContext<LedgerDbContext>(o => o
    .UseNpgsql(postgres)
    .UseSnakeCaseNamingConvention());

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
{
    var options = ConfigurationOptions.Parse(config.GetConnectionString("Redis") ?? "localhost:6379");
    options.AbortOnConnectFail = false;
    return ConnectionMultiplexer.Connect(options);
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<PaymentService>();
builder.Services.AddSingleton<RedisCache>();
builder.Services.AddScoped<DemoDataSeeder>();
builder.Services.AddWriteRateLimiting(config);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(o =>
    {
        // Malformed JSON or wrong types (e.g. "12.5" for a whole-taka amount) use the same error shape as everything else.
        o.InvalidModelStateResponseFactory = ctx =>
        {
            // Only JSON paths ("$.amount") name a field; anything else means the body itself is missing or unreadable.
            var fields = ctx.ModelState.Where(x => x.Value?.Errors.Count > 0 && x.Key.StartsWith("$.", StringComparison.Ordinal)).ToList();
            var errors = fields.Count > 0
                ? fields.ToDictionary(x => x.Key[2..], _ => InvalidValue)
                : new Dictionary<string, string[]> { ["body"] = ["The request body is missing or is not valid JSON."] };
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Some fields are invalid.",
                Type = "urn:feeledger:VALIDATION_FAILED"
            };
            problem.Extensions["code"] = "VALIDATION_FAILED";
            problem.Extensions["errors"] = errors;
            problem.Extensions["requestId"] = ctx.HttpContext.TraceIdentifier;
            return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
        };
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "Student Fee & Due Ledger API", Version = "v1" });
    o.SupportNonNullableReferenceTypes();
    o.UseAllOfToExtendReferenceSchemas(); // lets a nullable reference ("ReversalDto?") be marked nullable
    o.SchemaFilter<ResponsePropertiesRequiredFilter>();
});

var origins = (config["Cors:Origins"] ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    if (origins.Contains("*")) p.AllowAnyOrigin();
    else p.WithOrigins(origins);
    p.AllowAnyHeader().AllowAnyMethod();
}));

var app = builder.Build();

app.UseRequestId();
app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseCors();
app.UseRateLimiter();
// OpenAPI document from Swashbuckle, rendered by Scalar at /scalar/v1.
app.UseSwagger(o =>
{
    o.RouteTemplate = "openapi/{documentName}.json";
    // Lets the API reference show runnable examples with the real host (e.g. curl http://localhost:8080/branches).
    o.PreSerializeFilters.Add((doc, req) => doc.Servers = [new OpenApiServer { Url = $"{req.Scheme}://{req.Host.Value}" }]);
});
app.MapScalarApiReference(o =>
{
    o.WithTitle("Student Fee & Due Ledger API");
    o.HideDeveloperTools();
    o.DotNetFlag = false;
    o.DisableAgent();
    o.DisableMcp();
    o.DisableTelemetry();
});
app.MapGet("/", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();
app.MapControllers();

// Liveness: the process is up. Readiness: it can serve traffic (database reachable; Redis is optional).
app.MapGet("/health/live", () => Results.Json(new { status = "ok" })).WithTags("Health");
var ready = async (LedgerDbContext db, IConnectionMultiplexer redis, CancellationToken ct) =>
{
    var dbOk = await db.Database.CanConnectAsync(ct);
    return Results.Json(new { status = dbOk ? "ok" : "unavailable", database = dbOk, redis = redis.IsConnected },
        statusCode: dbOk ? 200 : 503);
};
app.MapGet("/health/ready", ready).WithTags("Health");
app.MapGet("/health", ready).WithTags("Health");

if (config.GetValue("Database:MigrateOnStartup", true))
{
    await DatabaseMigrator.MigrateAsync(app.Services);
}

if (config.GetValue("Seed:DemoData", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedIfEmptyAsync();
}

await app.RunAsync();
return 0;

public partial class Program
{
    private static readonly string[] InvalidValue = ["This value is not valid."];
}
