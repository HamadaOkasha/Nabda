using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Staff.Dto;
using System.Threading.Tasks;

namespace Nabda.Staff;

public interface IStaffAppService : IApplicationService
{
    Task<StaffListDto> GetAllAsync();

    Task<StaffDto> CreateAsync(CreateStaffInput input);

    Task<StaffDto> UpdateAsync(UpdateStaffInput input);

    /// <summary>For a receptionist who forgot it. Ends their sessions and a lockout.</summary>
    Task SetPasswordAsync(SetStaffPasswordInput input);

    Task ActivateAsync(EntityDto<long> input);

    Task DeactivateAsync(EntityDto<long> input);

    /// <summary>Ends the lockout after too many wrong passwords.</summary>
    Task UnlockAsync(EntityDto<long> input);

    Task DeleteAsync(EntityDto<long> input);
}
