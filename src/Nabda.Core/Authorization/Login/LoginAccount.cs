using Nabda.Authorization.Users;

namespace Nabda.Authorization.Login;

/// <summary>An account the person who just gave the password may sign in to.</summary>
/// <param name="ClinicName">Null for an account without a clinic.</param>
public record LoginAccount(User User, string ClinicName);
