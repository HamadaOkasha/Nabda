using System.Threading.Tasks;

namespace Nabda.Subscriptions;

public interface IOwnedRowsMover
{
    /// <summary>
    /// Gives every row that the doctor made before paying to the current tenant, in all tables, also deleted rows. Set
    /// Doctor.TenantId and save first: the database allows only rows of the doctor's own clinic.
    /// </summary>
    Task MoveToCurrentTenantAsync(int doctorId);
}
