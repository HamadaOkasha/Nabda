using Microsoft.AspNetCore.Builder;
using System.IO;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// Answers unknown addresses of the Angular client with its index page. Call before UseStaticFiles.
    /// </summary>
    public static class SpaFallbackConfigurer
    {
        public static void Use(IApplicationBuilder app)
        {
            app.Use(async (context, next) =>
            {
                await next();

                var path = context.Request.Path.Value;
                if (context.Response.StatusCode == 404
                    && !Path.HasExtension(path)
                    && !context.Request.Path.StartsWithSegments("/api")) // The API answers for itself
                {
                    context.Request.Path = "/index.html";
                    await next();
                }
            });
        }
    }
}
