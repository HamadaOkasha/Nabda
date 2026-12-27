using Abp.MultiTenancy;
using Nabda.Authorization.Users;

namespace Nabda.MultiTenancy;

public class Tenant : AbpTenant<User>
{
    /// <summary>The doctor's application that it was created for. No two clinics share one.</summary>
    public int? DoctorApplicationId { get; set; }

    public Tenant()
    {
    }

    public Tenant(string tenancyName, string name)
        : base(tenancyName, name)
    {
    }
}
