using Abp.Application.Services;
using Nabda.Users.Dto;
using System.Threading.Tasks;

namespace Nabda.Users;

/// <summary>What signed-in users can change about themselves.</summary>
public interface IProfileAppService : IApplicationService
{
    Task ChangeLanguage(ChangeUserLanguageDto input);

    Task<bool> ChangePassword(ChangePasswordDto input);
}
