namespace Nabda.Authorization.Login;

/// <summary>The site a session belongs to.</summary>
public enum LoginClient : byte
{
    Portal = 1,
    Patient = 2
}
