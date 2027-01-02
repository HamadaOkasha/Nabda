using Abp.Application.Services;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Uow;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Nabda.Bookings;
using Nabda.Doctors;
using Nabda.Otp;
using Nabda.Patients;
using Nabda.Payments;
using Nabda.PublicPages.Dto;
using Nabda.PublicPages.Guests;
using Nabda.Services;
using Nabda.Validation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>
/// For the Razor pages only: it is not an API. It has no unit of work, because a booking opens its own transaction and
/// a code is never sent inside one.
/// </summary>
[RemoteService(false)]
[AbpAllowAnonymous]
[DisableAuditing]
[UnitOfWork(IsDisabled = true)]
public class GuestBookingAppService : NabdaAppServiceBase, IGuestBookingAppService
{
    private readonly PublicDoctorFinder _finder;
    private readonly GuestTimes _times;
    private readonly GuestCodes _codes;
    private readonly OtpManager _otp;
    private readonly BookingManager _bookings;
    private readonly PatientManager _patients;
    private readonly AppointmentPaymentManager _payments;
    private readonly GuestPayments _guestPayments;

    public GuestBookingAppService(
        PublicDoctorFinder finder,
        GuestTimes times,
        GuestCodes codes,
        OtpManager otp,
        BookingManager bookings,
        PatientManager patients,
        AppointmentPaymentManager payments,
        GuestPayments guestPayments)
    {
        _finder = finder;
        _times = times;
        _codes = codes;
        _otp = otp;
        _bookings = bookings;
        _patients = patients;
        _payments = payments;
        _guestPayments = guestPayments;
    }

    public async Task<PublicTimesDto> GetTimesAsync(string slug, int branchId, int serviceId, DateOnly? from)
    {
        var doctor = await FindOpenAsync(slug);
        if (doctor == null)
        {
            return null;
        }

        using (ActFor(doctor))
        {
            return await _times.GetAsync(doctor.Id, branchId, serviceId, from);
        }
    }

    public async Task<PublicOfferDto> FindOfferAsync(
        string slug, int branchId, int serviceId, string slot, Guid? heldId = null, string heldToken = null)
    {
        var doctor = await FindOpenAsync(slug);
        if (doctor == null)
        {
            return null;
        }

        using (ActFor(doctor))
        {
            var ownHoldId = heldId == null ? null : await _bookings.FindHoldIdAsync(heldId.Value, heldToken);

            return await _times.FindAsync(doctor.Id, branchId, serviceId, SlotCode.Parse(slot), ownHoldId);
        }
    }

    public async Task<HeldTimeDto> HoldAsync(HoldTimeDto input)
    {
        // Before anything about the patient is saved
        if (input.ConsentVersion != ConsentText.CurrentVersion)
        {
            throw new UserFriendlyException(L("PatientConsentRequired"));
        }

        if (!PhoneNumbers.TryNormalize(input.Phone, out var phone))
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        var name = _patients.CleanName(input.FullName);
        var slot = SlotCode.Parse(input.Slot);
        var doctor = await FindOpenAsync(input.Slug);
        if (doctor == null || slot == null)
        {
            throw new UserFriendlyException(L("BookingNotAvailable"));
        }

        using (ActFor(doctor))
        {
            var held = await _bookings.HoldAsync(input.Key, new SlotChoice(
                doctor.Id, input.BranchId, input.ServiceId, slot.ScheduleSessionId, slot.SessionDate, slot.StartUtc), phone,
                new PatientAnswers(input.Age, input.Gender, input.HasReferral));
            if (!held.IsLive)
            {
                throw new UserFriendlyException(L("BookingHoldExpired")); // An old form, sent again
            }

            GuestCodeDto code;
            try
            {
                code = await _codes.SendAsync(phone, OtpPurpose.Booking, Operation(held.PublicId), doctor.TenantId.Value);
            }
            catch
            {
                // Nobody could confirm it, and the limits of the codes are what stop a script from holding every time
                await _bookings.ReleaseHoldAsync(held.PublicId, held.Token);
                throw;
            }

            return new HeldTimeDto
            {
                PublicId = held.PublicId,
                Token = held.Token,
                Phone = phone,
                FullName = name,
                Date = held.Date,
                Time = held.StartTime,
                ExpiresAt = held.ExpiresAt,
                DepositDue = held.DepositDue,
                Code = code
            };
        }
    }

