using Abp.Domain.Entities;

namespace Nabda.Data;

/// <summary>Data a doctor can create before a tenant exists.</summary>
public interface IHasOwnerDoctor : IMayHaveTenant
{
    int OwnerDoctorId { get; set; }
}
