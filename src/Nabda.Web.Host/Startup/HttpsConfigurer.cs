using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Linq;
using System.Net;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// HTTPS redirection, HSTS and the forwarded headers of a TLS-terminating proxy.
    /// </summary>
    public static class HttpsConfigurer
    {
        /// <summary>
        /// Registers the options used by <see cref="Use"/>.
        /// </summary>
        public static void Configure(IServiceCollection services, IConfiguration configuration)
        {
            services.AddHttpsRedirection(options => options.HttpsPort = configuration.GetValue("App:HttpsPort", 443));

            var knownProxies = GetKnownProxies(configuration);

            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

                // No hop limit: every hop is checked against the known proxies
                options.ForwardLimit = null;

                // Drop the loopback defaults: only the configured proxies are trusted
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();

                foreach (var proxy in knownProxies)
                {
                    options.KnownProxies.Add(proxy);
                }
            });
        }

        /// <summary>
        /// Must come before any middleware that reads the client address or the request scheme.
        /// </summary>
        public static void Use(IApplicationBuilder app, IWebHostEnvironment env, IConfiguration configuration)
        {
            // With no known proxy the middleware would trust every caller, so it is left out
            if (GetKnownProxies(configuration).Any())
            {
                app.UseForwardedHeaders();
            }

            if (env.IsDevelopment() || !configuration.GetValue("App:HttpsRedirection", true))
            {
                return;
            }

            // Health probes usually call the process directly over plain HTTP
            app.UseWhen(
                context => !context.Request.Path.StartsWithSegments("/health"),
                branch =>
                {
                    branch.UseHsts();
                    branch.UseHttpsRedirection();
                });
        }

        private static IPAddress[] GetKnownProxies(IConfiguration configuration)
        {
            return (configuration["App:KnownProxies"] ?? "")
                .Split(",", StringSplitOptions.RemoveEmptyEntries)
                .Select(ParseProxy)
                .ToArray();
        }

        private static IPAddress ParseProxy(string value)
        {
            IPAddress address;
            if (!IPAddress.TryParse(value.Trim(), out address))
            {
                throw new InvalidOperationException($"App:KnownProxies has a value that is not an IP address: '{value}'.");
            }

            return address;
        }
    }
}
