using Abp.Domain.Entities;

namespace Nabda.Data;

/// <summary>Data that belongs to one clinic. Never visible without a tenant.</summary>
public interface IClinicData : IMustHaveTenant
{
}
