using Abp.Authorization.Users;
using Abp.Domain.Services;
using Abp.IdentityFramework;
using Nabda.Authorization.Users;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Authorization.Login;

/// <summary>Adds the accounts that people make themselves, after a code has proven their phone.</summary>
public class PhoneAccounts : DomainService
{
    private readonly UserManager _userManager;

    public PhoneAccounts(UserManager userManager)
    {
        _userManager = userManager;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <exception cref="Abp.UI.UserFriendlyException">It breaks a rule, which the text names.</exception>
    public async Task CheckPasswordAsync(string password)
    {
        await _userManager.InitializeOptionsAsync(null);

        foreach (var validator in _userManager.PasswordValidators)
        {
            var result = await validator.ValidateAsync(_userManager, new User(), password ?? "");
            result.CheckErrors(LocalizationManager);
        }
    }

    /// <summary>Saves an account outside every clinic. The caller has checked the password and holds the lock of the phone.</summary>
    public async Task<User> CreateAsync(UserType type, string userName, string phone, string fullName, string password)
    {
        var user = new User
        {
            UserType = type,
            UserName = userName,
            PhoneNumber = phone,
            IsPhoneNumberConfirmed = true,
            // ABP needs a unique address
            EmailAddress = userName + "@accounts.nabda.invalid",
            Roles = new List<UserRole>()
        };
        SetName(user, fullName);
        user.SetNormalizedNames();

        (await _userManager.CreateAsync(user, password)).CheckErrors(LocalizationManager);
        await CurrentUnitOfWork.SaveChangesAsync(); // Gives the ID

        return user;
    }

    /// <summary>ABP needs two names. For someone who gave one, both are the same.</summary>
    public static void SetName(User user, string fullName)
    {
        var names = fullName.Split(' ', 2, System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);
        user.Name = Limit(names[0], AbpUserBase.MaxNameLength);
        user.Surname = Limit(names[names.Length - 1], AbpUserBase.MaxSurnameLength);
    }

    private static string Limit(string value, int length)
    {
        return value.Length > length ? value.Substring(0, length) : value;
    }
}
