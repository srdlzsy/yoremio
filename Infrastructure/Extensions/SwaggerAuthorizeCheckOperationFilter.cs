using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

public sealed class SwaggerAuthorizeCheckOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var method = context.MethodInfo;
        var hasAuthorize = method.IsDefined(typeof(AuthorizeAttribute), true)
            || (method.DeclaringType?.IsDefined(typeof(AuthorizeAttribute), true) ?? false);
        var anonymous = method.IsDefined(typeof(AllowAnonymousAttribute), true)
            || (method.DeclaringType?.IsDefined(typeof(AllowAnonymousAttribute), true) ?? false);
        if (!hasAuthorize || anonymous) return;
        operation.Security ??= new List<OpenApiSecurityRequirement>();
        var bearer = new OpenApiSecuritySchemeReference("Bearer", context.Document);
        operation.Security.Add(new OpenApiSecurityRequirement { [bearer] = new List<string>() });
    }
}
