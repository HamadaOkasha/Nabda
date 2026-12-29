using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Configuration;
using Abp.Domain.Uow;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Configuration;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Locking;
using Nabda.Patients;
using Nabda.Timing;
using Nabda.Validation;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Bookings;

/// <summary>
/// What one phone number has booked. The limits are for the whole platform, so this looks at every clinic, and only
/// counts leave it.
/// </summary>
public class PhoneBookings : DomainService
{
    private readonly IAppLock _appLock;
    private readonly IRepository<Appointment, long> _appointments;
    private readonly IRepository<AppointmentHold, long> _holds;
    private readonly IRepository<TenantPatient, long> _tenantPatients;
    private readonly IRepository<Patient, long> _patients;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<User, long> _users;

    public PhoneBookings(
        IAppLock appLock,
        IRepository<Appointment, long> appointments,
        IRepository<AppointmentHold, long> holds,
        IRepository<TenantPatient, long> tenantPatients,
        IRepository<Patient, long> patients,
        IRepository<Doctor> doctors,
        IRepository<User, long> users)
    {
        _appLock = appLock;
        _appointments = appointments;
        _holds = holds;
        _tenantPatients = tenantPatients;
        _patients = patients;
        _doctors = doctors;
        _users = users;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// Refuses one more hold. The phone is not proven yet, so its bookings are not looked at: the answer would tell
    /// anyone about them.
    /// </summary>
    public async Task CheckNewHoldAsync(BookingContext context, string phone)
    {
        await LockAsync(phone);
        var max = await GetAsync(AppSettingNames.BookingMaxHoldsPerPhone);

        using (EveryClinic())
        {
            var count = await (await _holds.GetAllAsync())
                .Where(AppointmentHold.LiveAt(context.Now))
                .CountAsync(h => h.Phone == phone);
            if (count >= max)
            {
                throw context.Refuse(BookingRefusal.TooManyHolds);
            }
        }
    }

    /// <summary>
    /// Refuses one more online booking on this date. What the clinics booked themselves does not count: their staff
    /// know the patient.
    /// </summary>
    /// <param name="movedAppointmentId">The appointment that moves to the date, which does not count itself.</param>
    public async Task CheckNewBookingAsync(
        BookingContext context, string phone, DateOnly date, long? movedAppointmentId = null)
    {
        await LockAsync(phone);
        var maxUpcoming = await GetAsync(AppSettingNames.BookingMaxUpcomingPerPhone);
        var maxOnDate = await GetAsync(AppSettingNames.BookingMaxPerDoctorAndDay);
        var (now, today, doctorId) = (context.Now, EgyptTime.Today(context.Now), context.DoctorId);

        using (EveryClinic())
        {
            var open = (await OfPhoneAsync(phone)).Where(a =>
                a.Id != movedAppointmentId && a.Source == AppointmentSource.Online &&
                Appointment.OpenStatuses.Contains(a.Status));

            var upcoming = await open.CountAsync(a => a.StartUtc > now || a.StartUtc == null && a.LocalDate >= today);
            var onDate = await open.CountAsync(a => a.DoctorId == doctorId && a.LocalDate == date);

            // Patients who transfer a deposit now were let through before, and book as soon as they send the receipt
            var paying = (await _holds.GetAllAsync())
                .Where(AppointmentHold.LiveAt(now)).Where(h => h.Phone == phone && h.ExtendedAt != null);
            upcoming += await paying.CountAsync();
            onDate += await paying.CountAsync(h => h.DoctorId == doctorId && h.LocalDate == date);
            if (upcoming >= maxUpcoming || onDate >= maxOnDate)
            {
                throw context.Refuse(BookingRefusal.TooManyBookings);
            }
        }
    }

    /// <summary>
    /// Refuses the doctor as a patient of their own clinic. Online only for a proven phone, or the answer would tell
    /// anyone whose number it is.
    /// </summary>
    /// <param name="phone">Normalized.</param>
    public async Task CheckIsNotDoctorAsync(BookingContext context, string phone)
    {
        var users = await _users.GetAllAsync();
        var own = await (await _doctors.GetAllAsync())
            .Where(d => d.Id == context.DoctorId)
            .Select(d => users.Where(u => u.Id == d.UserId).Select(u => u.PhoneNumber).FirstOrDefault())
            .FirstOrDefaultAsync();
        if (PhoneNumbers.TryNormalize(own, out var normalized) && normalized == phone)
        {
            throw new UserFriendlyException(L("DoctorCannotBePatient"));
        }
    }

    /// <summary>Whether the clinic must approve the next booking, because nobody came to earlier ones.</summary>
    public async Task<bool> NeedsApprovalAsync(BookingContext context, string phone)
    {
        var max = await GetAsync(AppSettingNames.BookingNoShowsBeforeApproval);
        var since = EgyptTime.Today(context.Now).AddDays(-await GetAsync(AppSettingNames.BookingNoShowDays));
        var doctorId = context.DoctorId;

        return await (await OfPhoneAsync(phone)).CountAsync(a =>
            a.DoctorId == doctorId && a.Status == AppointmentStatus.NoShow && a.LocalDate >= since) >= max;
    }

    /// <summary>For the patient, who knows both. The caller proves the phone before anything is shown.</summary>
    /// <param name="phone">Normalized.</param>
    /// <returns>Where the appointment is and who it is for, or null if number and phone do not belong together.</returns>
    [UnitOfWork(false)]
    public virtual async Task<(int TenantId, long Id, long PatientId)?> FindAsync(string number, string phone)
    {
        number = (number ?? "").Trim().ToUpperInvariant();

        using (EveryClinic())
        {
            var tenantPatients = await _tenantPatients.GetAllAsync();
            var found = await (await OfPhoneAsync(phone))
                .Where(a => a.Number == number)
                .Select(a => new
                {
                    a.TenantId, a.Id, PatientId = tenantPatients.Where(t => t.Id == a.TenantPatientId).Select(t => t.PatientId).First()
                })
                .FirstOrDefaultAsync();

            return found == null ? null : (found.TenantId, found.Id, found.PatientId);
        }
    }

    private async Task<IQueryable<Appointment>> OfPhoneAsync(string phone)
    {
        var tenantPatients = await _tenantPatients.GetAllAsync();
        var patients = await _patients.GetAllAsync();

        return (await _appointments.GetAllAsync()).AsNoTracking().Where(a =>
            tenantPatients.Any(t => t.Id == a.TenantPatientId && patients.Any(p => p.Id == t.PatientId && p.Phone == phone)));
    }

    /// <summary>Two bookings of one phone, also in two clinics, count each other.</summary>
    private Task LockAsync(string phone)
    {
        return _appLock.AcquireAsync(AppLockNames.PatientPhone(phone), BookingTransaction.LockTimeout);
    }

    private IDisposable EveryClinic()
    {
        return UnitOfWorkManager.Current.DisableFilter(NabdaDataFilters.ClinicData, AbpDataFilters.MustHaveTenant);
    }

    private Task<int> GetAsync(string setting)
    {
        return SettingManager.GetSettingValueForApplicationAsync<int>(setting);
    }
}
