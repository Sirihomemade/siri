using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ShmApi.OpenApi;

public sealed class EndpointTitleOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (!string.IsNullOrWhiteSpace(operation.Summary)) return;

        var actionName = context.ApiDescription.ActionDescriptor.RouteValues
            .TryGetValue("action", out var routeAction) && !string.IsNullOrWhiteSpace(routeAction)
                ? routeAction
                : context.MethodInfo.Name;
        operation.Summary = System.Text.RegularExpressions.Regex
            .Replace(actionName, "(?<=[a-z0-9])(?=[A-Z])", " ");
        operation.Description ??= $"{context.ApiDescription.HttpMethod} endpoint.";
    }
}
