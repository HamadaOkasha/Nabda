namespace Nabda.Authorization.Login;

public enum RefreshTokenRevokeReason : byte
{
    Rotated = 1,
    Reuse = 2,
    Logout = 3,
    PasswordChanged = 4,
    UserInactive = 5,
    TenantInactive = 6,
    SecurityStampChanged = 7
}
