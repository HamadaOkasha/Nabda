using Abp.Application.Services.Dto;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Linq.Extensions;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.Patients;
using Nabda.Payments.Dto;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Payments;

/// <summary>
/// What patients of the caller's clinic paid. What changes a payment has no unit of work:
/// <see cref="AppointmentPaymentManager"/> opens its own.
/// </summary>
[AbpAuthorize(
    PermissionNames.Clinic_Payments_View, PermissionNames.Clinic_Payments_Verify, PermissionNames.Clinic_Payments_Refund)]
[DisableAuditing] // Reference numbers. The payments have their own log
public class AppointmentPaymentAppService : NabdaAppServiceBase, IAppointmentPaymentAppService
{
    private readonly AppointmentPaymentManager _manager;
    private readonly BookingTransaction _transaction;
    private readonly DoctorAccess _doctorAccess;
    private readonly ClinicPatients _patients;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentPayment, long> _payments;
    private readonly IRepository<PaymentRefund, long> _refunds;
    private readonly IRepository<AppointmentCharge, long> _charges;
    private readonly IRepository<User, long> _users;
    private readonly IRepository<ClinicPaymentAccount> _accounts;

    public AppointmentPaymentAppService(
        AppointmentPaymentManager manager,
        BookingTransaction transaction,
        DoctorAccess doctorAccess,
        ClinicPatients patients,
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentPayment, long> payments,
        IRepository<PaymentRefund, long> refunds,
        IRepository<AppointmentCharge, long> charges,
        IRepository<User, long> users,
        IRepository<ClinicPaymentAccount> accounts)
    {
        _manager = manager;
        _transaction = transaction;
        _doctorAccess = doctorAccess;
        _patients = patients;
        _appointments = appointments;
        _payments = payments;
        _refunds = refunds;
        _charges = charges;
        _users = users;
        _accounts = accounts;
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_View)]
    public async Task<PagedResultDto<PaymentDto>> GetAllAsync(GetPaymentsDto input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Payments_View);
        var query = (await QueryAsync())
            .WhereIf(input.Filter == PaymentListFilter.Waiting, p => p.Status == AppointmentPaymentReview.Waiting)
            .WhereIf(input.Filter == PaymentListFilter.RefundDue, p =>
                p.OwesRefund && p.Status == AppointmentPaymentReview.Accepted && p.Refunded < p.Amount);

        var totalCount = await query.CountAsync();
        var items = await (input.Filter == PaymentListFilter.All
                ? query.OrderByDescending(p => p.Id)
                : query.OrderBy(p => p.Id))
            .PageBy(input)
            .ToListAsync();

        return new PagedResultDto<PaymentDto>(totalCount, items);
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_View)]
    public async Task<AppointmentMoneyDto> GetOfAppointmentAsync(EntityDto<long> input)
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Payments_View);
        var appointment = await _appointments.GetAll().AsNoTracking().FirstOrDefaultAsync(a => a.Id == input.Id)
            ?? throw new EntityNotFoundException(typeof(Appointment), input.Id);
        var payments = await (await QueryAsync()).Where(p => p.AppointmentId == input.Id).OrderBy(p => p.Id).ToListAsync();
        var ids = payments.Select(p => p.Id).ToList();
        var refunds = await _refunds.GetAll().AsNoTracking()
            .Where(r => ids.Contains(r.AppointmentPaymentId))
            .OrderBy(r => r.Id)
            .Select(r => new RefundDto
            {
                Id = r.Id,
                PaymentId = r.AppointmentPaymentId,
                Amount = r.Amount,
                Method = r.Method,
                ReferenceNumber = r.ReferenceNumber,
                Reason = r.Reason,
                Time = r.CreationTime
            })
            .ToListAsync();

        return new AppointmentMoneyDto
        {
            Price = appointment.Price,
            ExtraCharges = appointment.ExtraCharges,
            TotalPrice = appointment.TotalPrice,
            Charges = await GetChargesAsync(input.Id),
            CanAddCharge = appointment.Status is AppointmentStatus.Confirmed or AppointmentStatus.Completed,
            DepositDue = appointment.DepositDue,
            Held = payments.Where(p => p.Status == AppointmentPaymentReview.Accepted).Sum(p => p.Amount - p.Refunded),
            Payments = payments,
            Refunds = refunds
        };
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_Verify)]
    public async Task<ListResultDto<PaymentAccountOptionDto>> GetAccountsAsync()
    {
        await _doctorAccess.CheckAsync(PermissionNames.Clinic_Payments_Verify);

        return new ListResultDto<PaymentAccountOptionDto>(await (await _accounts.GetAllAsync()).AsNoTracking()
            .OrderBy(a => a.Id).Take(ClinicPaymentAccount.MaxCount)
            .Select(a => new PaymentAccountOptionDto
            {
                Id = a.Id, Method = a.Method, AccountNumber = a.AccountNumber, AccountName = a.AccountName
            })
            .ToListAsync());
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_Verify)]
    [UnitOfWork(IsDisabled = true)]
    public async Task AcceptAsync(AcceptPaymentDto input)
    {
        await CheckAsync(PermissionNames.Clinic_Payments_Verify);
        await _manager.AcceptAsync(input.Id, input.Amount, input.ReferenceNumber, input.PaymentAccountId);
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_Verify)]
    [UnitOfWork(IsDisabled = true)]
    public async Task RejectAsync(RejectPaymentDto input)
    {
        await CheckAsync(PermissionNames.Clinic_Payments_Verify);
        await _manager.RejectAsync(input.Id, input.Reason);
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_Verify)]
    [UnitOfWork(IsDisabled = true)]
    public async Task RecordAsync(RecordPaymentDto input)
    {
        await CheckAsync(PermissionNames.Clinic_Payments_Verify);
        await _manager.RecordAsync(
            input.Key.Value, input.AppointmentId,
            new PaidMoney(input.Method, input.Amount, input.ReferenceNumber, input.PaymentAccountId));
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_Verify)]
    [UnitOfWork(IsDisabled = true)]
    public async Task AddChargeAsync(AddChargeDto input)
    {
        await CheckAsync(PermissionNames.Clinic_Payments_Verify);
        await _manager.AddChargeAsync(input.Key.Value, input.AppointmentId, input.Description, input.Amount);
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_Verify)]
    [UnitOfWork(IsDisabled = true)]
    public async Task VoidChargeAsync(VoidChargeDto input)
    {
        await CheckAsync(PermissionNames.Clinic_Payments_Verify);
        await _manager.VoidChargeAsync(input.Id, input.Reason);
    }

    [AbpAuthorize(PermissionNames.Clinic_Payments_Refund)]
    [UnitOfWork(IsDisabled = true)]
    public async Task RefundAsync(RefundPaymentDto input)
    {
        await CheckAsync(PermissionNames.Clinic_Payments_Refund);
        await _manager.RefundAsync(
            input.Key.Value, input.Id, new PaidMoney(input.Method, input.Amount, input.ReferenceNumber), input.Reason);
    }

    private async Task<List<ChargeDto>> GetChargesAsync(long appointmentId)
    {
        var users = await _users.GetAllAsync();

        return await (await _charges.GetAllAsync()).AsNoTracking()
            .Where(c => c.AppointmentId == appointmentId)
            .OrderBy(c => c.Id)
            .Select(c => new ChargeDto
            {
                Id = c.Id,
                Description = c.Description,
                Amount = c.Amount,
                Time = c.CreationTime,
                AddedBy = users.Where(u => u.Id == c.CreatorUserId).Select(u => u.Name).FirstOrDefault(),
                IsVoided = c.VoidedAt != null,
                VoidReason = c.VoidReason
            })
            .ToListAsync();
    }

    private Task CheckAsync(string permission)
    {
        return _transaction.ReadAsync(() => _doctorAccess.CheckForWorkAsync(permission));
    }

    private async Task<IQueryable<PaymentDto>> QueryAsync()
    {
        var patients = await _patients.GetAllAsync();
        var appointments = (await _appointments.GetAllAsync()).AsNoTracking();
        var refunds = await _refunds.GetAllAsync();
        var owing = appointments.Where(Appointment.OwesRefund);

        return from payment in (await _payments.GetAllAsync()).AsNoTracking()
            join appointment in appointments on payment.AppointmentId equals appointment.Id
            join patient in patients on appointment.TenantPatientId equals patient.Id
            select new PaymentDto
            {
                Id = payment.Id,
                AppointmentId = appointment.Id,
                AppointmentNumber = appointment.Number,
                AppointmentStatus = appointment.Status,
                AppointmentDate = appointment.LocalDate,
                PatientName = patient.FullName,
                ServiceName = appointment.ServiceName,
                TotalPrice = appointment.Price + appointment.ExtraCharges,
                Method = payment.Method,
                PaymentAccountId = payment.PaymentAccountId,
                Amount = payment.Amount,
                Status = payment.Status,
                ReferenceNumber = payment.ReferenceNumber,
                ReceiptFileId = payment.ReceiptFileId,
                RejectReason = payment.RejectReason,
                Time = payment.CreationTime,
                Refunded = refunds.Where(r => r.AppointmentPaymentId == payment.Id).Sum(r => r.Amount),
                OwesRefund = owing.Any(a => a.Id == appointment.Id)
            };
    }
}
