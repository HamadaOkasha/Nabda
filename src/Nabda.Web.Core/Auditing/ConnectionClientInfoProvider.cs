using Abp.AspNetCore.Mvc.Auditing;
using Microsoft.AspNetCore.Http;

namespace Nabda.Auditing
{
    /// <summary>
    /// ABP's provider believes X-Forwarded-For and X-Real-IP from any caller. This one takes the client address
    /// from the connection only, where the forwarded headers of known proxies have already been applied.
    /// </summary>
    public class ConnectionClientInfoProvider : HttpContextClientInfoProvider
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public ConnectionClientInfoProvider(IHttpContextAccessor httpContextAccessor)
            : base(httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        protected override string GetClientIpAddress()
        {
            var address = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress;
            if (address == null)
            {
                return null;
            }

            return (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        }
    }
}
