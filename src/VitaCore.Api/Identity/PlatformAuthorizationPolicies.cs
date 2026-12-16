using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
namespace VitaCore.Api.Identity;
public static class PlatformAuthorizationPolicies
{
    public const string PlatformOwner = "platform.owner";
    public static void AddPlatformPolicies(this IServiceCollection services)
    {
        services.AddAuthorization(options=>options.AddPolicy(PlatformOwner,policy=>policy.RequireAuthenticatedUser().RequireAssertion(context=>
            context.Resource is HttpContext http &&
            http.Items[typeof(PlatformOperatorContext).FullName!] is PlatformOperatorContext operatorContext &&
            operatorContext.RoleCode=="PLATFORM_OWNER")));
    }
}
