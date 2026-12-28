using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.UI;
using Nabda.Authorization;
using Nabda.Configuration.Dto;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Configuration;

/// <summary>
/// The limits that platform staff may change, each within safe bounds: no setting here can turn a protection off. The rest
/// of the settings stay with the developers.
/// </summary>
[AbpAuthorize(PermissionNames.Platform_Settings)]
public class PlatformSettingsAppService : NabdaAppServiceBase, IPlatformSettingsAppService
{
    private static readonly IReadOnlyList<(string Name, int Min, int Max)> Editable = new[]
    {
        // With less, a morning appointment is only reached at night, when no reminder is sent
        (AppSettingNames.BookingReminderHours, 15, 72),
        (AppSettingNames.BookingMaxHoldsPerPhone, 1, 10),
        (AppSettingNames.BookingMaxUpcomingPerPhone, 1, 20),
        (AppSettingNames.BookingMaxPerDoctorAndDay, 1, 10),
        (AppSettingNames.BookingNoShowsBeforeApproval, 1, 5),
        (AppSettingNames.BookingNoShowDays, 30, 365),
        (AppSettingNames.OtpPerPhonePerHour, 1, 20),
        (AppSettingNames.OtpPerPhonePerDay, 1, 50),
        (AppSettingNames.OtpPerIpPerHour, 5, 200),
        (AppSettingNames.OtpPlatformPerHour, 50, 3000),
        (AppSettingNames.OtpPlatformPerDay, 200, 20_000),
        (AppSettingNames.PortalSessionHours, 1, 24),
        (AppSettingNames.PublicMinDoctorsToIndex, 1, 50)
    };

    public async Task<ListResultDto<PlatformSettingDto>> GetAsync()
    {
        var settings = new List<PlatformSettingDto>();
        foreach (var (name, min, max) in Editable)
        {
            var value = await SettingManager.GetSettingValueForApplicationAsync(name);
            settings.Add(new PlatformSettingDto
            {
                Name = name, Value = int.Parse(value, CultureInfo.InvariantCulture), Min = min, Max = max
            });
        }

        return new ListResultDto<PlatformSettingDto>(settings);
    }

    public async Task UpdateAsync(UpdatePlatformSettingsInput input)
    {
        foreach (var setting in input.Settings)
        {
            var (name, min, max) = Editable.SingleOrDefault(e => e.Name == setting.Name);
            if (name == null)
            {
                throw new UserFriendlyException(L("RecordNotFound"));
            }

            if (setting.Value < min || setting.Value > max)
            {
                throw new UserFriendlyException(L("SettingOutOfRange", L("Setting_" + name.Replace('.', '_')), min, max));
            }

            await SettingManager.ChangeSettingForApplicationAsync(
                name, setting.Value.ToString(CultureInfo.InvariantCulture));
        }
    }
}
