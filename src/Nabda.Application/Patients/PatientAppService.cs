using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Linq.Extensions;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Doctors;
using Nabda.Patients.Dto;
using Nabda.Text;
using Nabda.Validation;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Patients;

/// <summary>The patients of the caller's own clinic. That someone is a patient of another clinic never shows.</summary>
[AbpAuthorize(PermissionNames.Clinic_Patients_View)]
public class PatientAppService : NabdaAppServiceBase, IPatientAppService
{
    private readonly ClinicPatients _patients;
    private readonly DoctorAccess _doctorAccess;

    public PatientAppService(ClinicPatients patients, DoctorAccess doctorAccess)
    {
        _patients = patients;
        _doctorAccess = doctorAccess;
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
}
