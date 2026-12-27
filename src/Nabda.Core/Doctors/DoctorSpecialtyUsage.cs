using Abp.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using Nabda.Specialties;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>A specialty is in use by a doctor who has it or has asked for it.</summary>
public class DoctorSpecialtyUsage : ISpecialtyUsage
{
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorProfileChange, long> _changes;

    public DoctorSpecialtyUsage(IRepository<Doctor> doctors, IRepository<DoctorProfileChange, long> changes)
    {
        _doctors = doctors;
        _changes = changes;
    }

    public async Task<bool> IsInUseAsync(int specialtyId)
    {
        return await _doctors.GetAll().AnyAsync(d => d.SpecialtyId == specialtyId)
               || await _changes.GetAll().AnyAsync(c =>
                   c.NewSpecialtyId == specialtyId && c.Status == ProfileChangeStatus.Pending);
    }
}
