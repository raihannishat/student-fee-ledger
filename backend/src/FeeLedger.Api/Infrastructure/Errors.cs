using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace FeeLedger.Api.Infrastructure;

/// <summary>
/// A failure the client can act on. Rendered as RFC 7807 problem details with a stable
/// machine-readable <see cref="Code"/> so the UI can show its own wording.
/// </summary>
public class ApiException(int status, string code, string message,
    IDictionary<string, string[]>? errors = null, IDictionary<string, object?>? details = null) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public IDictionary<string, string[]>? Errors { get; } = errors;
    public IDictionary<string, object?>? Details { get; } = details;

    public static ApiException NotFound(string what) =>
        new(StatusCodes.Status404NotFound, "NOT_FOUND", $"{what} was not found.");

    public static ApiException Validation(string field, string message) =>
        new(StatusCodes.Status400BadRequest, "VALIDATION_FAILED", message,
            new Dictionary<string, string[]> { [field] = [message] });
}

public class ValidationErrors
{
    private readonly Dictionary<string, List<string>> _errors = new();

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var list)) _errors[field] = list = [];
        list.Add(message);
    }

    public void ThrowIfAny()
    {
        if (_errors.Count == 0) return;
        throw new ApiException(StatusCodes.Status400BadRequest, "VALIDATION_FAILED",
            "Some fields are invalid.", _errors.ToDictionary(x => x.Key, x => x.Value.ToArray()));
    }
}

public class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, message, errors) = exception switch
        {
            ApiException api => (api.Status, api.Code, api.Message, api.Errors),
            BadHttpRequestException => (400, "BAD_REQUEST", "The request could not be read.", null),
            _ => (500, "INTERNAL_ERROR", "Something went wrong on the server.", (IDictionary<string, string[]>?)null)
        };
        var details = (exception as ApiException)?.Details;

        if (status >= 500) logger.LogError(exception, "Unhandled error");

        var problem = new ProblemDetails { Status = status, Title = message, Type = $"urn:feeledger:{code}" };
        problem.Extensions["code"] = code;
        problem.Extensions["requestId"] = httpContext.TraceIdentifier;
        if (errors is not null) problem.Extensions["errors"] = errors;
        foreach (var (key, value) in details ?? new Dictionary<string, object?>()) problem.Extensions[key] = value;

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(problem, (System.Text.Json.JsonSerializerOptions?)null,
            "application/problem+json", cancellationToken);
        return true;
    }
}

public static class PostgresErrors
{
    public static bool IsUniqueViolation(Exception ex, string? constraint = null) =>
        Find(ex) is { SqlState: PostgresErrorCodes.UniqueViolation } pg
        && (constraint is null || pg.ConstraintName == constraint);

    public static bool IsDuplicateDatabase(Exception ex) =>
        Find(ex) is { SqlState: PostgresErrorCodes.DuplicateDatabase or PostgresErrorCodes.UniqueViolation };

    private static PostgresException? Find(Exception? ex)
    {
        while (ex is not null)
        {
            if (ex is PostgresException pg) return pg;
            ex = ex.InnerException;
        }
        return null;
    }
}
