using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Runtime.Session;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Scheduling.Dto;
using System.Threading.Tasks;

namespace Nabda.Scheduling;

/// <summary>Only a clinic has them: a doctor who has not paid yet cannot be booked.</summary>
[AbpAuthorize(PermissionNames.Clinic_Settings)]
public class ClinicSettingsAppService : NabdaAppServiceBase, IClinicSettingsAppService
{
    private readonly IRepository<DoctorSettings> _settings;
    private readonly ScheduleManager _scheduleManager;
    private readonly DoctorAccess _doctorAccess;

    public ClinicSettingsAppService(
        IRepository<DoctorSettings> settings, ScheduleManager scheduleManager, DoctorAccess doctorAccess)
    {
        _settings = settings;
        _scheduleManager = scheduleManager;
        _doctorAccess = doctorAccess;
    }

    public async Task<ClinicSettingsDto> GetAsync()
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Settings);

        return ToDto(await _settings.GetAll().FirstOrDefaultAsync() ?? new DoctorSettings());
    }

    public async Task<ClinicSettingsDto> UpdateAsync(ClinicSettingsDto input)
    {
        // Its lock also keeps two first saves from both adding the row
        await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Settings);

        var wanted = new DoctorSettings();
        Set(wanted, input);
        _scheduleManager.Check(wanted.GetError());

        var settings = await _settings.GetAll().FirstOrDefaultAsync();
        if (settings == null)
        {
            wanted.TenantId = AbpSession.GetTenantId();
            await _settings.InsertAsync(wanted);
        }
        else
        {
            Set(settings, input);
        }

        return ToDto(wanted);
    }

    private static void Set(DoctorSettings settings, ClinicSettingsDto input)
    {
        settings.AutoConfirm = input.AutoConfirm.Value;
        settings.MinNoticeMinutes = input.MinNoticeMinutes.Value;
        settings.MaxDaysAhead = input.MaxDaysAhead.Value;
        settings.CancellationDeadlineHours = input.CancellationDeadlineHours.Value;
        settings.KeepDepositAfterDeadline = input.KeepDepositAfterDeadline.Value;
        settings.LateAfterMinutes = input.LateAfterMinutes.Value;
        settings.BookingPaused = input.BookingPaused.Value;
    }

    private static ClinicSettingsDto ToDto(DoctorSettings settings)
    {
        return new ClinicSettingsDto
        {
            AutoConfirm = settings.AutoConfirm,
            MinNoticeMinutes = settings.MinNoticeMinutes,
            MaxDaysAhead = settings.MaxDaysAhead,
            CancellationDeadlineHours = settings.CancellationDeadlineHours,
            KeepDepositAfterDeadline = settings.KeepDepositAfterDeadline,
            LateAfterMinutes = settings.LateAfterMinutes,
            BookingPaused = settings.BookingPaused
        };
    }
}