    public async Task<GuestCodeDto> SendAgainAsync(string slug, Guid publicId, string phone)
    {
        var doctor = await GetOpenAsync(slug);

        return await _codes.SendAgainAsync(phone, OtpPurpose.Booking, Operation(publicId), doctor.TenantId.Value);
    }

    public async Task<GuestCodeDto> SendBySmsAsync(string slug, Guid reference, string phone)
    {
        var doctor = await GetOpenAsync(slug);

        return await _codes.SendBySmsAsync(reference, phone, OtpPurpose.Booking, doctor.TenantId.Value);
    }

    public Task<string> VerifyAsync(Guid reference, string phone, string code)
    {
        return _otp.VerifyAsync(reference, phone, OtpPurpose.Booking, code);
    }

    public Task<bool> IsCodeUsedAsync(Guid reference) => _otp.IsVerifiedAsync(reference);

    public async Task<string> ConfirmAsync(ConfirmTimeDto input)
    {
        var doctor = await GetOpenAsync(input.Slug);
        using (ActFor(doctor))
        {
            return await _bookings.ConfirmHoldAsync(
                input.Key, input.PublicId, input.Token, input.Proof,
                new PatientDetails(input.FullName, input.ConsentVersion, CurrentLanguage));
        }
    }

    public async Task<DateTime> StartPaymentAsync(string slug, Guid publicId, string token, string proof)
    {
        using (ActFor(await GetOpenAsync(slug)))
        {
            return await _bookings.StartPaymentAsync(publicId, token, proof);
        }
    }

    public async Task<DateTime?> FindPaymentDeadlineAsync(string slug, Guid publicId, string token)
    {
        using (ActFor(await GetOpenAsync(slug)))
        {
            return await _bookings.FindPaymentDeadlineAsync(publicId, token);
        }
    }

    public async Task<List<GuestPaymentAccountDto>> GetPaymentAccountsAsync(string slug)
    {
        using (ActFor(await GetOpenAsync(slug)))
        {
            return await _guestPayments.GetAccountsAsync();
        }
    }

    public async Task<string> PayAsync(ConfirmTimeDto input, GuestReceiptDto receipt)
    {
        using (ActFor(await GetOpenAsync(input.Slug)))
        {
            return await _payments.BookAsync(
                input.Key, input.PublicId, input.Token,
                new PatientDetails(input.FullName, input.ConsentVersion, CurrentLanguage),
                new PaidMoney(receipt.Method, receipt.Amount, receipt.ReferenceNumber, receipt.PaymentAccountId),
                receipt.File);
        }
    }

    public async Task<string> FindConfirmedAsync(string slug, Guid publicId, string token)
    {
        var doctor = await _finder.FindAsync(slug);
        if (doctor?.TenantId == null)
        {
            return null;
        }

        using (ActFor(doctor))
        {
            return await _bookings.FindConfirmedAsync(publicId, token);
        }
    }

    public async Task ReleaseAsync(string slug, Guid publicId, string token)
    {
        var doctor = await _finder.FindAsync(slug);
        if (doctor?.TenantId == null)
        {
            return; // The time runs out by itself
        }

        using (ActFor(doctor))
        {
            await _bookings.ReleaseHoldAsync(publicId, token);
        }
    }

    private static string CurrentLanguage => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" ? "ar" : "en";

    private static string Operation(Guid publicId) => publicId.ToString("N");

    private IDisposable ActFor(Doctor doctor) => AbpSession.Use(doctor.TenantId, null);

    private async Task<Doctor> GetOpenAsync(string slug)
    {
        return await FindOpenAsync(slug) ?? throw new UserFriendlyException(L("BookingNotAvailable"));
    }

    private async Task<Doctor> FindOpenAsync(string slug)
    {
        var doctor = await _finder.FindAsync(slug);

        return doctor != null && await _finder.GetBookingStateAsync(doctor, Clock.Now) == PublicBookingState.Open
            ? doctor
            : null;
    }
}
