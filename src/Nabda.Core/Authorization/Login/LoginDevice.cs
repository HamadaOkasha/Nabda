namespace Nabda.Authorization.Login;

/// <summary>The device cookie of a login.</summary>
public class LoginDevice
{
    public LoginDevice(string presented)
    {
        Presented = presented;
    }

    /// <summary>What the browser sent. Can be null.</summary>
    public string Presented { get; }

    /// <summary>The new cookie, set only when the password was accepted.</summary>
    public string Issued { get; set; }
}
