using Abp.Authorization;
using Abp.Localization;
using Abp.Runtime.Session;
using Nabda.Users.Dto;
using Microsoft.AspNetCore.Identity;
using System.Threading.Tasks;

namespace Nabda.Users;

[AbpAuthorize]
public class ProfileAppService : NabdaAppServiceBase, IProfileAppService
{
    public async Task ChangeLanguage(ChangeUserLanguageDto input)
    {
        await SettingManager.ChangeSettingForUserAsync(
            AbpSession.ToUserIdentifier(),
            LocalizationSettingNames.DefaultLanguage,
            input.LanguageName
        );
    }

    public async Task<bool> ChangePassword(ChangePasswordDto input)
    {
        await UserManager.InitializeOptionsAsync(AbpSession.TenantId);

        var user = await GetCurrentUserAsync();

        if (await UserManager.CheckPasswordAsync(user, input.CurrentPassword))
        {
            CheckErrors(await UserManager.ChangePasswordAsync(user, input.NewPassword));
        }
        else
        {
            CheckErrors(IdentityResult.Failed(new IdentityError
            {
                // ABP translates this text of ASP.NET Core Identity
                Description = "Incorrect password."
            }));
        }

        return true;
    }
}
