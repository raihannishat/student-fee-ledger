using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using FeeLedger.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FeeLedger.Api.Infrastructure;

public static partial class HttpPipeline
{
    public const string RequestIdHeader = "X-Request-Id";
    public const string WritePolicy = "writes";

    /// <summary>
    /// Every request gets an id: the caller's X-Request-Id if it is sane, otherwise a new UUIDv7.
    /// It is echoed in the response, put on every log line of the request, and included in error bodies,
    /// so a cashier's error message can be matched to the server log.
    /// </summary>
    public static IApplicationBuilder UseRequestId(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            var incoming = http.Request.Headers[RequestIdHeader].ToString();
            var id = SafeRequestId().IsMatch(incoming) ? incoming : Uuid7.NewGuid().ToString();
            http.TraceIdentifier = id;
            // OnStarting, because the exception handler clears headers set earlier.
            http.Response.OnStarting(() =>
            {
                http.Response.Headers[RequestIdHeader] = id;
                return Task.CompletedTask;
            });

            var logger = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("FeeLedger.Request");
            using (logger.BeginScope(new Dictionary<string, object> { ["RequestId"] = id }))
            {
                await next();
            }
        });

    /// <summary>
    /// Defensive headers for a JSON API. The API reference page loads Scalar's script from a CDN,
    /// so it gets a looser policy than the API itself.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            http.Response.OnStarting(() =>
            {
                ApplySecurityHeaders(http);
                return Task.CompletedTask;
            });
            await next();
        });

    private static void ApplySecurityHeaders(HttpContext http)
    {
        var headers = http.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        headers["Content-Security-Policy"] = http.Request.Path.StartsWithSegments("/scalar")
            ? "default-src 'self'; script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net; " +
              "style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://fonts.scalar.com; " +
              "font-src 'self' data: https://fonts.scalar.com; img-src 'self' data: https:; " +
              "connect-src 'self'; frame-ancestors 'none'"
            : "default-src 'none'; frame-ancestors 'none'";
    }

    /// <summary>
    /// Limits how fast one client (IP) can call endpoints that change data. Reads are not limited.
    /// The limit is generous on purpose: several counters of a branch can share one public IP in admission season.
    /// Set RateLimiting:WritesPerMinute to 0 to turn it off (e.g. for load tests).
    /// </summary>
    public static IServiceCollection AddWriteRateLimiting(this IServiceCollection services, IConfiguration config)
    {
        var permits = config.GetValue("RateLimiting:WritesPerMinute", 1200);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(WritePolicy, http => permits <= 0
                ? RateLimitPartition.GetNoLimiter("off")
                : RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permits,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
            o.OnRejected = async (ctx, ct) =>
            {
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    ctx.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many requests. Please wait a moment and try again.",
                    Type = "urn:feeledger:RATE_LIMITED"
                };
                problem.Extensions["code"] = "RATE_LIMITED";
                problem.Extensions["requestId"] = ctx.HttpContext.TraceIdentifier;
                await ctx.HttpContext.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null,
                    "application/problem+json", ct);
            };
        });
        return services;
    }

    [GeneratedRegex("^[A-Za-z0-9._:-]{1,64}$")]
    private static partial Regex SafeRequestId();
}
