using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Linq.Extensions;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Patients.Dto;
using Nabda.Text;
using Nabda.Timing;
using Nabda.Validation;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Patients;

/// <summary>The patients of the caller's own clinic. That someone is a patient of another clinic never shows.</summary>
[AbpAuthorize(PermissionNames.Clinic_Patients_View)]
public class PatientAppService : NabdaAppServiceBase, IPatientAppService
{
    private readonly ClinicPatients _patients;
    private readonly DoctorAccess _doctorAccess;
    private readonly PatientManager _manager;
    private readonly IRepository<TenantPatient, long> _tenantPatients;

    public PatientAppService(
        ClinicPatients patients,
        DoctorAccess doctorAccess,
        PatientManager manager,
        IRepository<TenantPatient, long> tenantPatients)
    {
        _patients = patients;
        _doctorAccess = doctorAccess;
        _manager = manager;
        _tenantPatients = tenantPatients;
    }

    public async Task<PagedResultDto<PatientDto>> GetAllAsync(GetPatientsDto input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Patients_View);
        var query = await _patients.GetAllAsync();
        var name = ArabicText.Normalize(input.Keyword);
        if (name != "")
        {
            var phone = PhoneNumbers.TryNormalize(input.Keyword, out var normalized) ? normalized : null;
            int? number = int.TryParse(input.Keyword, out var parsed) ? parsed : null;
            query = query.Where(p => p.NormalizedName.Contains(name) || p.Phone == phone || p.PatientNumber == number);
        }

        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(p => p.NormalizedName).ThenBy(p => p.Id).PageBy(input)
            .Select(p => new PatientDto
            {
                Id = p.Id, PatientNumber = p.PatientNumber, FullName = p.FullName, PhoneNumber = p.Phone
            })
            .ToListAsync();

        return new PagedResultDto<PatientDto>(totalCount, items);
    }
    public async Task<PatientDetailsDto> GetAsync(EntityDto<long> input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Patients_View);
        var patient = await _tenantPatients.GetAsync(input.Id);
        var phone = await (await _patients.GetAllAsync()).Where(p => p.Id == input.Id).Select(p => p.Phone).SingleAsync();

        return new PatientDetailsDto
        {
            Id = patient.Id,
            PatientNumber = patient.PatientNumber,
            FullName = patient.FullName,
            PhoneNumber = phone,
            Age = PatientAge.On(patient.DateOfBirth, EgyptTime.Today(Clock.Now)),
            DateOfBirth = patient.DateOfBirth,
            Gender = patient.Gender,
            Address = patient.Address,
            OtherPhone = patient.OtherPhone,
            AdminNotes = patient.AdminNotes,
            RowVersion = patient.RowVersion
        };
    }

    /// <summary>Only what this clinic sees. The patient's own data, which other clinics use, stays as it is.</summary>
    [AbpAuthorize(PermissionNames.Clinic_Patients_Edit)]
    public async Task UpdateAsync(UpdatePatientDto input)
    {
        await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Patients_Edit);
        var today = EgyptTime.Today(Clock.Now);
        if (input.DateOfBirth > today || input.DateOfBirth < today.AddYears(-PatientAge.Max))
        {
            throw new UserFriendlyException(L("DateOfBirthWrong"));
        }

        string otherPhone = null;
        if (!string.IsNullOrWhiteSpace(input.OtherPhone) && !PhoneNumbers.TryNormalize(input.OtherPhone, out otherPhone)
            && !PhoneNumbers.TryNormalizeLandline(input.OtherPhone, out otherPhone))
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        var patient = await _tenantPatients.GetAsync(input.Id);
        if (!patient.RowVersion.AsSpan().SequenceEqual(input.RowVersion))
        {
            throw new UserFriendlyException(L("PatientChangedMeanwhile"));
        }

        patient.FullName = _manager.CleanName(input.FullName);
        patient.NormalizedName = ArabicText.Normalize(patient.FullName);
        patient.DateOfBirth = input.DateOfBirth;
        patient.Gender = input.Gender;
        patient.Address = Clean(input.Address);
        patient.OtherPhone = otherPhone;
        patient.AdminNotes = Clean(input.AdminNotes);
        try
        {
            await CurrentUnitOfWork.SaveChangesAsync();
        }
        catch (AbpDbConcurrencyException)
        {
            throw new UserFriendlyException(L("PatientChangedMeanwhile"));
        }
    }

    private static string Clean(string text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
