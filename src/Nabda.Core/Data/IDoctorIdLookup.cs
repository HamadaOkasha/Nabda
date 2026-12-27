using Nabda.Authorization.Users;
using System.Threading.Tasks;

namespace Nabda.Data;

/// <summary>Finds the doctor profile of an account when its access token is made.</summary>
public interface IDoctorIdLookup
{
    /// <returns>Null when the account has no doctor profile.</returns>
    Task<int?> FindAsync(User user);
}
