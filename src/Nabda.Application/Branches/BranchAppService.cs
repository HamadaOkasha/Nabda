using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Linq.Extensions;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Branches.Dto;
using Nabda.Doctors;
using Nabda.Dto;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Branches;

/// <summary>For a doctor who has not paid yet and for clinic users: <see cref="DoctorAccess"/> says who.</summary>
[AbpAuthorize]
public class BranchAppService : NabdaAppServiceBase, IBranchAppService
{
    private readonly IRepository<Branch> _branches;
    private readonly BranchManager _branchManager;
    private readonly DoctorAccess _doctorAccess;

    public BranchAppService(IRepository<Branch> branches, BranchManager branchManager, DoctorAccess doctorAccess)
    {
        _branches = branches;
        _branchManager = branchManager;
        _doctorAccess = doctorAccess;
    }

    public async Task<PagedResultDto<BranchDto>> GetAllAsync(PagedRequestDto input)
    {
        var doctorId = await CheckReadAsync();
        var query = _branches.GetAll().Where(b => b.OwnerDoctorId == doctorId);

        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(b => b.Id).PageBy(input).ToListAsync();

        return new PagedResultDto<BranchDto>(totalCount, items.Select(ToDto).ToList());
    }

    public async Task<BranchDto> GetAsync(EntityDto input)
    {
        return ToDto(await GetOwnAsync(input.Id, await CheckReadAsync()));
    }

    public async Task<BranchDto> CreateAsync(CreateBranchDto input)
    {
        var doctorId = await CheckChangeAsync();

        return ToDto(await _branchManager.CreateAsync(doctorId, ToDetails(input)));
    }

    public async Task<BranchDto> UpdateAsync(UpdateBranchDto input)
    {
        var branch = await GetForChangeAsync(input.Id);
        await _branchManager.SetAsync(branch, ToDetails(input));

        return ToDto(branch);
    }

    public async Task PublishAsync(EntityDto input)
    {
        (await GetForChangeAsync(input.Id)).IsPublished = true;
    }

    public async Task<ChangeResult> UnpublishAsync(ConfirmChangeDto input)
    {
        return await _branchManager.UnpublishAsync(
            await GetForChangeAsync(input.Id), input.ConfirmedAppointmentCount);
    }

    public async Task<ChangeResult> PauseAsync(ConfirmChangeDto input)
    {
        return await _branchManager.PauseAsync(await GetForChangeAsync(input.Id), input.ConfirmedAppointmentCount);
    }

    public async Task ResumeAsync(EntityDto input)
    {
        await _branchManager.ResumeAsync(await GetForChangeAsync(input.Id));
    }

    public async Task DeleteAsync(EntityDto input)
    {
        await _branchManager.DeleteAsync(await GetForChangeAsync(input.Id));
    }

    /// <summary>Also for the reception, to book and to move.</summary>
    private Task<int> CheckReadAsync()
    {
        return _doctorAccess.CheckAsync(
            PermissionNames.Clinic_Branches, PermissionNames.Clinic_Appointments_View,
            PermissionNames.Clinic_Appointments_Create, PermissionNames.Clinic_Appointments_Edit,
            PermissionNames.Clinic_Queue);
    }

    private Task<int> CheckChangeAsync()
    {
        return _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Branches);
    }

    private async Task<Branch> GetForChangeAsync(int id)
    {
        return await GetOwnAsync(id, await CheckChangeAsync());
    }

    /// <summary>Another doctor's branch is not found.</summary>
    private async Task<Branch> GetOwnAsync(int id, int doctorId)
    {
        return await _branches.FirstOrDefaultAsync(b => b.Id == id && b.OwnerDoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(Branch), id);
    }

    private static BranchDetails ToDetails(CreateBranchDto input)
    {
        return new BranchDetails(
            input.Name, input.Address, input.GeoUnitId, input.Latitude, input.Longitude, input.Phone);
    }

    private static BranchDto ToDto(Branch branch)
    {
        return new BranchDto
        {
            Id = branch.Id,
            Name = branch.Name,
            Address = branch.Address,
            GeoUnitId = branch.GeoUnitId,
            Latitude = branch.Latitude,
            Longitude = branch.Longitude,
            Phone = branch.Phone,
            IsActive = branch.IsActive,
            InactiveReason = branch.InactiveReason,
            IsPublished = branch.IsPublished
        };
    }
}
