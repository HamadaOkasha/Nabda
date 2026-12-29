using Abp;
using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Authorization.Users;
using Abp.Runtime.Session;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Auditing;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Bookings.Dto;
using Nabda.Features;
using Nabda.Medical;
using Nabda.Medical.Dto;
using Nabda.MultiTenancy;
using Nabda.Offline;
using Nabda.Offline.Dto;
using Nabda.Payments;
using Nabda.Queue;
using Nabda.Scheduling;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>A clinic that loses its internet, and what its devices bring back.</summary>
public class Offline_Tests : OpenClinicSqlTestBase, IDisposable
{
    private static readonly string[] ReceptionRights =
    {
        PermissionNames.Clinic_Queue, PermissionNames.Clinic_Appointments_View, PermissionNames.Clinic_Appointments_Create,
        PermissionNames.Clinic_Payments_Verify, PermissionNames.Clinic_Payments_View, PermissionNames.Clinic_Patients_View
    };

    private readonly IClockProvider _originalClock = Clock.Provider;

    private TestClock Time { get; } = new();

    public Offline_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        Clock.Provider = Time;
    }

    public void Dispose()
    {
        Clock.Provider = _originalClock;
    }

    private IOfflineDeviceAppService Devices => Resolve<IOfflineDeviceAppService>();

    private IOfflineSyncAppService Sync => Resolve<IOfflineSyncAppService>();

    private ISyncConflictAppService Conflicts => Resolve<ISyncConflictAppService>();

    private QueueManager Queue => Resolve<QueueManager>();

    /// <summary>A browser with one user.</summary>
    private class Device
    {
        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        private int _sequence;

        public Clinic Clinic { get; init; }

        public long UserId { get; set; }

        public Guid Id { get; set; }

        public long RowId { get; set; }

        public int Code { get; set; }

        /// <summary>What was done and not sent.</summary>
        public List<string> Pending { get; } = new();

        public string PublicKey => Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());

        public string Sign(string challenge, long userId) => Convert.ToBase64String(_key.SignData(
            Encoding.UTF8.GetBytes(DeviceSecrets.GetSignedText(Id, userId, challenge)), HashAlgorithmName.SHA256));

        public Guid Do(OfflineOperationType type, long? appointmentId, Action<OfflineOperationDto> more = null)
        {
            var operation = new OfflineOperationDto
            {
                Id = Guid.NewGuid(), Sequence = ++_sequence, Type = type, ExecutedAt = Clock.Now, AppointmentId = appointmentId
            };
            if (type is OfflineOperationType.CheckIn or OfflineOperationType.Start)
            {
                (operation.ScheduleSessionId, operation.SessionDate) = (Clinic.SessionId, Monday);
            }

            if (type == OfflineOperationType.CheckIn)
            {
                operation.QueueNumber = Code * 1000 + _sequence;
            }

            more?.Invoke(operation);
            Pending.Add(OfflineOperations.Write(operation));

            return operation.Id;
        }
    }

    [Fact]
    public async Task A_Day_Without_Internet_Should_Arrive_Whole_And_Only_Once()
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var ids = new List<long> { await BookAsync(clinic, 10), await BookAsync(clinic, 11), await BookAsync(clinic, 12) };

        // Both devices lose the connection, so neither knows what the other does
        SetTime(10, 0);
        reception.Do(OfflineOperationType.CheckIn, ids[0]);
        reception.Do(OfflineOperationType.CheckIn, ids[1]);
        reception.Do(OfflineOperationType.Call, ids[0]);
        SetTime(10, 5);
        doctor.Do(OfflineOperationType.RecordViewed, ids[0]);
        doctor.Do(OfflineOperationType.Start, ids[0]);
        doctor.Do(OfflineOperationType.SaveVisit, ids[0], o => o.Visit = new OfflineVisitDto { Diagnosis = "Flu" });
        SetTime(10, 15);
        doctor.Do(OfflineOperationType.SaveVisit, ids[0], o => o.Visit = new OfflineVisitDto { Diagnosis = "Flu, mild", VersionNumber = 1 });
        doctor.Do(OfflineOperationType.Finish, ids[0]);
        reception.Do(OfflineOperationType.CashPayment, ids[0], o => o.Amount = 100);
        var walkIn = reception.Do(OfflineOperationType.Book, null, o => o.Booking = Booking(clinic, null, isWalkIn: true));
        reception.Do(OfflineOperationType.CheckIn, null, o => o.BookingOperationId = walkIn);
        SetTime(10, 20);
        reception.Do(OfflineOperationType.SetUrgent, null, o => (o.BookingOperationId, o.UrgentReason) = (walkIn, "Pain"));
        reception.Do(OfflineOperationType.Call, null, o => o.BookingOperationId = walkIn);
        reception.Do(OfflineOperationType.Skip, null, o => o.BookingOperationId = walkIn);
        reception.Do(OfflineOperationType.Leave, ids[1]);

        SetTime(15, 0);
        var sent = reception.Pending.Count + doctor.Pending.Count;
        // The doctor is back first, and each batch is sent three times at once: the answers were lost
        var results = await PushAsync(doctor);
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() => PushAsync(reception))));
        var again = await PushAsync(reception);
        (await PushAsync(doctor)).Select(r => (r.Id, r.Result)).ShouldBe(results.Select(r => (r.Id, r.Result)));

        results.Concat(again).ShouldAllBe(r => r.Result == SyncResult.Applied);
        (await CountAsync<SyncOperation>(clinic)).ShouldBe(sent);
        (await CountAsync<SyncConflict>(clinic)).ShouldBe(0);
        (await CountAsync<Appointment>(clinic)).ShouldBe(4);
        (await CountAsync<AppointmentPayment>(clinic)).ShouldBe(1);
        (await CountAsync<MedicalVisitVersion>(clinic)).ShouldBe(2);
        again[2].Reason.ShouldBe(SyncReason.Superseded); // Called after the doctor had finished

        var seen = await EntryAsync(clinic, ids[0]);
        (seen.Status, seen.DisplayNumber).ShouldBe((QueueStatus.Completed, $"F{reception.Code * 1000 + 1}"));
        seen.CheckInTime.ShouldBe(Local(10, 0), TimeSpan.FromSeconds(30));
        seen.StartTime.Value.ShouldBe(Local(10, 5), TimeSpan.FromSeconds(30));
        seen.EndTime.Value.ShouldBe(Local(10, 15), TimeSpan.FromSeconds(30));
        (await EntryAsync(clinic, ids[1])).Status.ShouldBe(QueueStatus.Left);
        var added = again.Single(r => r.Id == walkIn).AppointmentId.Value;
        var late = await EntryAsync(clinic, added);
        (late.Status, late.UrgentReason).ShouldBe((QueueStatus.Skipped, "Pain"));
        (await InClinicAsync(clinic, c => c.AppointmentPayments.Select(p => p.CreationTime).SingleAsync()))
            .ShouldBe(Local(10, 15), TimeSpan.FromSeconds(30));
        (await LogAsync(clinic, doctor.UserId)).ShouldBe(new[] { "MedicalRecord View", "MedicalVisit Update", "MedicalVisit Update" });
    }

    [Fact]
    public async Task Offline_Bookings_Should_Take_Only_The_Places_Of_The_Clinic()
    {
        var (clinic, _, reception) = await CreateOfflineClinicAsync();
        SetTime(9, 0);
        var package = await PackageAsync(reception);
        // The last four places are kept, and the last one is too short for the service
        package.Places.Where(p => p.Date == Monday).Select(p => p.StartTime.Value.ToString("HH:mm"))
            .ShouldBe(new[] { "13:00", "13:15", "13:30" });
        package.Sessions.Single(s => s.IsToday).FreePlaces.ShouldBe(4);

        SetTime(9, 10); // Silent for ten minutes
        using (ActFor(clinic))
        {
            // The rest of the clinic leaves the places alone, and the patients book the others as always
            (await Should.ThrowAsync<UserFriendlyException>(() => BookByClinicAsync(Choice(clinic, 13)))).Message
                .ShouldContain("Reception computer");
            await BookByClinicAsync(Choice(clinic, 10));
            await ConfirmAsync(await HoldAsync(clinic, 11));
        }

        reception.Do(OfflineOperationType.Book, null, o => o.Booking = Booking(clinic, 13));
        reception.Do(OfflineOperationType.Book, null, o => o.Booking = Booking(clinic, 13)); // The same time
        reception.Do(OfflineOperationType.Book, null, o => o.Booking = Booking(clinic, 12)); // Not a place of the clinic
        SetTime(9, 30);
        var results = await PushAsync(reception);

        results.Select(r => r.Result).ShouldBe(new SyncResult?[] { SyncResult.Applied, SyncResult.Conflict, SyncResult.Conflict });
        (await CountAsync<Appointment>(clinic)).ShouldBe(3);

        // The patient gets another time, and what was done for them follows
        using var user = Use(reception);
        var open = await Conflicts.GetAllAsync(new GetSyncConflictsDto());
        open.TotalCount.ShouldBe(2);
        open.Items.ShouldAllBe(c => c.CanResolve && c.PatientName == "Sara Omar" && c.DeviceName == "Reception computer");
        await Should.ThrowAsync<UserFriendlyException>(() => Conflicts.ApplyAsync(new ApplySyncConflictDto { Id = open.Items[0].Id }));
        (await Conflicts.ApplyAsync(new ApplySyncConflictDto
        {
            Id = open.Items[0].Id,
            Place = new ApplyPlaceDto { ScheduleSessionId = clinic.SessionId, SessionDate = Monday, StartUtc = At(Monday, 13, 30).StartUtc }
        })).Applied.ShouldBe(1);
        await Conflicts.DismissAsync(new DismissSyncConflictDto { Id = open.Items[1].Id, Note = "They will call" });
        (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).TotalCount.ShouldBe(0);
        (await Conflicts.GetAllAsync(new GetSyncConflictsDto { IsClosed = true })).Items.Select(c => c.Status)
            .ShouldBe(new[] { SyncConflictStatus.Dismissed, SyncConflictStatus.Applied }, ignoreOrder: true);
        await Should.ThrowAsync<UserFriendlyException>(() => Conflicts.ApplyAsync(new ApplySyncConflictDto { Id = open.Items[1].Id }));
        (await InClinicAsync(clinic, c => c.Appointments.CountAsync(a => a.UsesReservedSlot))).ShouldBe(2);
    }

    [Fact]
    public async Task No_More_Walk_Ins_Than_The_Clinic_Keeps_Places()
    {
        var (clinic, _, reception) = await CreateOfflineClinicAsync();
        SetTime(10, 30);
        for (var i = 0; i < 5; i++)
        {
            reception.Do(OfflineOperationType.Book, null, o => o.Booking = Booking(clinic, null, isWalkIn: true));
        }

        (await PushAsync(reception)).Select(r => r.Result).ShouldBe(new SyncResult?[]
        {
            SyncResult.Applied, SyncResult.Applied, SyncResult.Applied, SyncResult.Applied, SyncResult.Conflict
        });
    }

    [Theory]
    [InlineData(VisitChoice.Offline, "Written offline")]
    [InlineData(VisitChoice.Server, "Written online")]
    [InlineData(VisitChoice.Merged, "Both")]
    public async Task Notes_Written_On_Two_Devices_Should_Both_Be_Kept(VisitChoice choice, string expected)
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var id = await BookAsync(clinic, 10);
        SetTime(10, 0);
        doctor.Do(OfflineOperationType.Start, id);
        await PushAsync(doctor);
        doctor.Pending.Clear();
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto { Diagnosis = "Written offline" });
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto { Diagnosis = "Offline, second", VersionNumber = 1 });
        doctor.Do(OfflineOperationType.Finish, id);
        using (Use(doctor))
        {
            await Resolve<IMedicalVisitAppService>().SaveAsync(new SaveMedicalVisitInput { AppointmentId = id, Diagnosis = "Written online" });
        }

        var results = await PushAsync(doctor);

        // The second counts on the first, so it must not land on top of what someone else wrote
        results.Select(r => (r.Result, r.Reason)).ShouldBe(new (SyncResult?, SyncReason)[]
        {
            (SyncResult.Conflict, SyncReason.Superseded), (SyncResult.Conflict, SyncReason.DependsOnConflict),
            (SyncResult.Applied, SyncReason.None)
        });
        using (Use(reception))
        {
            var hidden = (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items;
            hidden.Count.ShouldBe(2);
            hidden.ShouldAllBe(c => !c.CanResolve);
            (await Conflicts.GetAsync(new EntityDto<long>(hidden[0].Id))).Visit.ShouldBeNull();
            await Should.ThrowAsync<AbpAuthorizationException>(() => Conflicts.ApplyAsync(new ApplySyncConflictDto { Id = hidden[0].Id }));
            await Should.ThrowAsync<AbpAuthorizationException>(() =>
                Conflicts.DismissAsync(new DismissSyncConflictDto { Id = hidden[0].Id, Note = "x" }));
        }

        using var user = Use(doctor);
        var first = (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items[0].Id;
        var details = await Conflicts.GetAsync(new EntityDto<long>(first));
        (details.Visit.Diagnosis, details.ServerVisit.Diagnosis).ShouldBe(("Written offline", "Written online"));
        ApplySyncConflictDto Choose(VisitChoice? which, int version) => new()
        {
            Id = first, VisitChoice = which, Visit = new OfflineVisitDto { VersionNumber = version, Diagnosis = "Both" }
        };
        await Should.ThrowAsync<UserFriendlyException>(() => Conflicts.ApplyAsync(Choose(choice, 7)));
        await Should.ThrowAsync<UserFriendlyException>(() => Conflicts.ApplyAsync(Choose(null, 1)));
        await Conflicts.ApplyAsync(Choose(choice, 1));

        var texts = await InClinicAsync(clinic, c => c.MedicalVisitVersions.OrderBy(v => v.VersionNumber).Select(v => v.Diagnosis).ToListAsync());
        texts.Last().ShouldBe(expected);
        texts.ShouldContain("Written offline");
        texts.ShouldContain("Written online");
        (await InClinicAsync(clinic, c => c.SyncConflicts.Where(x => x.Id == first).Select(x => x.PayloadJson).SingleAsync())).ShouldBeNull();
    }

    [Fact]
    public async Task What_The_User_Or_Device_May_Not_Do_Any_More_Should_Wait_For_Someone_Who_May()
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var id = await BookAsync(clinic, 10);
        SetTime(10, 0);
        reception.Do(OfflineOperationType.CheckIn, id);
        reception.Do(OfflineOperationType.CashPayment, id, o => o.Amount = 50);
        reception.Do(OfflineOperationType.Start, id); // Never theirs
        reception.Pending.Add("{ not json");
        reception.Do(OfflineOperationType.CashPayment, id, o => o.Amount = -5);
        reception.Do(OfflineOperationType.CheckIn, 987654321);
        reception.Do(OfflineOperationType.CheckIn, id, o => o.QueueNumber = (reception.Code + 1) * 1000);
        reception.Do(OfflineOperationType.CheckIn, id, o => o.ExecutedAt = Clock.Now.AddDays(-40));
        await InClinicAsync(clinic, async c =>
        {
            c.RemoveRange(await c.UserPermissions.Where(p => p.UserId == reception.UserId && p.Name == PermissionNames.Clinic_Payments_Verify).ToListAsync());
            return true;
        });
        await ClearPermissionsAsync(reception);

        (await PushAsync(reception)).Select(r => (r.Result, r.Reason)).ShouldBe(new (SyncResult?, SyncReason)[]
        {
            (SyncResult.Applied, SyncReason.None), (SyncResult.Rejected, SyncReason.PermissionMissing),
            (SyncResult.Rejected, SyncReason.PermissionMissing), (SyncResult.Rejected, SyncReason.Invalid),
            (SyncResult.Rejected, SyncReason.Invalid), (SyncResult.Rejected, SyncReason.NotFound),
            (SyncResult.Rejected, SyncReason.Invalid), (SyncResult.Rejected, SyncReason.TooOld)
        });
        (await CountAsync<AppointmentPayment>(clinic)).ShouldBe(0);

        // The device is lost, and then it sends something
        reception.Pending.Clear();
        reception.Do(OfflineOperationType.Leave, id);
        using (Use(doctor))
        {
            await Devices.RevokeAsync(new EntityDto<long>(reception.RowId));
        }

        (await PushAsync(reception)).Single().Reason.ShouldBe(SyncReason.DeviceRevoked);
        (await EntryAsync(clinic, id)).Status.ShouldBe(QueueStatus.Waiting);
        await Should.ThrowAsync<UserFriendlyException>(() => PackageAsync(reception));

        using var user = Use(doctor);
        var waiting = (await Conflicts.GetAllAsync(new GetSyncConflictsDto { MaxResultCount = 50 })).Items;
        waiting.Count.ShouldBe(7);
        var payment = waiting.First(c => c.Type == OfflineOperationType.CashPayment && c.Reason == SyncReason.PermissionMissing);
        await Conflicts.ApplyAsync(new ApplySyncConflictDto { Id = payment.Id });
        (await CountAsync<AppointmentPayment>(clinic)).ShouldBe(1);
    }

    [Fact]
    public async Task A_Patient_Who_Came_For_A_Cancelled_Appointment_Should_Be_Admitted_By_Hand()
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var id = await BookAsync(clinic, 10);
        SetTime(9, 50);
        reception.Do(OfflineOperationType.CheckIn, id);
        reception.Do(OfflineOperationType.Call, id);
        doctor.Do(OfflineOperationType.Start, id);
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto { Diagnosis = "Flu" });
        doctor.Do(OfflineOperationType.Finish, id);
        using (ActFor(clinic))
        {
            await Bookings.CancelByClinicAsync(id, true, "By phone");
        }

        SetTime(11, 0);
        (await PushAsync(reception)).Concat(await PushAsync(doctor)).ShouldAllBe(r => r.Result == SyncResult.Conflict);
        (await InClinicAsync(clinic, c => c.Appointments.Select(a => a.Status).SingleAsync())).ShouldBe(AppointmentStatus.CancelledByPatient);

        using (Use(reception))
        {
            var arrival = (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items.First(c => c.Type == OfflineOperationType.CheckIn);
            (await Conflicts.GetAsync(new EntityDto<long>(arrival.Id))).CanAdmit.ShouldBeTrue();
            var admitted = await Conflicts.AdmitAsync(new EntityDto<long>(arrival.Id));
            (admitted.Applied, admitted.Message).ShouldBe((2, null));
            await Should.ThrowAsync<UserFriendlyException>(() => Conflicts.AdmitAsync(new EntityDto<long>(arrival.Id)));
        }

        // What the doctor did waits for the doctor, about the new appointment
        using (Use(doctor))
        {
            foreach (var conflict in (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items)
            {
                await Conflicts.ApplyAsync(new ApplySyncConflictDto { Id = conflict.Id });
            }
        }

        var appointments = await InClinicAsync(clinic, c => c.Appointments.AsNoTracking().OrderBy(a => a.Id).ToListAsync());
        appointments.Select(a => a.Status).ShouldBe(new[] { AppointmentStatus.CancelledByPatient, AppointmentStatus.Completed });
        appointments[1].TenantPatientId.ShouldBe(appointments[0].TenantPatientId);
        (await InClinicAsync(clinic, c => c.MedicalVisits.SingleAsync())).AppointmentId.ShouldBe(appointments[1].Id);
        (await EntryAsync(clinic, appointments[1].Id)).CheckInTime.ShouldBe(Local(9, 50), TimeSpan.FromSeconds(30));
        (await InClinicAsync(clinic, c => c.SyncConflicts.CountAsync(x => x.Status == SyncConflictStatus.Open))).ShouldBe(0);
    }

    [Fact]
    public async Task Work_That_Arrives_After_The_Patient_Was_Admitted_Should_Go_To_The_New_Appointment()
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var id = await BookAsync(clinic, 10);
        SetTime(9, 50);
        reception.Do(OfflineOperationType.CheckIn, id);
        doctor.Do(OfflineOperationType.Start, id);
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto { Diagnosis = "Flu" });
        doctor.Do(OfflineOperationType.Finish, id);
        using (ActFor(clinic))
        {
            await Bookings.CancelByClinicAsync(id, true, "By phone");
        }

        await PushAsync(reception);
        using (Use(reception))
        {
            var arrival = (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items.Single();
            await Conflicts.AdmitAsync(new EntityDto<long>(arrival.Id));
        }

        (await PushAsync(doctor)).ShouldAllBe(r => r.Result == SyncResult.Applied && r.AppointmentId != id);
        (await InClinicAsync(clinic, c => c.Appointments.OrderBy(a => a.Id).Select(a => a.Status).ToListAsync()))
            .ShouldBe(new[] { AppointmentStatus.CancelledByPatient, AppointmentStatus.Completed });
        (await CountAsync<QueueEntry>(clinic)).ShouldBe(1);
    }

    [Fact]
    public async Task A_Booking_For_The_Doctor_Should_Wait_For_A_Decision_Without_Stopping_The_Rest()
    {
        var (clinic, _, reception) = await CreateOfflineClinicAsync();
        SetTime(10, 0);
        var phone = NewPhone();
        await SetDoctorPhoneAsync(clinic, phone);
        reception.Do(OfflineOperationType.Book, null, o =>
        {
            o.Booking = Booking(clinic, null, isWalkIn: true);
            o.Booking.PhoneNumber = phone;
        });
        reception.Do(OfflineOperationType.Book, null, o => o.Booking = Booking(clinic, null, isWalkIn: true));

        (await PushAsync(reception)).Select(r => r.Result).ShouldBe(new SyncResult?[] { SyncResult.Conflict, SyncResult.Applied });
        (await CountAsync<Appointment>(clinic)).ShouldBe(1);

        // With the patient's own number it is booked after all
        using var session = Use(reception);
        var conflict = (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items.Single();
        await Conflicts.ApplyAsync(new ApplySyncConflictDto { Id = conflict.Id, PhoneNumber = NewPhone() });
        (await CountAsync<Appointment>(clinic)).ShouldBe(2);
    }

    [Fact]
    public async Task Work_On_A_Booking_That_Arrives_Before_It_Should_Not_Be_Lost()
    {
        var (clinic, _, reception) = await CreateOfflineClinicAsync();
        SetTime(10, 0);
        var booking = reception.Do(OfflineOperationType.Book, null, o => o.Booking = Booking(clinic, null, isWalkIn: true));
        var first = reception.Pending.ToList();
        reception.Pending.Clear();
        reception.Do(OfflineOperationType.CheckIn, null, o => o.BookingOperationId = booking);
        reception.Do(OfflineOperationType.CashPayment, null, o => (o.BookingOperationId, o.Amount) = (booking, 60));

        // The colleague who took over sends first
        var user = reception.UserId;
        reception.UserId = await CreateStaffAsync(clinic, ReceptionRights);
        (await PushAsync(reception)).ShouldAllBe(r => r.Reason == SyncReason.DependsOnConflict);
        (reception.UserId, var other) = (user, reception.UserId);
        reception.Pending.Clear();
        reception.Pending.AddRange(first);
        (await PushAsync(reception)).Single().Result.ShouldBe(SyncResult.Applied);

        reception.UserId = other;
        using var session = Use(reception);
        foreach (var conflict in (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items)
        {
            await Conflicts.ApplyAsync(new ApplySyncConflictDto { Id = conflict.Id });
        }

        (await CountAsync<QueueEntry>(clinic)).ShouldBe(1);
        (await CountAsync<AppointmentPayment>(clinic)).ShouldBe(1);
    }

    [Fact]
    public async Task A_Booking_Device_Should_Get_Its_Places_Again_After_An_Outage()
    {
        var (_, _, reception) = await CreateOfflineClinicAsync();
        SetTime(9, 0);
        var before = (await PackageAsync(reception)).Places.Count;
        SetTime(9, 20);

        (await PackageAsync(reception)).Places.Count.ShouldBe(before);
    }

    [Fact]
    public async Task Notes_With_A_Mistake_Should_Be_Corrected_And_Kept_As_They_Were()
    {
        var (clinic, doctor, _) = await CreateOfflineClinicAsync();
        var id = await BookAsync(clinic, 10);
        SetTime(10, 0);
        doctor.Do(OfflineOperationType.Start, id);
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto
        {
            Diagnosis = "Flu", RecommendedFollowUpDate = Monday.AddYears(9)
        });
        (await PushAsync(doctor))[1].Result.ShouldBe(SyncResult.Conflict);

        using var user = Use(doctor);
        var conflict = (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items.Single().Id;
        await Should.ThrowAsync<UserFriendlyException>(() => Conflicts.ApplyAsync(new ApplySyncConflictDto { Id = conflict }));
        ApplySyncConflictDto Merged(DateOnly date) => new()
        {
            Id = conflict, VisitChoice = VisitChoice.Merged,
            Visit = new OfflineVisitDto { Diagnosis = "Flu", RecommendedFollowUpDate = date }
        };
        await Should.ThrowAsync<UserFriendlyException>(() => Conflicts.ApplyAsync(Merged(Monday.AddYears(8))));
        await Conflicts.ApplyAsync(Merged(Monday.AddDays(7)));

        (await InClinicAsync(clinic, c => c.MedicalVisitVersions.OrderBy(v => v.VersionNumber)
            .Select(v => v.RecommendedFollowUpDate.Value).ToListAsync())).ShouldBe(new[] { Monday.AddYears(9), Monday.AddDays(7) });
        (await InClinicAsync(clinic, c => c.MedicalVisits.SingleAsync())).RecommendedFollowUpDate.ShouldBe(Monday.AddDays(7));
    }

    [Fact]
    public async Task Notes_Should_Not_Count_On_Others_That_Were_Dismissed_Meanwhile()
    {
        var (clinic, doctor, _) = await CreateOfflineClinicAsync();
        var id = await BookAsync(clinic, 10);
        SetTime(10, 0);
        doctor.Do(OfflineOperationType.Start, id);
        await PushAsync(doctor);
        doctor.Pending.Clear();
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto { Diagnosis = "Offline" });
        var first = doctor.Pending.ToList();
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto { Diagnosis = "Second", VersionNumber = 1 });
        var second = doctor.Pending.Skip(1).ToList();
        SetTime(10, 30);
        using (Use(doctor))
        {
            await Resolve<IMedicalVisitAppService>().SaveAsync(new SaveMedicalVisitInput { AppointmentId = id, Diagnosis = "Online" });
        }

        await SendAsync(first);
        using (Use(doctor))
        {
            var conflict = (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items.Single().Id;
            await Conflicts.DismissAsync(new DismissSyncConflictDto { Id = conflict, Note = "Old" });
        }

        (await SendAsync(second)).Reason.ShouldBe(SyncReason.DependsOnConflict);
        SetTime(10, 45);
        doctor.Pending.Clear();
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto { Diagnosis = "Seen both", VersionNumber = 1 });
        using (Use(doctor))
        {
            var conflict = (await Conflicts.GetAllAsync(new GetSyncConflictsDto())).Items.Single().Id;
            await Conflicts.DismissAsync(new DismissSyncConflictDto { Id = conflict, Note = "Old" });
        }

        SetTime(10, 50);
        doctor.Do(OfflineOperationType.SaveVisit, id, o => o.Visit = new OfflineVisitDto { Diagnosis = "New", VersionNumber = 1 });
        (await SendAsync(doctor.Pending.Skip(1).ToList())).Result.ShouldBe(SyncResult.Applied);

        async Task<OperationResultDto> SendAsync(List<string> operations)
        {
            doctor.Pending.Clear();
            doctor.Pending.AddRange(operations);
            return (await PushAsync(doctor)).Single();
        }
    }

    [Fact]
    public async Task Closing_A_Session_Should_Wait_For_The_Devices()
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var id = await BookAsync(clinic, 10);
        SetTime(9, 0);
        await PackageAsync(reception);
        SetTime(10, 0);
        reception.Do(OfflineOperationType.CheckIn, id);
        SetTime(14, 30);

        using (ActFor(clinic))
        {
            (await Should.ThrowAsync<UserFriendlyException>(CloseAsync)).Message.ShouldContain("Reception computer");
        }

        // Back in contact, but nothing has been sent
        await ContactAsync(reception, 1);
        using (ActFor(clinic))
        {
            await Should.ThrowAsync<UserFriendlyException>(CloseAsync);
        }

        // Only turned off, the doctor says. The patient counts as missed, until the device proves otherwise
        using (Use(doctor))
        {
            (await Devices.GetAllAsync()).Items.Single(d => d.Id == reception.RowId).PendingCount.ShouldBe(1);
            await Devices.StopWaitingAsync(new EntityDto<long>(reception.RowId));
        }

        using (ActFor(clinic))
        {
            (await CloseAsync()).Missed.ShouldBe(1);
        }

        // The next contact does not make the clinic wait again, unless there is more to send than the doctor knew of
        await ContactAsync(reception, 1);
        using (ActFor(clinic))
        {
            await CloseAsync();
        }

        await ContactAsync(reception, 2);
        using (ActFor(clinic))
        {
            await Should.ThrowAsync<UserFriendlyException>(CloseAsync);
        }

        (await PushAsync(reception)).Single().Result.ShouldBe(SyncResult.Applied);
        (await InClinicAsync(clinic, c => c.Appointments.Select(a => a.Status).SingleAsync())).ShouldBe(AppointmentStatus.Confirmed);

        Task<ClosedSession> CloseAsync() => Queue.CloseSessionAsync(clinic.DoctorId, clinic.SessionId, Monday);
    }

    [Fact]
    public async Task The_Package_Should_Have_Only_What_The_User_May_See()
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var reader = await CreateStaffAsync(clinic, PermissionNames.Clinic_Queue, PermissionNames.Clinic_Medical_View);
        await BookAsync(clinic, 10);
        var next = await InClinicAsync(clinic, async c =>
        {
            var patient = await c.TenantPatients.OrderBy(p => p.Id).LastAsync();
            c.Add(new MedicalRecord { TenantId = clinic.TenantId, TenantPatientId = patient.Id, VersionNumber = 1 });
            await c.SaveChangesAsync();
            c.Add(new MedicalRecordVersion
            {
                TenantId = clinic.TenantId, VersionNumber = 1, Allergies = "Penicillin", MedicalRecordId = c.MedicalRecords.Single().Id
            });
            return patient.Id;
        });
        SetTime(9, 0);

        var mine = await PackageAsync(doctor);
        await PackageAsync(doctor);
        (mine.Records.Single().PatientId, mine.Records.Single().Allergies).ShouldBe((next, "Penicillin"));
        mine.Places.ShouldBeNull(); // Not the booking device
        mine.Appointments.Single().LastFollowUpDate.ShouldNotBeNull();
        mine.Permissions.ShouldContain(PermissionNames.Clinic_Medical_Edit);
        (await LogAsync(clinic, doctor.UserId)).ShouldBe(new[] { "MedicalRecord Download" });
        var theirs = await PackageAsync(reception);
        theirs.Records.ShouldBeNull();
        theirs.Appointments.Single().PatientPhone.ShouldNotBeNull();
        theirs.Appointments.Single().Price.ShouldBe(100);
        await InClinicAsync(clinic, c => c.Database.ExecuteSqlAsync(
            $"UPDATE Appointments SET ExtraCharges = 50 WHERE TenantId = {clinic.TenantId}"));
        (await PackageAsync(reception)).Appointments.Single().Price.ShouldBe(150);
        theirs.Consent.Text.ShouldNotBeNullOrEmpty();

        // The same computer, with someone who may read records online but never takes them along
        reception.UserId = reader;
        var limited = await PackageAsync(reception);
        (limited.Records, limited.Places).ShouldBe((null, null));
        limited.Appointments.Single().PatientPhone.ShouldBeNull();
        limited.Appointments.Single().Price.ShouldBeNull();
        limited.Appointments.Single().LastFollowUpDate.ShouldBeNull();
        limited.Permissions.ShouldBe(new[] { PermissionNames.Clinic_Queue });

        SetTime(9, 0, Monday.AddDays(-3));
        (await PackageAsync(doctor)).Records.ShouldBeEmpty(); // Their patient comes in three days
        SetTime(9, 0, Monday.AddDays(-8));
        (await PackageAsync(doctor)).Appointments.ShouldBeEmpty();
    }

    [Fact]
    public async Task Only_One_Device_Of_A_Branch_Should_Book()
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var second = await RegisterAsync(clinic, reception.UserId, "Second");
        using (Use(reception))
        {
            await Should.ThrowAsync<AbpAuthorizationException>(() => Devices.GetAllAsync());
            await Should.ThrowAsync<AbpAuthorizationException>(() => Devices.ApproveAsync(new ApproveDeviceDto { Id = second.RowId }));
        }

        await Should.ThrowAsync<UserFriendlyException>(() => PackageAsync(second));
        SetTime(9, 0);
        await PackageAsync(reception);
        SetTime(9, 10);
        using var user = Use(doctor);
        await Should.ThrowAsync<UserFriendlyException>(() => Devices.ApproveAsync(new ApproveDeviceDto { Id = second.RowId, CanBook = true }));
        // The other one is out, and may be booking
        await Should.ThrowAsync<UserFriendlyException>(ApproveSecondAsync);
        await ContactAsync(reception, 0);
        await ApproveSecondAsync();

        var devices = (await Devices.GetAllAsync()).Items;
        devices.Where(d => d.CanBook).Select(d => d.Name).ShouldBe(new[] { "Second" });
        (await InClinicAsync(clinic, c => c.RegisteredDevices.Select(d => d.Code).Distinct().CountAsync())).ShouldBe(3);

        Task ApproveSecondAsync() => Devices.ApproveAsync(
            new ApproveDeviceDto { Id = second.RowId, BranchId = clinic.BranchId, CanBook = true });
    }

    [Fact]
    public async Task A_Device_Should_Prove_Itself_And_Delete_Its_Data_Once_Revoked()
    {
        var (clinic, doctor, reception) = await CreateOfflineClinicAsync();
        var (other, _, stranger) = await CreateOfflineClinicAsync();
        var proof = Proof(reception);
        using (Use(reception))
        {
            await Should.ThrowAsync<AbpAuthorizationException>(() => Sync.DownloadPackageAsync(Proof(stranger)));
            await Should.ThrowAsync<AbpAuthorizationException>(() => Sync.DownloadPackageAsync(
                new DeviceProofDto { DeviceId = reception.Id, Challenge = proof.Challenge, Signature = Proof(stranger).Signature }));
            await Should.ThrowAsync<AbpAuthorizationException>(() => Sync.DownloadPackageAsync(Proof(reception, doctor.UserId)));
            await Should.ThrowAsync<AbpAuthorizationException>(() => Sync.DownloadPackageAsync(
                new DeviceProofDto { DeviceId = reception.Id, Challenge = "1.AB", Signature = proof.Signature }));
            await Sync.DownloadPackageAsync(proof);
            await Should.ThrowAsync<UserFriendlyException>(() => Devices.RegisterAsync(new RegisterDeviceDto { Name = "x", PublicKey = "AAAA" }));
            Time.Offset += DeviceSecrets.ChallengeLifetime + TimeSpan.FromMinutes(1);
            await Should.ThrowAsync<AbpAuthorizationException>(() => Sync.DownloadPackageAsync(proof));
        }

        (await CheckAsync(reception)).ShouldBeFalse();
        using (Use(stranger))
        {
            await Should.ThrowAsync<AbpAuthorizationException>(() => Devices.RevokeAsync(new EntityDto<long>(reception.RowId)));
        }

        using (Use(doctor))
        {
            await Devices.RevokeAsync(new EntityDto<long>(reception.RowId));
        }

        (await CheckAsync(reception, isSigned: false)).ShouldBeFalse();
        (await CheckAsync(reception)).ShouldBeTrue();
        (await WipedAsync()).ShouldBeNull();
        (await CheckAsync(reception, isWiped: true)).ShouldBeTrue();
        (await WipedAsync()).ShouldNotBeNull();
        (await CountAsync<RegisteredDevice>(other)).ShouldBe(2);

        Task<DateTime?> WipedAsync() => InClinicAsync(clinic,
            c => c.RegisteredDevices.Where(d => d.Id == reception.RowId).Select(d => d.WipedAt).SingleAsync());

        async Task<bool> CheckAsync(Device device, bool isSigned = true, bool isWiped = false)
        {
            var signed = Proof(device, isSigned ? 0 : 5);
            return (await Devices.CheckDeviceAsync(new CheckDeviceDto
            {
                DeviceId = signed.DeviceId, Challenge = signed.Challenge, Signature = signed.Signature, IsWiped = isWiped
            })).MustWipe;
        }
    }

    [Fact]
    public async Task The_Work_Of_One_Clinic_Should_Not_Reach_Another()
    {
        var (clinic, _, _) = await CreateOfflineClinicAsync();
        var id = await BookAsync(clinic, 10);
        var (other, doctor, reception) = await CreateOfflineClinicAsync();
        SetTime(10, 0);
        reception.Do(OfflineOperationType.CheckIn, id);
        doctor.Do(OfflineOperationType.RecordViewed, id);
        reception.Do(OfflineOperationType.Book, null, o => o.Booking = Booking(clinic, 13));

        (await PushAsync(reception)).Concat(await PushAsync(doctor)).ShouldAllBe(r => r.Result == SyncResult.Rejected);
        (await CountAsync<QueueEntry>(clinic)).ShouldBe(0);
        (await CountAsync<Appointment>(clinic)).ShouldBe(1);
        (await CountAsync<SyncConflict>(clinic)).ShouldBe(0);
        (await CountAsync<SyncConflict>(other)).ShouldBe(3);
    }

    /// <summary>A clinic that keeps four places for itself, with the computers of the doctor and the reception.</summary>
    private async Task<(Clinic Clinic, Device Doctor, Device Reception)> CreateOfflineClinicAsync()
    {
        SetTime(8, 0);
        var clinic = await CreateOpenClinicAsync();
        await InClinicAsync(clinic, async c => (await c.ScheduleSessions.SingleAsync()).ClinicReservedSlots = 4);
        await InUnitOfWorkAsync(() => Resolve<TenantManager>().SetFeatureValueAsync(clinic.TenantId, NabdaFeatures.MedicalRecords, "true"));
        var doctorId = await CreateStaffAsync(clinic, ReceptionRights
            .Append(PermissionNames.Clinic_Medical_Edit).Append(PermissionNames.Clinic_Medical_View)
            .Append(PermissionNames.Clinic_Devices).ToArray());
        var doctor = await RegisterAsync(clinic, doctorId, "Doctor computer");
        var reception = await RegisterAsync(clinic, await CreateStaffAsync(clinic, ReceptionRights), "Reception computer");
        using (Use(doctor))
        {
            await Devices.ApproveAsync(new ApproveDeviceDto { Id = doctor.RowId });
            await Devices.ApproveAsync(new ApproveDeviceDto { Id = reception.RowId, BranchId = clinic.BranchId, CanBook = true });
        }

        (doctor.Code, reception.Code) = (1, 2);

        return (clinic, doctor, reception);
    }

    private async Task<Device> RegisterAsync(Clinic clinic, long userId, string name)
    {
        var device = new Device { Clinic = clinic, UserId = userId };
        using (Use(device))
        {
            device.Id = (await Devices.RegisterAsync(new RegisterDeviceDto { Name = name, PublicKey = device.PublicKey })).DeviceId;
        }

        device.RowId = await InClinicAsync(clinic,
            c => c.RegisteredDevices.Where(d => d.PublicId == device.Id).Select(d => d.Id).SingleAsync());

        return device;
    }

    private DeviceProofDto Proof(Device device, long? userId = null)
    {
        var challenge = Devices.GetChallenge().Challenge;

        return new DeviceProofDto
        {
            DeviceId = device.Id, Challenge = challenge, Signature = device.Sign(challenge, userId ?? device.UserId)
        };
    }

    private async Task<List<OperationResultDto>> PushAsync(Device device)
    {
        using var session = Use(device);
        var proof = Proof(device);

        return (await Sync.PushOperationsAsync(new PushOperationsDto
        {
            DeviceId = proof.DeviceId, Challenge = proof.Challenge, Signature = proof.Signature, Operations = device.Pending
        })).Results;
    }

    private async Task<OfflinePackageDto> PackageAsync(Device device)
    {
        using var session = Use(device);
        return await Sync.DownloadPackageAsync(Proof(device));
    }

    private async Task ContactAsync(Device device, int pending)
    {
        using var session = Use(device);
        var proof = Proof(device);
        await Devices.ContactAsync(new DeviceContactDto
        {
            DeviceId = proof.DeviceId, Challenge = proof.Challenge, Signature = proof.Signature, PendingCount = pending
        });
    }

    private IDisposable Use(Device device)
    {
        return Resolve<IAbpSession>().Use(device.Clinic.TenantId, device.UserId);
    }

    private static AppointmentRequestDto Booking(Clinic clinic, int? hour, bool isWalkIn = false)
    {
        return new AppointmentRequestDto
        {
            BranchId = clinic.BranchId, ServiceId = clinic.ServiceId, ScheduleSessionId = clinic.SessionId, SessionDate = Monday,
            StartUtc = hour == null ? null : At(Monday, hour.Value).StartUtc, IsWalkIn = isWalkIn, FullName = "Sara Omar",
            PhoneNumber = NewPhone(), ConsentVersion = "paper", Language = "ar"
        };
    }

    private async Task<long> BookAsync(Clinic clinic, int hour)
    {
        using var session = ActFor(clinic);
        var number = await BookByClinicAsync(Choice(clinic, hour));

        return await InClinicAsync(clinic, c => c.Appointments.Where(a => a.Number == number).Select(a => a.Id).SingleAsync());
    }

    private Task<QueueEntry> EntryAsync(Clinic clinic, long appointmentId)
    {
        return InClinicAsync(clinic, c => c.QueueEntries.AsNoTracking().SingleAsync(e => e.AppointmentId == appointmentId));
    }

    private Task<List<string>> LogAsync(Clinic clinic, long userId)
    {
        return InClinicAsync(clinic, c => c.Set<SensitiveAccessLog>().Where(l => l.UserId == userId)
            .OrderBy(l => l.EntityType).ThenBy(l => l.Id).Select(l => l.EntityType + " " + l.Action).ToListAsync());
    }

    private Task ClearPermissionsAsync(Device device)
    {
        return InUnitOfWorkAsync(async () =>
        {
            using var session = Use(device);
            await Resolve<Abp.Runtime.Caching.ICacheManager>().GetCache("AbpZeroUserPermissions").ClearAsync();
        });
    }

    private void SetTime(int hour, int minute, DateOnly? day = null)
    {
        Time.Offset = At(day ?? Monday, hour, minute).StartUtc.Value.AddSeconds(1) - DateTime.UtcNow;
    }

    private static DateTime Local(int hour, int minute) => At(Monday, hour, minute).StartUtc.Value;
}
