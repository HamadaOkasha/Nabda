using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Patients;

public class ClinicPatient
{
    /// <summary>Of the <see cref="TenantPatient"/>.</summary>
    public long Id { get; set; }

    public int PatientNumber { get; set; }

    public string FullName { get; set; }

    public string NormalizedName { get; set; }

    public string Phone { get; set; }
}

/// <summary>
/// The names and phones of the current clinic's own patients. The clinic is found through the tenant filter of
/// <see cref="TenantPatient"/>, and nothing here says that a patient has been anywhere else.
/// </summary>
public class ClinicPatients : DomainService
{
    private readonly IRepository<TenantPatient, long> _tenantPatients;
    private readonly IRepository<Patient, long> _patients;

    public ClinicPatients(IRepository<TenantPatient, long> tenantPatients, IRepository<Patient, long> patients)
    {
        _tenantPatients = tenantPatients;
        _patients = patients;
    }

    public async Task<IQueryable<ClinicPatient>> GetAllAsync()
    {
        return from tenantPatient in (await _tenantPatients.GetAllAsync()).AsNoTracking()
            join patient in (await _patients.GetAllAsync()).AsNoTracking() on tenantPatient.PatientId equals patient.Id
            select new ClinicPatient
            {
                Id = tenantPatient.Id,
                PatientNumber = tenantPatient.PatientNumber,
                FullName = tenantPatient.FullName,
                NormalizedName = tenantPatient.NormalizedName,
                Phone = patient.Phone
            };
    }
}
