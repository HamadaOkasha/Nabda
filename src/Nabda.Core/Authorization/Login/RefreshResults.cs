using System;

namespace Nabda.Authorization.Login;

public enum RefreshStatus
{
    Success = 1,

    Invalid = 2
}

/// <summary>A new refresh token. This is the only place where the token itself exists.</summary>
public class IssuedRefreshToken
{
    public string Token { get; set; }

    public long UserId { get; set; }

    public int? TenantId { get; set; }

    public bool RememberMe { get; set; }

    public DateTime ExpiresAt { get; set; }
}

/// <summary>
/// A failed refresh is a result, not an exception, so that the revocations made with it are committed.
/// </summary>
public class RefreshResult
{
    public RefreshStatus Status { get; private set; }

    /// <summary>Set only when <see cref="Status"/> is <see cref="RefreshStatus.Success"/>.</summary>
    public IssuedRefreshToken Token { get; private set; }

    public static RefreshResult Success(IssuedRefreshToken token) => new() { Status = RefreshStatus.Success, Token = token };

    public static RefreshResult Invalid() => new() { Status = RefreshStatus.Invalid };
}
