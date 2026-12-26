using Abp;
using Abp.Authorization.Users;
using Nabda.Authorization.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Nabda.EntityFrameworkCore.Seed;

internal static class InitialAdminPassword
{
    /// <summary>
    /// Hashes the configured password for a new admin user. The value is never put in the exception message.
    /// </summary>
    public static string Hash(User user, string password)
    {
        var problem = string.IsNullOrWhiteSpace(password) ? "missing"
            : password.Length < NabdaConsts.MinInitialAdminPasswordLength ? $"shorter than {NabdaConsts.MinInitialAdminPasswordLength} characters"
            : password.Length > AbpUserBase.MaxPlainPasswordLength ? $"longer than {AbpUserBase.MaxPlainPasswordLength} characters"
            : null;

        if (problem != null)
        {
            var key = NabdaConsts.InitialAdminPasswordKey;

            throw new AbpInitializationException(
                $"Configuration value '{key}' is {problem}. It is needed to create an admin user. " +
                $"Set it with user secrets (Development) or the environment variable '{key.Replace(":", "__")}'.");
        }

        return new PasswordHasher<User>(new OptionsWrapper<PasswordHasherOptions>(new PasswordHasherOptions())).HashPassword(user, password);
    }
}
