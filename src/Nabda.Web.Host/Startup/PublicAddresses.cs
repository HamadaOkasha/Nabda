using Abp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Nabda.Configuration;
using System;
using System.Linq;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// The addresses in appsettings.json are those of a developer's machine. In production they would let pages on the
    /// visitor's own computer call the API with a session, and put dead links in messages to patients.
    /// </summary>
    public static class PublicAddresses
    {
        private static readonly string[] Required = { "App:ServerRootAddress", "App:ClientRootAddress", "App:CorsOrigins" };

        private static readonly string[] Optional = { "App:PortalOrigins", "App:PatientOrigins" };

        /// <exception cref="AbpInitializationException">In production, if one is missing or on this machine.</exception>
        public static void Check(IConfiguration configuration, IWebHostEnvironment environment)
        {
            // Not Staging: docker/ng runs as Staging on localhost
            if (!environment.IsProduction())
            {
                return;
            }

            foreach (var key in Required)
            {
                Check(key, configuration.GetRequired(key));
            }

            foreach (var key in Optional)
            {
                Check(key, configuration[key] ?? "");
            }
        }

        private static void Check(string key, string addresses)
        {
            foreach (var address in addresses.Split(',').Select(a => a.Trim()).Where(a => a.Length > 0))
            {
                if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.IsLoopback)
                {
                    throw new AbpInitializationException(
                        $"Configuration value '{key}' must hold public addresses in production, not '{address}'. " +
                        $"Set it with the environment variable '{key.Replace(":", "__")}'.");
                }
            }
        }
    }
}
