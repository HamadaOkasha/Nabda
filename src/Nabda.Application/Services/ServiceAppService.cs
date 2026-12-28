using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Linq.Extensions;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.Dto;
using Nabda.Services.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Services;

/// <summary>For a doctor who has not paid yet and for clinic users: <see cref="DoctorAccess"/> says who.</summary>
[AbpAuthorize]
public class ServiceAppService : NabdaAppServiceBase, IServiceAppService
{
    private readonly IRepository<Service> _services;
    private readonly IRepository<ServiceBranch> _serviceBranches;
    private readonly ServiceManager _serviceManager;
    private readonly DoctorAccess _doctorAccess;
    private readonly ProcedureRules _procedures;

    public ServiceAppService(
        IRepository<Service> services,
        IRepository<ServiceBranch> serviceBranches,
        ServiceManager serviceManager,
        DoctorAccess doctorAccess,
        ProcedureRules procedures)
    {
        _services = services;
        _serviceBranches = serviceBranches;
        _serviceManager = serviceManager;
        _doctorAccess = doctorAccess;
        _procedures = procedures;
    }

    public async Task<PagedResultDto<ServiceDto>> GetAllAsync(PagedRequestDto input)
    {
        var doctorId = await CheckReadAsync();
        var query = _services.GetAll().Where(s => s.OwnerDoctorId == doctorId);

        var totalCount = await query.CountAsync();
        var items = await query.OrderBy(s => s.Id).PageBy(input).ToListAsync();

        return new PagedResultDto<ServiceDto>(totalCount, await ToDtosAsync(items));
    }

    public async Task<ServiceDto> GetAsync(EntityDto input)
    {
        return await ToDtoAsync(await GetOwnAsync(input.Id, await CheckReadAsync()));
    }

    public async Task<ServiceDto> CreateAsync(CreateServiceDto input)
    {
        var doctorId = await CheckChangeAsync();

        var service = await _serviceManager.CreateAsync(doctorId, ToDetails(input, input.BookingEnabled));
        await CurrentUnitOfWork.SaveChangesAsync();

        return await ToDtoAsync(service);
    }

    public async Task<ServiceDto> UpdateAsync(UpdateServiceDto input)
    {
        var service = await GetForChangeAsync(input.Id);
        await _serviceManager.UpdateAsync(service, ToDetails(input, input.BookingEnabled.Value));
        await CurrentUnitOfWork.SaveChangesAsync();

        return await ToDtoAsync(service);
    }

    public async Task ActivateAsync(EntityDto input)
    {
        (await GetForChangeAsync(input.Id)).IsActive = true;
    }

    public async Task<ChangeResult> DeactivateAsync(ConfirmChangeDto input)
    {
        return await _serviceManager.DeactivateAsync(
            await GetForChangeAsync(input.Id), input.ConfirmedAppointmentCount);
    }

    public async Task<ChangeResult> SetBranchesAsync(SetServiceBranchesDto input)
    {
        return await _serviceManager.SetBranchesAsync(
            await GetForChangeAsync(input.Id), input.BranchIds, input.ConfirmedAppointmentCount);
    }

    public async Task DeleteAsync(EntityDto input)
    {
        await _serviceManager.DeleteAsync(await GetForChangeAsync(input.Id));
    }

    /// <summary>Also for the reception, to book and to move.</summary>
    private Task<int> CheckReadAsync()
    {
        return _doctorAccess.CheckAsync(
            PermissionNames.Clinic_Services, PermissionNames.Clinic_Appointments_View,
            PermissionNames.Clinic_Appointments_Create, PermissionNames.Clinic_Appointments_Edit);
    }

    private Task<int> CheckChangeAsync()
    {
        return _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Services);
    }

    private async Task<Service> GetForChangeAsync(int id)
    {
        return await GetOwnAsync(id, await CheckChangeAsync());
    }

    /// <summary>Another doctor's service is not found.</summary>
    private async Task<Service> GetOwnAsync(int id, int doctorId)
    {
        return await _services.FirstOrDefaultAsync(s => s.Id == id && s.OwnerDoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(Service), id);
    }

    private static ServiceDetails ToDetails(ServiceInputDto input, bool bookingEnabled)
    {
        return new ServiceDetails(
            input.NameAr, input.NameEn, input.Description, input.Type, input.Price, input.DurationMinutes,
            input.BufferMinutes, input.PaymentPolicy, input.DepositAmount, input.NeedsApproval, bookingEnabled,
            input.Requirements?.ToDetails());
    }

    private async Task<ServiceDto> ToDtoAsync(Service service)
    {
        return (await ToDtosAsync(new List<Service> { service })).Single();
    }

    private async Task<List<ServiceDto>> ToDtosAsync(List<Service> services)
    {
        var ids = services.Select(s => s.Id).ToList();
        var links = (await _serviceBranches.GetAllListAsync(l => ids.Contains(l.ServiceId)))
            .ToLookup(l => l.ServiceId, l => l.BranchId);
        var requirements = await _procedures.GetAsync(services);

        return services.Select(service => new ServiceDto
        {
            Id = service.Id,
            NameAr = service.NameAr,
            NameEn = service.NameEn,
            Description = service.Description,
            Type = service.Type,
            Price = service.Price,
            DurationMinutes = service.DurationMinutes,
            BufferMinutes = service.BufferMinutes,
            PaymentPolicy = service.PaymentPolicy,
            DepositAmount = service.DepositAmount,
            NeedsApproval = service.NeedsApproval,
            BookingEnabled = service.BookingEnabled,
            IsActive = service.IsActive,
            Requirements = ProcedureRequirementDto.Of(requirements.GetValueOrDefault(service.Id)),
            BranchIds = links[service.Id].OrderBy(id => id).ToList()
        }).ToList();
    }
}
