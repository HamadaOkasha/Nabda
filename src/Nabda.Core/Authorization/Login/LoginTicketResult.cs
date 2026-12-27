using Nabda.Authorization.Users;

namespace Nabda.Authorization.Login;

public class LoginTicketResult
{
    /// <summary>The chosen account, or null when the ticket or the choice is not valid.</summary>
    public User User { get; set; }

    public bool RememberMe { get; set; }

    public string DeviceName { get; set; }

    public bool Succeeded => User != null;
}
