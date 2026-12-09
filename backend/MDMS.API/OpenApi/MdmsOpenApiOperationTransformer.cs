using System.Text;
using MDMS.Application.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MDMS.API.OpenApi;

internal sealed class MdmsOpenApiOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action)
        {
            return Task.CompletedTask;
        }

        var controllerName = action.ControllerName;
        var actionName = action.ActionName;
        var metadata = action.EndpointMetadata;
        var isAllowAnonymous = metadata.OfType<IAllowAnonymous>().Any();

        var doc = MdmsEndpointDocumentationCatalog.Get(controllerName, actionName);

        // 1. Functional group tag
        operation.Tags = new HashSet<OpenApiTagReference>
        {
            new(doc.Tag, context.Document)
        };

        // 2. Summary & Description + Authorization metadata
        operation.Summary = doc.Summary;
        operation.Description = BuildDescription(doc.Description, controllerName, metadata, isAllowAnonymous);

        // 3. Security & Standard Auth Error Responses
        ApplySecurity(operation, context, metadata, isAllowAnonymous);

        // 4. Parameter descriptions
        ApplyParameterDocs(operation, doc.ParameterDescriptions);

        // 5. Request body (multipart CSV upload or JSON example)
        ApplyRequestBodyDocs(operation, doc);

        // 6. Binary download responses (PDF / CSV) or JSON response example
        ApplyResponseDocs(operation, context, doc);

        return Task.CompletedTask;
    }

    private static string BuildDescription(
        string baseDescription,
        string controllerName,
        IList<object> metadata,
        bool isAllowAnonymous)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(baseDescription))
        {
            sb.AppendLine(baseDescription.Trim());
            sb.AppendLine();
        }

        sb.Append("**Access & Scope:** ");
        if (string.Equals(controllerName, "InternalRealtime", StringComparison.OrdinalIgnoreCase))
        {
            sb.Append("Internal service-to-service endpoint (`X-MDMS-Internal-Key` header required). Ordinary JWT Bearer tokens are not accepted.");
            return sb.ToString();
        }

        if (isAllowAnonymous)
        {
            sb.Append("Public (`[AllowAnonymous]`). No Bearer token required.");
            return sb.ToString();
        }

        var policies = metadata
            .OfType<IAuthorizeData>()
            .Select(a => a.Policy)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var effectivePolicy = policies.LastOrDefault();
        sb.Append(effectivePolicy switch
        {
            MdmsPolicies.EnterpriseAdminOnly =>
                "Requires JWT Bearer token with role `EnterpriseAdmin` (organization-wide access).",
            MdmsPolicies.AdminOrZoneAdmin =>
                "Requires JWT Bearer token with role `EnterpriseAdmin` (all zones) or `ZoneAdmin` (restricted to assigned `ZoneId`).",
            MdmsPolicies.ConsumerOnly =>
                "Requires JWT Bearer token with role `Consumer` (restricted to own records).",
            MdmsPolicies.AuthenticatedUser =>
                "Requires JWT Bearer token (`EnterpriseAdmin`, `ZoneAdmin`, or `Consumer`). `ZoneAdmin` is scoped to assigned zone; `Consumer` is scoped to own records.",
            _ =>
                "Requires valid active JWT Bearer token (`[Authorize]`)."
        });

        return sb.ToString();
    }

    private static void ApplySecurity(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        IList<object> metadata,
        bool isAllowAnonymous)
    {
        if (isAllowAnonymous)
        {
            operation.Security?.Clear();
            return;
        }

        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(MdmsOpenApiDocumentTransformer.BearerSchemeId, context.Document)] = []
        });

        operation.Responses ??= new OpenApiResponses();

        if (!operation.Responses.ContainsKey("401"))
        {
            operation.Responses["401"] = new OpenApiResponse
            {
                Description = "Unauthorized. Missing, expired, revoked, or inactive-account JWT Bearer token.",
                Content = CreateProblemJsonContent(context)
            };
        }

        var hasPolicy = metadata.OfType<IAuthorizeData>().Any(a => !string.IsNullOrWhiteSpace(a.Policy));
        if (hasPolicy && !operation.Responses.ContainsKey("403"))
        {
            operation.Responses["403"] = new OpenApiResponse
            {
                Description = "Forbidden. Authenticated user's role or zone/ownership scope does not permit this operation.",
                Content = CreateProblemJsonContent(context)
            };
        }
    }

    private static Dictionary<string, OpenApiMediaType> CreateProblemJsonContent(OpenApiOperationTransformerContext context)
    {
        return new Dictionary<string, OpenApiMediaType>
        {
            ["application/problem+json"] = new OpenApiMediaType
            {
                Schema = new OpenApiSchemaReference("ProblemDetails", context.Document)
            }
        };
    }

    private static void ApplyParameterDocs(
        OpenApiOperation operation,
        IReadOnlyDictionary<string, string>? paramDocs)
    {
        if (operation.Parameters is null || paramDocs is null || paramDocs.Count == 0)
        {
            return;
        }

        foreach (var param in operation.Parameters)
        {
            if (param is OpenApiParameter concrete &&
                concrete.Name is not null &&
                paramDocs.TryGetValue(concrete.Name, out var desc) &&
                string.IsNullOrWhiteSpace(concrete.Description))
            {
                concrete.Description = desc;
            }
        }
    }

    private static void ApplyRequestBodyDocs(OpenApiOperation operation, EndpointDocEntry doc)
    {
        if (operation.RequestBody is not OpenApiRequestBody concreteBody)
        {
            return;
        }

        if (doc.IsMultipartCsvUpload)
        {
            concreteBody.Required = true;
            concreteBody.Description ??= "CSV file upload (`multipart/form-data`, `.csv` / `text/csv`, max 2 MB).";
            concreteBody.Content ??= new Dictionary<string, OpenApiMediaType>();
            concreteBody.Content["multipart/form-data"] = new OpenApiMediaType
            {
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Properties = new Dictionary<string, IOpenApiSchema>
                    {
                        ["file"] = new OpenApiSchema
                        {
                            Type = JsonSchemaType.String,
                            Format = "binary",
                            Description = "UTF-8 CSV file (`.csv`, max 2 MB)."
                        }
                    },
                    Required = new HashSet<string> { "file" }
                }
            };
            return;
        }

        if (doc.RequestExample is not null &&
            concreteBody.Content is not null &&
            concreteBody.Content.TryGetValue("application/json", out var jsonMediaType))
        {
            jsonMediaType.Example ??= doc.RequestExample.DeepClone();
        }
    }

    private static void ApplyResponseDocs(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        EndpointDocEntry doc)
    {
        if (operation.Responses is null)
        {
            return;
        }

        if (doc.BinaryMimeTypes is { Count: > 0 } &&
            operation.Responses.TryGetValue("200", out var okResponse) &&
            okResponse is OpenApiResponse concreteOk)
        {
            concreteOk.Description = doc.BinaryDescription ?? "Binary file download (`Content-Disposition: attachment`).";
            concreteOk.Headers ??= new Dictionary<string, IOpenApiHeader>();
            concreteOk.Headers["Content-Disposition"] = new OpenApiHeader
            {
                Description = doc.ContentDispositionExample ?? "Attachment filename header, e.g. `attachment; filename=\"export.csv\"`.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String }
            };

            var binaryContent = new Dictionary<string, OpenApiMediaType>();
            foreach (var mimeType in doc.BinaryMimeTypes)
            {
                binaryContent[mimeType] = new OpenApiMediaType
                {
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Format = "binary"
                    }
                };
            }

            concreteOk.Content = binaryContent;
            return;
        }

        if (doc.ResponseExample is not null)
        {
            var successKey = operation.Responses.ContainsKey("201") ? "201" : "200";
            if (operation.Responses.TryGetValue(successKey, out var successResp) &&
                successResp is OpenApiResponse concreteSuccess &&
                concreteSuccess.Content is not null &&
                concreteSuccess.Content.TryGetValue("application/json", out var jsonMedia))
            {
                jsonMedia.Example ??= doc.ResponseExample.DeepClone();
            }
        }
    }
}
