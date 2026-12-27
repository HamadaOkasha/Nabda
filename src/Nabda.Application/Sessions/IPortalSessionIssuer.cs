using Nabda.Authorization.Users;
using Nabda.Sessions.Dto;
using System.Threading.Tasks;

namespace Nabda.Sessions;

/// <summary>Signs an account in to the portal within the current web request.</summary>
public interface IPortalSessionIssuer
{
    /// <summary>Sets the refresh cookie and returns the access token, as the portal login does.</summary>
    Task<PortalSessionDto> IssueAsync(User user);
}
