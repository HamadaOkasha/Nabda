using Abp.Authorization.Users;
using Abp.Domain.Entities;
using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.Files;
using Nabda.Otp;
using Nabda.Patients;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Timing;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>Clinics that take bookings, and patients who have proven their phones.</summary>
public abstract class OpenClinicSqlTestBase : BookingSqlTestBase
{
    protected OpenClinicSqlTestBase(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    protected BookingManager Bookings => Resolve<BookingManager>();

    protected static PatientDetails Mona => new("Mona Ali", "test-1", "en");

    /// <summary>One for each patient: what a phone may book is limited in all clinics together.</summary>
    protected static string NewPhone() => "+20101" + RandomNumberGenerator.GetInt32(10_000_000).ToString("D7");

    /// <summary>The number that the doctor of the clinic signs in with.</summary>
    protected Task SetDoctorPhoneAsync(Clinic clinic, string phone)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var userId = await context.Doctors.Where(d => d.Id == clinic.DoctorId).Select(d => d.UserId).SingleAsync();
            var user = await context.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == userId);
            (user.TenantId, user.PhoneNumber) = (clinic.TenantId, phone);
            await context.SaveChangesAsync();
        });
    }

    /// <summary>What entering the right code gives.</summary>
    protected async Task<string> ProofAsync(string phone, OtpPurpose purpose = OtpPurpose.Booking)
    {
        var proof = RandomNumberGenerator.GetBytes(32);
        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            context.Add(new OtpCode
            {
                PublicId = Guid.NewGuid(), Phone = phone, Purpose = purpose, CodeHash = new byte[32],
                CreationTime = Clock.Now, ExpiresAt = Clock.Now.AddMinutes(5), VerifiedAt = Clock.Now,
                ProofHash = SHA256.HashData(proof), ProofExpiresAt = Clock.Now.AddMinutes(15)
            });
            await context.SaveChangesAsync();
        });

        return Convert.ToHexString(proof);
    }

    /// <summary>Confirms with a proof of the phone of the hold.</summary>
    protected async Task<string> ConfirmAsync(HeldSlot hold, Guid? key = null, string token = null, PatientDetails patient = null)
    {
        var phone = await InUnitOfWorkAsync(async () => await (await ContextAsync()).AppointmentHolds.IgnoreQueryFilters()
            .Where(h => h.PublicId == hold.PublicId).Select(h => h.Phone).SingleAsync());

        return await Bookings.ConfirmHoldAsync(
            key ?? Guid.NewGuid(), hold.PublicId, token ?? hold.Token, await ProofAsync(phone), patient ?? Mona);
    }

    protected Task<string> BookByClinicAsync(SlotChoice choice, bool isWalkIn = false, string phone = null)
    {
        return Bookings.BookByClinicAsync(
            Guid.NewGuid(), choice, isWalkIn, phone ?? NewPhone(), Mona, ConsentChannel.Paper);
    }

    protected static SlotChoice Choice(Clinic clinic, int hour, int minute = 0)
    {
        return new SlotChoice(clinic.DoctorId, clinic.BranchId, clinic.ServiceId, clinic.SessionId, Monday,
            At(Monday, hour, minute).StartUtc);
    }

    protected Task<HeldSlot> HoldAsync(Clinic clinic, int hour, int minute = 0, string phone = null)
    {
        return Bookings.HoldAsync(Guid.NewGuid(), Choice(clinic, hour, minute), phone ?? NewPhone());
    }

    protected Task<NotBookableReason?> ReasonAsync(Clinic clinic, SlotChannel channel)
    {
        return InUnitOfWorkAsync(() => Resolve<BookingEligibility>().GetReasonAsync(clinic.DoctorId, channel, Clock.Now));
    }

    protected static async Task RefusedAsync(BookingRefusal refusal, Func<Task> booking)
    {
        (await Should.ThrowAsync<BookingRefusedException>(booking)).Refusal.ShouldBe(refusal);
    }

    /// <summary>Null for each success. Any error but a refusal fails the test.</summary>
    protected async Task<IReadOnlyList<BookingRefusal?>> AllAtOnceAsync(Clinic clinic, int count, Func<Task> book)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, count).Select(_ => Task.Run(async () =>
        {
            await start.Task;
            using var session = ActFor(clinic);
            try
            {
                await book();
                return (BookingRefusal?)null;
            }
            catch (BookingRefusedException exception)
            {
                return exception.Refusal;
            }
        })).ToList();

        start.SetResult();

        return await Task.WhenAll(attempts).WaitAsync(Deadline);
    }

    /// <summary>A receptionist of the clinic, with these permissions.</summary>
    protected async Task<long> CreateStaffAsync(Clinic clinic, params string[] permissions)
    {
        var name = "s" + Guid.NewGuid().ToString("N");

        return await InClinicAsync(clinic, async context =>
        {
            var user = new User
            {
                TenantId = clinic.TenantId, UserType = UserType.Receptionist, UserName = name,
                NormalizedUserName = name.ToUpperInvariant(), Name = "Test", Surname = "Staff", IsActive = true,
                EmailAddress = name + "@test.invalid", NormalizedEmailAddress = (name + "@test.invalid").ToUpperInvariant(),
                Password = "not-used"
            };
            context.Add(user);
            await context.SaveChangesAsync();
            context.AddRange(permissions.Select(p => new UserPermissionSetting
            {
                TenantId = clinic.TenantId, UserId = user.Id, Name = p, IsGranted = true
            }));

            return user.Id;
        });
    }

    /// <summary>A clinic that patients can book: reviewed, published, and with a schedule for years ahead.</summary>
    protected async Task<Clinic> CreateOpenClinicAsync(Action<Service, DoctorSettings> change = null)
    {
        var clinic = await CreateClinicAsync();
        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            (await context.Doctors.SingleAsync(d => d.Id == clinic.DoctorId)).VerificationStatus = VerificationStatus.Approved;
            context.Add(new DoctorApplication { DoctorId = clinic.DoctorId, AgreementVersion = "1" });
            foreach (var type in new[] { DocumentType.PracticeLicense, DocumentType.SyndicateCard })
            {
                var file = new StoredFile
                {
                    Id = Guid.NewGuid(), Category = FileCategory.DoctorDocument, ContentType = "application/pdf", Size = 1,
                    Sha256 = new string('0', StoredFile.Sha256Length), StoragePath = Guid.NewGuid().ToString("N")
                };
                var document = new DoctorDocument
                {
                    DoctorId = clinic.DoctorId, Type = type, FileId = file.Id, ExpiryDate = new DateOnly(2040, 1, 1)
                };
                context.AddRange(file, document);
                context.Entry(document).Property(d => d.Status).CurrentValue = DocumentStatus.Accepted;
            }

            await context.SaveChangesAsync();
        });
        await InClinicAsync(clinic, async context =>
        {
            var branch = await context.Branches.SingleAsync();
            (branch.IsActive, branch.IsPublished) = (true, true);
            (await context.ScheduleSessions.SingleAsync()).OnlineBookingEnabled = true;
            var service = await context.Services.SingleAsync();
            var settings = new DoctorSettings { TenantId = clinic.TenantId, MaxDaysAhead = 5000 };
            change?.Invoke(service, settings);
            context.AddRange(settings, new ServiceBranch
            {
                TenantId = clinic.TenantId, OwnerDoctorId = clinic.DoctorId, ServiceId = service.Id, BranchId = branch.Id
            });
            return true;
        });

        return clinic;
    }
}
