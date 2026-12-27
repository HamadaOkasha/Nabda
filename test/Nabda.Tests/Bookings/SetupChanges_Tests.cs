using Abp.Application.Services.Dto;
using Abp.Timing;
using Abp.UI;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Branches.Dto;
using Nabda.Dto;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Tests.Branches;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Bookings;

/// <summary>The setup services with the real appointments behind <see cref="IAffectedAppointments"/>.</summary>
public class SetupChanges_Tests : ClinicSetupTestBase
{
    public SetupChanges_Tests()
        : base(fakeAppointments: false)
    {
        LoginAsDefaultTenantAdmin();
        AddDoctor(UserType.Doctor, 1);
    }

    private IBranchAppService Branches => Resolve<IBranchAppService>();

    private IServiceAppService Services => Resolve<IServiceAppService>();

    [Fact]
    public async Task Coming_Appointments_Should_Be_Confirmed_Before_Booking_Stops_And_Keep_From_Deleting()
    {
        var branchId = await CreateBranchAsync();
        var serviceId = (await Services.CreateAsync(
            new CreateServiceDto { NameAr = "كشف", Type = ServiceType.Consultation, Price = 200, DurationMinutes = 30 })).Id;
        await Services.SetBranchesAsync(new SetServiceBranchesDto { Id = serviceId, BranchIds = new List<int> { branchId } });

        var tomorrow = Clock.Now.AddDays(1);
        var expected = new[]
        {
            Add(branchId, serviceId, tomorrow, AppointmentStatus.Confirmed),
            Add(branchId, serviceId, tomorrow.AddHours(1), AppointmentStatus.Pending)
        };
        // None of these counts
        Add(branchId, serviceId, tomorrow.AddHours(2), AppointmentStatus.CancelledByPatient);
        Add(branchId, serviceId, Clock.Now.AddDays(-10), AppointmentStatus.Confirmed);
        Add(branchId + 100, serviceId + 100, tomorrow, AppointmentStatus.Confirmed);

        foreach (var confirmed in new[] { 0, 1 })
        {
            var paused = await Branches.PauseAsync(
                new ConfirmChangeDto { Id = branchId, ConfirmedAppointmentCount = confirmed });
            var deactivated = await Services.DeactivateAsync(
                new ConfirmChangeDto { Id = serviceId, ConfirmedAppointmentCount = confirmed });

            paused.Saved.ShouldBeFalse();
            deactivated.Saved.ShouldBeFalse();
            paused.AffectedAppointmentIds.ShouldBe(expected);
            deactivated.AffectedAppointmentIds.ShouldBe(expected);
        }

        await Should.ThrowAsync<UserFriendlyException>(() => Branches.DeleteAsync(new EntityDto(branchId)));
        await Should.ThrowAsync<UserFriendlyException>(() => Services.DeleteAsync(new EntityDto(serviceId)));

        (await Branches.PauseAsync(new ConfirmChangeDto { Id = branchId, ConfirmedAppointmentCount = 2 }))
            .Saved.ShouldBeTrue();
        (await Services.DeactivateAsync(new ConfirmChangeDto { Id = serviceId, ConfirmedAppointmentCount = 2 }))
            .Saved.ShouldBeTrue();
    }

    private async Task<int> CreateBranchAsync()
    {
        return (await Branches.CreateAsync(
            new CreateBranchDto { Name = "b", Address = "a", GeoUnitId = MarkazId() })).Id;
    }

    /// <summary>A row as it is: the in-memory database has no booking locks to take.</summary>
    private long Add(int branchId, int serviceId, DateTime startUtc, AppointmentStatus status)
    {
        var appointment = new Appointment
        {
            TenantId = 1, DoctorId = 1, BranchId = branchId, ServiceId = serviceId, ScheduleSessionId = 1,
            SessionDate = DateOnly.FromDateTime(startUtc), LocalDate = DateOnly.FromDateTime(startUtc),
            StartUtc = startUtc, EndUtc = startUtc.AddMinutes(30), BlockedUntilUtc = startUtc.AddMinutes(30),
            Status = status, ServiceName = "s", Number = Guid.NewGuid().ToString("N")[..Appointment.NumberLength]
        };
        UsingDbContext(1, context => context.Appointments.Add(appointment));

        return appointment.Id;
    }
}
