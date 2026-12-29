using Abp.Runtime.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Web;
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// Fixed window request limits, read from the RateLimiting section.
    /// </summary>
    public static class RateLimitingConfigurer
    {
        /// <summary>
        /// Registers the limiter. A global limit applies per signed-in user, or per client IP for anonymous
        /// callers. Path groups add a stricter limit per client IP.
        /// </summary>
        public static void Configure(IServiceCollection services, IConfiguration configuration)
        {
            var limiters = new[]
            {
                // Path groups come first, so a request they reject does not use up the global limit.
                // To limit another part of the API, add a line here and its RateLimiting settings.
                // Refresh and Logout need the cookie, and everyone in a clinic shares one IP, so they have their own limit
                CreatePathLimiter(configuration, "Refresh", path => IsSessionPath(path)),
                CreatePathLimiter(configuration, "TokenAuth", path => path.StartsWithSegments("/api/TokenAuth") && !IsSessionPath(path)),
                CreatePathLimiter(configuration, "PasswordReset", path => path.StartsWithSegments("/api/PasswordReset")),
                // Both ask for the password of the signed-in user, which could be guessed there
                CreatePathLimiter(configuration, "ChangePassword", path => path.StartsWithSegments("/api/services/app/Profile/ChangePassword")
                    || path.StartsWithSegments("/api/services/app/User/ResetPassword")
                    || path.StartsWithSegments("/api/services/app/OfflineDevice/RecoverKey")),
                CreatePathLimiter(configuration, "DoctorRegistration", path => path.StartsWithSegments("/api/services/app/DoctorRegistration")),
                CreateGlobalLimiter(configuration)
            };

            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                options.GlobalLimiter = PartitionedRateLimiter.CreateChained(limiters);
                options.OnRejected = OnRejected;
            });
        }

        private static PartitionedRateLimiter<HttpContext> CreateGlobalLimiter(IConfiguration configuration)
        {
            var limit = GetLimit(configuration, "Global");

            return PartitionedRateLimiter.Create<HttpContext, string>(context =>
                IsExempt(context)
                    ? RateLimitPartition.GetNoLimiter("")
                    : RateLimitPartition.GetFixedWindowLimiter(GetUserOrIp(context), _ => limit));
        }

        private static bool IsSessionPath(PathString path)
        {
            return path.StartsWithSegments("/api/TokenAuth/Refresh") || path.StartsWithSegments("/api/TokenAuth/Logout");
        }

        private static PartitionedRateLimiter<HttpContext> CreatePathLimiter(IConfiguration configuration, string group, Func<PathString, bool> applies)
        {
            return CreateIpLimiter(configuration, group, context => applies(context.Request.Path));
        }

        /// <summary>A limit per client IP, read from RateLimiting:{group}.</summary>
        internal static PartitionedRateLimiter<HttpContext> CreateIpLimiter(IConfiguration configuration, string group, Func<HttpContext, bool> applies)
        {
            var limit = GetLimit(configuration, group);

            return PartitionedRateLimiter.Create<HttpContext, string>(context =>
                applies(context)
                    ? RateLimitPartition.GetFixedWindowLimiter(GetIp(context), _ => limit)
                    : RateLimitPartition.GetNoLimiter(""));
        }

        private static FixedWindowRateLimiterOptions GetLimit(IConfiguration configuration, string group)
        {
            var permitLimit = configuration.GetValue<int>($"RateLimiting:{group}:PermitLimit");
            var windowSeconds = configuration.GetValue<int>($"RateLimiting:{group}:WindowSeconds");

            if (permitLimit <= 0 || windowSeconds <= 0)
            {
                throw new InvalidOperationException(
                    $"RateLimiting:{group} needs a PermitLimit and a WindowSeconds greater than zero.");
            }

            return new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(windowSeconds)
            };
        }

        private static bool IsExempt(HttpContext context)
        {
            return context.Request.Path.StartsWithSegments("/health");
        }

        private static string GetUserOrIp(HttpContext context)
        {
            var userId = context.User.Claims.FirstOrDefault(c => c.Type == AbpClaimTypes.UserId);
            if (userId == null)
            {
                return "ip:" + GetIp(context);
            }

            var tenantId = context.User.Claims.FirstOrDefault(c => c.Type == AbpClaimTypes.TenantId);
            return "user:" + tenantId?.Value + ":" + userId.Value;
        }

        private static string GetIp(HttpContext context)
        {
            return ClientAddresses.GetKey(context.Connection.RemoteIpAddress);
        }

        internal static ValueTask OnRejected(OnRejectedContext context, CancellationToken cancellationToken)
        {
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                context.HttpContext.Response.Headers["Retry-After"] =
                    ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            }

            return default(ValueTask);
        }
    }
}
