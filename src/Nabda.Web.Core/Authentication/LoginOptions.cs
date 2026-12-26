using Microsoft.Extensions.Configuration;
using Nabda.Authorization.Login;
using System;
using System.Globalization;
using System.Linq;

namespace Nabda.Authentication
{
    /// <summary>The login settings of the App section.</summary>
    public class LoginOptions
    {
        private const string FailureDelayKey = "App:LoginFailureDelayMilliseconds";

        /// <summary>Failed logins are answered on a multiple of this, so that their timing says nothing.</summary>
        public TimeSpan FailureDelay { get; private set; }

        /// <summary>The sites that may refresh and end a portal session.</summary>
        public string[] PortalOrigins { get; private set; }

        /// <summary>The same for a patient session.</summary>
        public string[] PatientOrigins { get; private set; }

        /// <summary>
        /// App:PortalOrigins and App:PatientOrigins are comma-separated. In Development a missing one is
        /// App:CorsOrigins; elsewhere it allows nothing.
        /// </summary>
        public static LoginOptions Create(IConfiguration configuration, bool isDevelopment)
        {
            var delay = int.Parse(configuration[FailureDelayKey] ?? "2000", CultureInfo.InvariantCulture);
            if (delay <= 0)
            {
                throw new InvalidOperationException(FailureDelayKey + " must be greater than zero.");
            }

            var fallback = isDevelopment ? configuration["App:CorsOrigins"] : null;

            return new LoginOptions
            {
                FailureDelay = TimeSpan.FromMilliseconds(delay),
                PortalOrigins = Split(configuration["App:PortalOrigins"] ?? fallback),
                PatientOrigins = Split(configuration["App:PatientOrigins"] ?? fallback)
            };
        }

        /// <summary>A request without an Origin header is refused: browsers send one with every POST.</summary>
        public bool Allows(LoginClient client, string origin)
        {
            var allowed = client == LoginClient.Patient ? PatientOrigins : PortalOrigins;

            return allowed.Contains(origin, StringComparer.OrdinalIgnoreCase);
        }

        private static string[] Split(string origins)
        {
            return (origins ?? "")
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(o => o.Trim().TrimEnd('/'))
                .Where(o => o.Length > 0)
                .ToArray();
        }
    }
}
