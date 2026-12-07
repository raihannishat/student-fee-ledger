using System.Reflection;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace FeeLedger.Api.Infrastructure;

/// <summary>
/// Every property of a response type is always present in the JSON (null when empty), so it is marked
/// required. Generated clients then get exact types (e.g. <c>reversal: ReversalDto | null</c>, not optional).
/// Request types are left as they are: their fields are validated by the API with readable messages.
/// </summary>
public class ResponsePropertiesRequiredFilter : ISchemaFilter
{
    public void Apply(OpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema.Properties.Count == 0 || context.Type.Name.EndsWith("Request", StringComparison.Ordinal)) return;
        if (context.Type.Namespace?.StartsWith("FeeLedger", StringComparison.Ordinal) != true) return;

        foreach (var name in schema.Properties.Keys) schema.Required.Add(name);
    }
}
