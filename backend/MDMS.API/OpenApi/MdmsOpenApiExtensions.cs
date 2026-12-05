using Swashbuckle.AspNetCore.SwaggerUI;

namespace MDMS.API.OpenApi;

public static class MdmsOpenApiExtensions
{
    public const string DocumentName = "v1";
    public const string OpenApiJsonRoutePattern = "/openapi/{documentName}.json";
    public const string OpenApiJsonUrl = "/openapi/v1.json";
    public const string SwaggerUiRoutePrefix = "swagger";

    public static IServiceCollection AddMdmsOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi(DocumentName, options =>
        {
            options.AddDocumentTransformer<MdmsOpenApiDocumentTransformer>();
            options.AddOperationTransformer<MdmsOpenApiOperationTransformer>();
            options.AddSchemaTransformer<MdmsOpenApiSchemaTransformer>();
        });

        return services;
    }

    public static WebApplication UseMdmsOpenApi(this WebApplication app)
    {
        var enabled = app.Environment.IsDevelopment()
            || app.Configuration.GetValue<bool>("OpenApi:Enabled");

        if (!enabled)
        {
            return app;
        }

        app.MapOpenApi(OpenApiJsonRoutePattern).AllowAnonymous();

        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint(OpenApiJsonUrl, "MDMS API v1");
            options.RoutePrefix = SwaggerUiRoutePrefix;
            options.DocumentTitle = "MDMS API — Swagger UI";
            options.DocExpansion(DocExpansion.None);
            options.EnableFilter();
            options.DisplayRequestDuration();
            options.EnablePersistAuthorization();
            options.DefaultModelsExpandDepth(1);
        });

        return app;
    }
}
