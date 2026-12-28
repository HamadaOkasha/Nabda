using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.FollowUps.Dto;
using Nabda.Services;
using Nabda.Timing;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.FollowUps;

/// <summary>
/// What a visit gives its patient, as the doctor sets it for each service, and the follow-ups that the reception books.
/// Patients book theirs on the public site.
/// </summary>
[AbpAuthorize]
public class FollowUpAppService : NabdaAppServiceBase, IFollowUpAppService
{
    private readonly FollowUpManager _manager;
    private readonly BookingManager _bookings;
    private readonly BookingTransaction _transaction;
    private readonly DoctorAccess _doctorAccess;
    private readonly IRepository<Service> _services;
    private readonly IRepository<Appointment, long> _appointments;

    public FollowUpAppService(
        FollowUpManager manager,
        BookingManager bookings,
        BookingTransaction transaction,
        DoctorAccess doctorAccess,
        IRepository<Service> services,
        IRepository<Appointment, long> appointments)
    {
        _manager = manager;
        _bookings = bookings;
        _transaction = transaction;
        _doctorAccess = doctorAccess;
        _services = services;
        _appointments = appointments;
    }

    public async Task<FollowUpPolicyDto> GetPolicyAsync(EntityDto input)
    {
        var service = await GetServiceAsync(input.Id, await _doctorAccess.CheckAsync(PermissionNames.Clinic_Services));
        var found = await _manager.FindPolicyAsync(service.Id);
        if (found == null)
        {
            return new FollowUpPolicyDto { Id = service.Id, DurationMinutes = service.DurationMinutes };
        }

        var (policy, branchIds) = found.Value;

        return new FollowUpPolicyDto
        {
            Id = service.Id,
            IsEnabled = policy.IsEnabled,
            MaxCount = policy.MaxCount,
            ValidityDays = policy.ValidityDays,
            Price = policy.Price,
            DurationMinutes = policy.DurationMinutes,
            PaymentPolicy = policy.PaymentPolicy,
            DepositAmount = policy.DepositAmount,
            NeedsApproval = policy.NeedsApproval,
            OnlineBookingEnabled = policy.OnlineBookingEnabled,
            BranchIds = branchIds.OrderBy(id => id).ToList()
        };
    }

    public async Task UpdatePolicyAsync(FollowUpPolicyDto input)
    {
        var service = await GetServiceAsync(
            input.Id, await _doctorAccess.CheckForChangeAsync(PermissionNames.Clinic_Services));
        await _manager.SetPolicyAsync(service, new FollowUpPolicyDetails(
            input.IsEnabled, input.MaxCount, input.ValidityDays, input.Price, input.DurationMinutes, input.PaymentPolicy,
            input.DepositAmount, input.NeedsApproval, input.OnlineBookingEnabled, input.BranchIds));
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_View)]
    public async Task<FollowUpsDto> GetForAppointmentAsync(EntityDto<long> input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Appointments_View);
        await _appointments.GetAsync(input.Id);
        var status = await _manager.FindAsync(input.Id);
        if (status == null)
        {
            return new FollowUpsDto();
        }

        return new FollowUpsDto
        {
            ValidUntil = status.Terms.ValidUntil,
            RecommendedOn = status.Terms.RecommendedOn,
            MaxCount = status.Terms.Entitlement.MaxCount,
            Remaining = status.Remaining,
            CanBook = status.CanBook(EgyptTime.Today(Clock.Now)),
            Price = status.Terms.Entitlement.Price,
            DurationMinutes = status.Terms.Entitlement.DurationMinutes,
            BranchIds = status.Terms.BranchIds.ToList(),
            Items = await _appointments.GetAll().AsNoTracking()
                .Where(a => a.OriginalAppointmentId == input.Id)
                .OrderBy(a => a.Id)
                .Select(a => new BookedFollowUpDto
                {
                    Id = a.Id, Number = a.Number, Date = a.LocalDate, StartTime = a.StartTime, Status = a.Status
                })
                .ToListAsync()
        };
    }

    [AbpAuthorize(PermissionNames.Clinic_Appointments_Create)]
    [UnitOfWork(IsDisabled = true)]
    public async Task<BookedFollowUpDto> BookAsync(BookFollowUpDto input)
    {
        if (input.IsWalkIn && input.StartUtc != null)
        {
            throw new UserFriendlyException(L("BookingNotAvailable"));
        }

        var (doctorId, serviceId) = await _transaction.ReadAsync(async () =>
            (await _doctorAccess.CheckForWorkAsync(PermissionNames.Clinic_Appointments_Create),
                (await _appointments.GetAsync(input.OriginalAppointmentId)).ServiceId));
        var number = await _bookings.BookFollowUpByClinicAsync(
            input.Key.Value,
            new SlotChoice(
                doctorId, input.BranchId, serviceId, input.ScheduleSessionId, input.SessionDate.Value,
                input.StartUtc == null ? null : DateTime.SpecifyKind(input.StartUtc.Value.ToUniversalTime(), DateTimeKind.Utc),
                input.OriginalAppointmentId),
            input.IsWalkIn);

        return await _transaction.ReadAsync(async () => await _appointments.GetAll().AsNoTracking()
            .Where(a => a.Number == number)
            .Select(a => new BookedFollowUpDto
            {
                Id = a.Id, Number = a.Number, Date = a.LocalDate, StartTime = a.StartTime, Status = a.Status
            })
            .SingleAsync());
    }

    /// <summary>Another doctor's service is not found.</summary>
    private async Task<Service> GetServiceAsync(int id, int doctorId)
    {
        return await _services.FirstOrDefaultAsync(s => s.Id == id && s.OwnerDoctorId == doctorId)
            ?? throw new EntityNotFoundException(typeof(Service), id);
    }
}
