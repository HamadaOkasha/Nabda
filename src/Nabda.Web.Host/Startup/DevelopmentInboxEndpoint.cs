using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nabda.Notifications;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// GET /dev/inbox shows the last fake messages. It holds OTP codes, so it exists in Development only.
    /// </summary>
    public static class DevelopmentInboxEndpoint
    {
        public static void Map(IEndpointRouteBuilder endpoints, IWebHostEnvironment env)
        {
            if (!env.IsDevelopment())
            {
                return;
            }

            endpoints.MapGet("/dev/inbox", context => context.Response.WriteAsJsonAsync(
                context.RequestServices.GetRequiredService<DevelopmentInbox>().GetAll()));
        }
    }
}
