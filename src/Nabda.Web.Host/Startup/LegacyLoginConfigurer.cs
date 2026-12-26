using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Nabda.Authorization.Accounts;
using Nabda.Controllers;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// TEMPORARY: the old login, which names accounts and clinics and ignores the protections of the new one,
    /// answers 404 unless App:LegacyLoginEnabled is true. Remove with it once the client has moved.
    /// </summary>
    public static class LegacyLoginConfigurer
    {
        /// <summary>Goes after routing, so that every spelling of a path is covered.</summary>
        public static void Use(IApplicationBuilder app, IConfiguration configuration)
        {
            app.Use((context, next) =>
            {
                if (IsLegacyLogin(context.GetEndpoint()) && !configuration.GetValue<bool>("App:LegacyLoginEnabled"))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                }

                return next();
            });
        }

        private static bool IsLegacyLogin(Endpoint endpoint)
        {
            var action = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>()?.MethodInfo;

            return action != null &&
                   (action.DeclaringType == typeof(TokenAuthController) && action.Name == nameof(TokenAuthController.Authenticate) ||
                    action.DeclaringType == typeof(AccountAppService) && action.Name == nameof(AccountAppService.IsTenantAvailable));
        }
    }
}
