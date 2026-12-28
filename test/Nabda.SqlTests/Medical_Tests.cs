using Abp.Domain.Entities;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Medical;
using Nabda.Queue;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>What a doctor writes about a patient, also from two screens at once.</summary>
public class Medical_Tests : BookingSqlTestBase
{
    public Medical_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private MedicalRecordManager Records => Resolve<MedicalRecordManager>();

    private MedicalVisitManager Visits => Resolve<MedicalVisitManager>();

    private static MedicalRecordText Allergy(string text) => new(null, null, text, null, null);

    private static MedicalVisitText Visit(string diagnosis, DateOnly? followUp = null, params Medicine[] medicines) =>
        new("Pain", diagnosis, null, null, medicines, null, followUp);

    [Fact]
    public async Task Every_Change_Should_Keep_What_Was_Written_Before()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);

        (await SaveAsync(clinic, 0, "Penicillin")).ShouldBe(1);
        (await SaveAsync(clinic, 1, " Penicillin ")).ShouldBe(1, "Nothing has changed");
        (await SaveAsync(clinic, 1, "Penicillin, aspirin")).ShouldBe(2);
        (await SaveAsync(clinic, 2, " ")).ShouldBe(3);

        var versions = await InClinicAsync(clinic, c => c.MedicalRecordVersions.OrderBy(v => v.VersionNumber).ToListAsync());
        versions.Select(v => v.Allergies).ShouldBe(new[] { "Penicillin", "Penicillin, aspirin", null });
        await Should.ThrowAsync<InvalidOperationException>(() => InClinicAsync(clinic, async c =>
            (await c.MedicalRecordVersions.FirstAsync()).Allergies = "None"));
        await Should.ThrowAsync<InvalidOperationException>(() => InClinicAsync(clinic, async c =>
        {
            c.Remove(await c.MedicalRecordVersions.FirstAsync());
            return true;
        }));
    }

    [Fact]
    public async Task Of_Two_Screens_Only_One_Should_Save_And_The_Other_Should_Be_Told()
    {
        var clinic = await CreateClinicAsync();
        var appointmentId = await AppointmentAsync(clinic, AppointmentStatus.Completed);

        (await AtOnceAsync(clinic, i => SaveAsync(clinic, 0, "Allergy " + i))).ShouldBe(1);
        (await AtOnceAsync(clinic, i => SaveAsync(clinic, 1, "Other " + i))).ShouldBe(1);
        (await AtOnceAsync(clinic, i => Visits.SaveAsync(appointmentId, 0, Visit("Diagnosis " + i)))).ShouldBe(1);

        (await CountAsync<MedicalRecord>(clinic)).ShouldBe(1);
        (await CountAsync<MedicalRecordVersion>(clinic)).ShouldBe(2);
        (await CountAsync<MedicalVisit>(clinic)).ShouldBe(1);
        (await CountAsync<MedicalVisitVersion>(clinic)).ShouldBe(1);
    }

    [Fact]
    public async Task A_Visit_Should_Be_Written_Only_Once_The_Patient_Is_With_The_Doctor()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);
        var id = await AppointmentAsync(clinic, AppointmentStatus.Confirmed);
        await Should.ThrowAsync<UserFriendlyException>(() => Visits.SaveAsync(id, 0, Visit("Flu")));

        await InClinicAsync(clinic, c =>
        {
            c.Add(new QueueEntry
            {
                TenantId = clinic.TenantId, AppointmentId = id, BranchId = clinic.BranchId, QueueNumber = 1,
                ScheduleSessionId = clinic.SessionId, QueueDate = Monday, Status = QueueStatus.InConsultation
            });
            return Task.FromResult(true);
        });
        var visit = await Visits.SaveAsync(id, 0, Visit(
            "إنفلونزا", Monday.AddDays(14), new Medicine(" Paracetamol ", "1 x 3"), new Medicine(" ", null)));

        visit.RecommendedFollowUpDate.ShouldBe(Monday.AddDays(14));
        var version = await InClinicAsync(clinic, c => c.MedicalVisitVersions.SingleAsync());
        version.MedicinesJson.ShouldContain("Paracetamol");
        MedicalVisitManager.ReadMedicines(version.MedicinesJson).ShouldBe(new[] { new Medicine("Paracetamol", "1 x 3") });
        foreach (var wrong in new[]
                 {
                     Visit("x", Monday), Visit("x", Monday.AddDays(800)), Visit("x", null, new Medicine(null, "1 x 3")),
                     new MedicalVisitText(" ", null, null, null, null, null, null)
                 })
        {
            await Should.ThrowAsync<UserFriendlyException>(() => Visits.SaveAsync(id, 1, wrong));
        }
    }

    [Fact]
    public async Task A_Visit_Written_By_Mistake_Should_Be_Crossed_Out_And_Stay()
    {
        var clinic = await CreateClinicAsync();
        using var session = ActFor(clinic);
        var id = await AppointmentAsync(clinic, AppointmentStatus.Completed);
        var visit = await Visits.SaveAsync(id, 0, Visit("Flu", Monday.AddDays(7)));

        await Should.ThrowAsync<UserFriendlyException>(() => Visits.VoidAsync(visit.Id, 5, "Wrong patient"));
        visit = await Visits.VoidAsync(visit.Id, 1, "Wrong patient");
        (visit.IsVoided, visit.VersionNumber, visit.RecommendedFollowUpDate).ShouldBe((true, 2, null));
        var version = await InClinicAsync(clinic, c => c.MedicalVisitVersions.SingleAsync(v => v.VersionNumber == 2));
        (version.Diagnosis, version.VoidReason).ShouldBe(("Flu", "Wrong patient"));

        visit = await Visits.SaveAsync(id, 2, Visit("Cold"));
        (visit.IsVoided, visit.VersionNumber).ShouldBe((false, 3));
    }

    [Fact]
    public async Task Another_Clinic_Should_Not_Reach_Them()
    {
        var clinic = await CreateClinicAsync();
        var other = await CreateClinicAsync();
        var id = await AppointmentAsync(clinic, AppointmentStatus.Completed);
        long visitId;
        using (ActFor(clinic))
        {
            await SaveAsync(clinic, 0, "Penicillin");
            visitId = (await Visits.SaveAsync(id, 0, Visit("Flu"))).Id;
        }

        using var session = ActFor(other);
        await Should.ThrowAsync<EntityNotFoundException>(
            () => Records.SaveAsync(other.TenantId, clinic.PatientId, 0, Allergy("x")));
        await Should.ThrowAsync<EntityNotFoundException>(() => Visits.SaveAsync(id, 1, Visit("x")));
        await Should.ThrowAsync<EntityNotFoundException>(() => Visits.VoidAsync(visitId, 1, "x"));
        (await InUnitOfWorkAsync(() => Records.FindAsync(clinic.PatientId))).ShouldBeNull();
        (await CountAsync<MedicalVisitVersion>(other)).ShouldBe(0);

        // The database refuses it too
        await Should.ThrowAsync<DbUpdateException>(() => InClinicAsync(other, c =>
        {
            c.Add(new MedicalRecord { TenantId = other.TenantId, TenantPatientId = clinic.PatientId });
            return Task.FromResult(true);
        }));
    }

    private Task<int> SaveAsync(Clinic clinic, int seenVersion, string allergies)
    {
        return Records.SaveAsync(clinic.TenantId, clinic.PatientId, seenVersion, Allergy(allergies));
    }

    private async Task<long> AppointmentAsync(Clinic clinic, AppointmentStatus status)
    {
        var number = await AddRowAsync(clinic, At(Monday, 10), a => a.Status = status);

        return await InClinicAsync(clinic, c => c.Appointments.Where(a => a.Number == number).Select(a => a.Id).SingleAsync());
    }

    /// <summary>How many of ten succeed. The others must have a clear refusal.</summary>
    private async Task<int> AtOnceAsync(Clinic clinic, Func<int, Task> save)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 10).Select(i => Task.Run(async () =>
        {
            await start.Task;
            using var session = ActFor(clinic);
            try
            {
                await save(i);
                return true;
            }
            catch (UserFriendlyException)
            {
                return false;
            }
        })).ToList();
        start.SetResult();

        return (await Task.WhenAll(attempts).WaitAsync(Deadline)).Count(saved => saved);
    }
}
