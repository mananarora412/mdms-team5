using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MDMS.API.OpenApi;

internal sealed class MdmsOpenApiSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;

        if (type == typeof(DateOnly) || type == typeof(DateOnly?))
        {
            schema.Format = "date";
            if (schema.Examples is null or { Count: 0 })
            {
                schema.Examples = [JsonValue.Create("2026-03-01")];
            }
        }
        else if (type == typeof(Microsoft.AspNetCore.Mvc.ProblemDetails))
        {
            schema.Description ??= "RFC 7807 ProblemDetails error response. Business and auth errors include an `errorCode` extension property.";
        }
        else if (type == typeof(Microsoft.AspNetCore.Mvc.ValidationProblemDetails))
        {
            schema.Description ??= "RFC 7807 ValidationProblemDetails response containing field-level validation errors in `errors`.";
        }

        return Task.CompletedTask;
    }
}
