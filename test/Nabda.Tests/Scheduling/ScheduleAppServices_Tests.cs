using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Runtime.Validation;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Bookings.Dto;
using Nabda.Branches;
using Nabda.Branches.Dto;
using Nabda.Scheduling;
using Nabda.Scheduling.Dto;
using Nabda.Services;
using Nabda.Services.Dto;
using Nabda.Tests.Branches;
using Nabda.Timing;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Scheduling;

/// <summary>Sessions, leave and settings, with the real appointments behind <see cref="IAffectedAppointments"/>.</summary>
public class ScheduleAppServices_Tests : ClinicSetupTestBase
{
    // A coming date and its day, so that appointments on it are in the future
    private static readonly DateOnly Day = EgyptTime.Today(Clock.Now).AddDays(14);

    public ScheduleAppServices_Tests()
        : base(fakeAppointments: false)
    {
    }

    private IScheduleSessionAppService Sessions => Resolve<IScheduleSessionAppService>();

    private IScheduleExceptionAppService Exceptions => Resolve<IScheduleExceptionAppService>();

    private IClinicSettingsAppService Settings => Resolve<IClinicSettingsAppService>();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Doctor_Should_Manage_Their_Sessions(bool paid)
    {
        ActAsOwner(paid);
        var branchId = await CreateBranchAsync();
        var first = await CreateServiceAsync();
        var second = await CreateServiceAsync();

        var created = await Sessions.CreateAsync(Input(branchId, "20:00", "01:00", s =>
        {
            s.Breaks = new List<BreakDto> { Break("00:00", "00:15"), Break("22:00", "22:30") };
            s.ServiceIds = new List<int> { second, first, first };
        }));

        var session = await GetAsync(created.Id);
        session.StartTime.ShouldBe(At("20:00"));
        session.Breaks.Select(b => b.StartTime.Value).ShouldBe(new[] { At("22:00"), At("00:00") });
        session.ServiceIds.ShouldBe(new[] { first, second });
        UsingDbContext(c => c.ScheduleBreaks.IgnoreQueryFilters().Select(b => b.TenantId)
                .Concat(c.SessionServices.IgnoreQueryFilters().Select(l => l.TenantId))
                .Concat(c.ScheduleSessions.IgnoreQueryFilters().Select(s => s.TenantId)).Distinct().ToList())
            .ShouldBe(new[] { AbpSession.TenantId });

        (await Sessions.UpdateAsync(Update(session, s =>
        {
            s.EndTime = At("23:45");
            s.Breaks = new List<BreakDto> { Break("22:00", "22:30"), Break("23:00", "23:10") };
            s.ServiceIds = new List<int> { second };
        }))).Saved.ShouldBeTrue();

        session = await GetAsync(created.Id);
        session.EndTime.ShouldBe(At("23:45"));
        session.Breaks.Select(b => b.StartTime.Value).ShouldBe(new[] { At("22:00"), At("23:00") });
        session.ServiceIds.ShouldBe(new[] { second });

        (await Sessions.GetAllAsync(new GetSessionsDto { BranchId = branchId })).TotalCount.ShouldBe(1);
        (await Sessions.GetAllAsync(new GetSessionsDto { BranchId = branchId + 1 })).TotalCount.ShouldBe(0);
        await Sessions.DeleteAsync(new EntityDto(created.Id));
        (await Sessions.GetAllAsync(new GetSessionsDto())).TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Overlapping_Sessions_Should_Be_Refused_In_All_Branches()
    {
        ActAsNewApplicant();
        var first = await CreateBranchAsync();
        var second = await CreateBranchAsync();
        await Sessions.CreateAsync(Input(first, "20:00", "01:00"));

        await OverlapsAsync(() => Sessions.CreateAsync(Input(second, "19:00", "20:05")));
        // The next day, while the first is still running
        await OverlapsAsync(() => Sessions.CreateAsync(Input(second, "00:30", "02:00", s => s.DayOfWeek = Next(Day))));
        var other = await Sessions.CreateAsync(Input(second, "17:00", "20:00"));

        await OverlapsAsync(() => Sessions.UpdateAsync(Update(other, s => s.EndTime = At("20:30"))));
        (await GetAsync(other.Id)).EndTime.ShouldBe(At("20:00"));
        // A session does not overlap itself
        (await Sessions.UpdateAsync(Update(other, s => s.StartTime = At("18:00")))).Saved.ShouldBeTrue();
    }

    [Fact]
    public async Task A_Leave_Should_Stay_While_An_Extra_Session_Replaces_What_It_Cancels()
    {
        ActAsNewApplicant();
        var branchId = await CreateBranchAsync();
        await Sessions.CreateAsync(Input(branchId, "09:00", "13:00"));
        CreateSessionDto Extra() => Input(branchId, "10:00", "12:00", s => s.ValidFrom = s.ValidTo = Day);
        await OverlapsAsync(() => Sessions.CreateAsync(Extra()));

        (await Exceptions.CreateAsync(Leave())).Saved.ShouldBeTrue();
        var leave = (await Exceptions.GetAllAsync(new GetScheduleExceptionsDto { From = Day })).Items.Single();
        var extra = await Sessions.CreateAsync(Extra());

        await Should.ThrowAsync<UserFriendlyException>(() => Exceptions.DeleteAsync(new EntityDto(leave.Id)));
        await Sessions.DeleteAsync(new EntityDto(extra.Id));
        await Exceptions.DeleteAsync(new EntityDto(leave.Id));
        (await Exceptions.GetAllAsync(new GetScheduleExceptionsDto())).TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Coming_Appointments_Should_Be_Confirmed_And_Keep_A_Session_From_Deleting()
    {
        ActAsOwner(paid: true);
        var session = await Sessions.CreateAsync(Input(await CreateBranchAsync(), "09:00", "13:00", s =>
        {
            s.Mode = ScheduleMode.Hybrid;
            s.Capacity = 6;
        }));
        var expected = new[] { AddAppointment(session, "09:00"), AddAppointment(session, "11:00") };

        // Fewer places and no online booking are for new bookings only
        (await Sessions.UpdateAsync(Update(session, s =>
        {
            s.Capacity = 1;
            s.OnlineBookingEnabled = false;
        }))).Saved.ShouldBeTrue();
        session = await GetAsync(session.Id);
        session.Capacity.ShouldBe(1);

        var refused = await Sessions.UpdateAsync(Update(session, s => s.EndTime = At("10:00")));
        refused.Saved.ShouldBeFalse();
        refused.AffectedAppointmentIds.ShouldBe(expected);
        (await GetAsync(session.Id)).EndTime.ShouldBe(At("13:00"));
        await Should.ThrowAsync<UserFriendlyException>(() => Sessions.DeleteAsync(new EntityDto(session.Id)));

        // A leave for part of the day touches only what is in it
        (await Exceptions.CreateAsync(Leave(e =>
        {
            e.StartTime = At("10:30");
            e.EndTime = At("12:00");
        }))).AffectedAppointmentIds.ShouldBe(expected.Skip(1));
        var leave = await Exceptions.CreateAsync(Leave(e => e.ConfirmedAppointmentCount = 1));
        leave.Saved.ShouldBeFalse();
        leave.AffectedAppointmentIds.ShouldBe(expected);
        (await Exceptions.GetAllAsync(new GetScheduleExceptionsDto())).TotalCount.ShouldBe(0);

        (await Exceptions.CreateAsync(Leave(e => e.ConfirmedAppointmentCount = 2))).Saved.ShouldBeTrue();
        (await Exceptions.GetAllAsync(new GetScheduleExceptionsDto())).TotalCount.ShouldBe(1);
        (await Sessions.UpdateAsync(Update(session, s =>
        {
            s.EndTime = At("10:00");
            s.ConfirmedAppointmentCount = 2;
        }))).Saved.ShouldBeTrue();
        UsingDbContext(1, c => c.Appointments.Count(a => a.Status == AppointmentStatus.Confirmed)).ShouldBe(2);
    }

    [Fact]
    public async Task A_Service_That_Was_Deleted_Should_Not_Open_The_Session_To_All_Services()
    {
        ActAsNewApplicant();
        var branchId = await CreateBranchAsync();
        var serviceId = await CreateServiceAsync();
        var session = await Sessions.CreateAsync(
            Input(branchId, "09:00", "13:00", s => s.ServiceIds = new List<int> { serviceId }));

        await Resolve<IServiceAppService>().DeleteAsync(new EntityDto(serviceId));

        session = await GetAsync(session.Id);
        session.ServiceIds.ShouldBe(new[] { serviceId });
        (await Sessions.UpdateAsync(Update(session, s => s.EndTime = At("14:00")))).Saved.ShouldBeTrue();
        (await GetAsync(session.Id)).ServiceIds.ShouldBe(new[] { serviceId });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_Doctors_Schedule_Should_Not_Be_Found(bool paid)
    {
        ActAsNewApplicant();
        var theirBranch = await CreateBranchAsync();
        var theirService = await CreateServiceAsync();
        var theirs = await Sessions.CreateAsync(Input(theirBranch, "09:00", "13:00"));
        await Exceptions.CreateAsync(Leave());
        var theirLeave = (await Exceptions.GetAllAsync(new GetScheduleExceptionsDto())).Items.Single().Id;

        ActAsOwner(paid);
        var branchId = await CreateBranchAsync();

        // The same times: the other doctor's sessions do not matter
        var mine = await Sessions.CreateAsync(Input(branchId, "09:00", "13:00"));
        await NotFoundAsync(() => GetAsync(theirs.Id));
        await NotFoundAsync(() => Sessions.UpdateAsync(Update(theirs)));
        await NotFoundAsync(() => Sessions.DeleteAsync(new EntityDto(theirs.Id)));
        await NotFoundAsync(() => Sessions.CreateAsync(Input(theirBranch, "15:00", "16:00")));
        await NotFoundAsync(() => Sessions.UpdateAsync(Update(mine, s => s.ServiceIds.Add(theirService))));
        await NotFoundAsync(() => Exceptions.DeleteAsync(new EntityDto(theirLeave)));
        await NotFoundAsync(() => Exceptions.CreateAsync(Leave(e => e.BranchId = theirBranch)));
        await NotFoundAsync(() => Exceptions.CreateAsync(Leave(e => e.ScheduleSessionId = theirs.Id)));
        (await Sessions.GetAllAsync(new GetSessionsDto())).Items.Single().Id.ShouldBe(mine.Id);
        (await Exceptions.GetAllAsync(new GetScheduleExceptionsDto())).TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Clinic_Users_Should_Need_The_Permission()
    {
        ActAsOwner(paid: true);
        var session = await Sessions.CreateAsync(Input(await CreateBranchAsync(), "09:00", "13:00"));

        AbpSession.UserId = AddUser(UserType.Receptionist, 1, PermissionNames.Clinic_Appointments_View);
        (await GetAsync(session.Id)).Id.ShouldBe(session.Id);
        (await Exceptions.GetAllAsync(new GetScheduleExceptionsDto())).TotalCount.ShouldBe(0);
        await RefusedAsync(() => Sessions.UpdateAsync(Update(session)));
        await RefusedAsync(() => Exceptions.CreateAsync(Leave()));
        await RefusedAsync(() => Settings.GetAsync());

        // Who books needs the free times; who only looks at appointments does not
        var free = new GetAvailabilityDto
        {
            BranchId = session.BranchId, ServiceId = await AsOwnerAsync(CreateServiceAsync), From = Day, To = Day
        };
        await RefusedAsync(() => Resolve<IAvailabilityAppService>().GetAsync(free));
        AbpSession.UserId = AddUser(UserType.Receptionist, 1, PermissionNames.Clinic_Appointments_Create);
        (await Resolve<IAvailabilityAppService>().GetAsync(free)).NotBookableReason.ShouldNotBeNull();
        free.To = Day.AddDays(31);
        await Should.ThrowAsync<UserFriendlyException>(() => Resolve<IAvailabilityAppService>().GetAsync(free));
        free.To = null;
        await Should.ThrowAsync<AbpValidationException>(() => Resolve<IAvailabilityAppService>().GetAsync(free));

        AbpSession.UserId = AddUser(UserType.Receptionist, 1);
        await RefusedAsync(() => GetAsync(session.Id));
        await RefusedAsync(() => Exceptions.GetAllAsync(new GetScheduleExceptionsDto()));
    }

    [Fact]
    public async Task Impossible_Input_Should_Be_Refused()
    {
        ActAsNewApplicant();
        var branchId = await CreateBranchAsync();

        foreach (var change in new Action<CreateSessionDto>[]
                 {
                     s => s.EndTime = s.StartTime,
                     s => s.SlotMinutes = 4,
                     s => s.Capacity = 5,
                     s => s.Mode = ScheduleMode.DailyCapacity,
                     s => s.ClinicReservedSlots = 100,
                     s => s.ValidTo = s.ValidFrom.Value.AddDays(-1),
                     s => s.DayOfWeek = Next(s.ValidFrom.Value, s.ValidTo = s.ValidFrom),
                     s => s.Breaks.Add(Break("08:00", "09:30"))
                 })
        {
            await Should.ThrowAsync<UserFriendlyException>(
                () => Sessions.CreateAsync(Input(branchId, "09:00", "13:00", change)));
        }

        foreach (var change in new Action<CreateSessionDto>[]
                 {
                     s => s.StartTime = new TimeOnly(9, 0, 30),
                     s => s.StartTime = null,
                     s => s.OnlineBookingEnabled = null,
                     s => s.ServiceIds = null,
                     s => s.Breaks.Add(new BreakDto { StartTime = At("10:00") })
                 })
        {
            await Should.ThrowAsync<AbpValidationException>(
                () => Sessions.CreateAsync(Input(branchId, "09:00", "13:00", change)));
        }

        await Should.ThrowAsync<UserFriendlyException>(() => Exceptions.CreateAsync(Leave(e => e.StartTime = At("09:00"))));
        await Should.ThrowAsync<UserFriendlyException>(() => Exceptions.CreateAsync(Leave(e => e.ToDate = Day.AddDays(-1))));
        await Should.ThrowAsync<UserFriendlyException>(
            () => Exceptions.CreateAsync(Leave(e => e.ToDate = DateOnly.MaxValue)));
        (await Sessions.GetAllAsync(new GetSessionsDto())).TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task Settings_Should_Have_Defaults_And_Belong_To_The_Clinic()
    {
        ActAsNewApplicant();
        await RefusedAsync(() => Settings.GetAsync());

        ActAsOwner(paid: true);
        var settings = await Settings.GetAsync();
        settings.MinNoticeMinutes.ShouldBe(60);
        settings.MaxDaysAhead.ShouldBe(30);
        UsingDbContext(1, c => c.DoctorSettings.Count()).ShouldBe(0);

        foreach (var days in new[] { 45, 60 })
        {
            settings.MaxDaysAhead = days;
            settings.BookingPaused = true;
            await Settings.UpdateAsync(settings);
            (await Settings.GetAsync()).MaxDaysAhead.ShouldBe(days);
        }

        UsingDbContext(1, c => c.DoctorSettings.Single().TenantId).ShouldBe(1);
        settings.CancellationDeadlineHours = 49;
        await Should.ThrowAsync<UserFriendlyException>(() => Settings.UpdateAsync(settings));
        settings.CancellationDeadlineHours = null;
        await Should.ThrowAsync<AbpValidationException>(() => Settings.UpdateAsync(settings));
        (await Settings.GetAsync()).CancellationDeadlineHours.ShouldBe(6);
    }

    private async Task<T> AsOwnerAsync<T>(Func<Task<T>> action)
    {
        var userId = AbpSession.UserId;
        LoginAsDefaultTenantAdmin();
        var result = await action();
        AbpSession.UserId = userId;

        return result;
    }

    private void ActAsOwner(bool paid)
    {
        if (!paid)
        {
            ActAsNewApplicant();
            return;
        }

        LoginAsDefaultTenantAdmin();
        AddDoctor(UserType.Doctor, 1);
    }

    private static TimeOnly At(string time) => ScheduleTestData.At(time);

    private static DayOfWeek Next(DateOnly date, DateOnly? _ = null) => date.AddDays(1).DayOfWeek;

    private static BreakDto Break(string start, string end) => new() { StartTime = At(start), EndTime = At(end) };

    private static CreateSessionDto Input(int branchId, string start, string end, Action<CreateSessionDto> change = null)
    {
        var input = new CreateSessionDto
        {
            BranchId = branchId, DayOfWeek = Day.DayOfWeek, StartTime = At(start), EndTime = At(end), SlotMinutes = 15,
            OnlineBookingEnabled = true, ValidFrom = Day, Breaks = new List<BreakDto>(), ServiceIds = new List<int>()
        };
        change?.Invoke(input);
        return input;
    }

    private static UpdateSessionDto Update(SessionDto session, Action<UpdateSessionDto> change = null)
    {
        var input = new UpdateSessionDto
        {
            Id = session.Id, DayOfWeek = session.DayOfWeek, StartTime = session.StartTime, EndTime = session.EndTime,
            Mode = session.Mode, SlotMinutes = session.SlotMinutes, Capacity = session.Capacity,
            ClinicReservedSlots = session.ClinicReservedSlots, OnlineBookingEnabled = session.OnlineBookingEnabled,
            ValidFrom = session.ValidFrom, ValidTo = session.ValidTo, Breaks = session.Breaks.ToList(),
            ServiceIds = session.ServiceIds.ToList()
        };
        change?.Invoke(input);
        return input;
    }

    private static CreateScheduleExceptionDto Leave(Action<CreateScheduleExceptionDto> change = null)
    {
        var input = new CreateScheduleExceptionDto { FromDate = Day, ToDate = Day };
        change?.Invoke(input);
        return input;
    }

    private Task<SessionDto> GetAsync(int id) => Sessions.GetAsync(new EntityDto(id));

    private async Task<int> CreateBranchAsync()
    {
        return (await Resolve<IBranchAppService>().CreateAsync(
            new CreateBranchDto { Name = "b", Address = "a", GeoUnitId = MarkazId() })).Id;
    }

    private async Task<int> CreateServiceAsync()
    {
        return (await Resolve<IServiceAppService>().CreateAsync(new CreateServiceDto
        {
            NameAr = "كشف", Type = ServiceType.Consultation, Price = 200, DurationMinutes = 15
        })).Id;
    }

    /// <summary>A row as it is: the in-memory database has no booking locks to take.</summary>
    private long AddAppointment(SessionDto session, string time)
    {
        var start = ScheduleTestData.Utc(Day, time);
        var appointment = new Appointment
        {
            TenantId = 1, DoctorId = 1, BranchId = session.BranchId, ServiceId = 1, ScheduleSessionId = session.Id,
            SessionDate = Day, LocalDate = Day, StartUtc = start, EndUtc = start.AddMinutes(15),
            BlockedUntilUtc = start.AddMinutes(15), Status = AppointmentStatus.Confirmed, ServiceName = "s",
            Number = Guid.NewGuid().ToString("N")[..Appointment.NumberLength]
        };
        UsingDbContext(1, context => context.Appointments.Add(appointment));

        return appointment.Id;
    }

    private static async Task OverlapsAsync(Func<Task> action)
    {
        (await Should.ThrowAsync<UserFriendlyException>(action)).Message.ShouldContain("تتداخل");
    }

    private static Task NotFoundAsync(Func<Task> action) => Should.ThrowAsync<EntityNotFoundException>(action);

    private static Task RefusedAsync(Func<Task> action) => Should.ThrowAsync<AbpAuthorizationException>(action);
}
