using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace MiddleCsharp.Bookings.Presentation.Swagger;

/// <summary>
/// Marks only the operations that actually require a token with the Bearer scheme,
/// so anonymous endpoints are not advertised as protected in the OpenAPI document.
/// </summary>
internal sealed class AuthorizeOperationFilter : IOperationFilter
{
    private const string SchemeName = "Bearer";

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;

        if (metadata.OfType<IAllowAnonymous>().Any() || !metadata.OfType<IAuthorizeData>().Any())
        {
            return;
        }

        operation.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(SchemeName, context.Document)] = []
            }
        ];
    }
}
