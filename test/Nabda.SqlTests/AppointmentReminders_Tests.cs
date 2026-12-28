using Abp.Timing;
using Microsoft.EntityFrameworkCore;
using Nabda.Bookings;
using Nabda.Features;
using Nabda.Notifications;
using Shouldly;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class AppointmentReminders_Tests : OpenClinicSqlTestBase, IDisposable
{
    private readonly IClockProvider _originalClock = Clock.Provider;

    private TestClock Time { get; } = new();

    public AppointmentReminders_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        Clock.Provider = Time;
    }

    public void Dispose()
    {
        Clock.Provider = _originalClock;
    }

    [Theory]
    [InlineData(-1, 9, 59, 0)] // More than a day before ten
    [InlineData(-1, 10, 1, 1)]
    [InlineData(-1, 20, 59, 1)]
    [InlineData(-1, 21, 1, 0)] // At night
    [InlineData(0, 7, 0, 0)]
    [InlineData(0, 9, 0, 0)] // Too late
    public async Task Should_Remind_A_Day_Before_And_Not_At_Night(int day, int hour, int minute, int expected)
    {
        var clinic = await CreateOpenClinicAsync();
        await BookAsync(clinic, 10);

        SetTime(day, hour, minute);
        await RunAsync();

        (await RemindersAsync(clinic)).ShouldBe(expected);
    }

    [Fact]
    public async Task Should_Remind_Once_And_Again_Only_After_A_Move()
    {
        var clinic = await CreateOpenClinicAsync();
        var id = await BookAsync(clinic, 10);
        SetTime(-1, 12, 0);

        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(RunAsync)));
        await RunAsync();
        (await RemindersAsync(clinic)).ShouldBe(1);

        // Moved a week on, which was told at once
        using (ActFor(clinic))
        {
            var next = Monday.AddDays(7);
            await Bookings.RescheduleByClinicAsync(
                Guid.NewGuid(), id, clinic.BranchId, clinic.SessionId, next, At(next, 10).StartUtc);
        }

        await RunAsync();
        (await RemindersAsync(clinic)).ShouldBe(1);
        SetTime(6, 12, 0);
        await RunAsync();
        (await RemindersAsync(clinic)).ShouldBe(2);
    }

    [Fact]
    public async Task Should_Not_Remind_Who_Has_Just_Had_A_Message_Or_Is_Not_Confirmed()
    {
        var clinic = await CreateOpenClinicAsync();
        using (ActFor(clinic))
        {
            await ConfirmAsync(await HoldAsync(clinic, 10)); // Waits for the clinic
        }

        SetTime(-1, 14, 0);
        await BookAsync(clinic, 12);
        await RunAsync();

        (await RemindersAsync(clinic)).ShouldBe(0);
    }

    [Fact]
    public async Task Should_Stop_When_The_Messages_Of_The_Plan_Are_Used_Up()
    {
        var clinic = await CreateOpenClinicAsync();
        await BookAsync(clinic, 10);
        await BookAsync(clinic, 12);
        SetTime(-1, 13, 0);
        await AddMessagesAsync(clinic, NabdaFeatureProvider.DefaultMaxMonthlyMessages - 1);

        await RunAsync();
        (await RemindersAsync(clinic)).ShouldBe(1);
        await AddMessagesAsync(clinic, 1);
        await RunAsync();
        (await RemindersAsync(clinic)).ShouldBe(1);

        var usage = Resolve<MessageUsage>();
        (await InUnitOfWorkAsync(() => usage.CountAsync(clinic.TenantId, new DateOnly(2030, 1, 1))))
            .ShouldBe(NabdaFeatureProvider.DefaultMaxMonthlyMessages);
        (await InUnitOfWorkAsync(() => usage.CountAsync(clinic.TenantId, new DateOnly(2029, 12, 1)))).ShouldBe(0);
    }

    private void SetTime(int dayFromMonday, int hour, int minute)
    {
        Time.Offset = At(Monday.AddDays(dayFromMonday), hour, minute).StartUtc.Value - DateTime.UtcNow;
    }

    private Task RunAsync()
    {
        return Resolve<AppointmentReminders>().RunAsync();
    }

    private async Task<long> BookAsync(Clinic clinic, int hour)
    {
        using var session = ActFor(clinic);
        var number = await BookByClinicAsync(Choice(clinic, hour));

        return await InClinicAsync(clinic,
            context => context.Appointments.Where(a => a.Number == number).Select(a => a.Id).SingleAsync());
    }

    private Task AddMessagesAsync(Clinic clinic, int count)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            context.AddRange(Enumerable.Range(0, count).Select(_ => new NotificationLog
            {
                TenantId = clinic.TenantId, Channel = NotificationChannel.Sms, Provider = "test", MaskedPhone = "x",
                Status = NotificationStatus.Sent, CreationTime = Clock.Now, AttemptedAt = Clock.Now, AttemptId = Guid.NewGuid()
            }));
            await context.SaveChangesAsync();
        });
    }

    private Task<int> RemindersAsync(Clinic clinic)
    {
        return InClinicAsync(clinic, async context => (await context.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == clinic.TenantId && m.EventType == PatientNotification.Type)
                .Select(m => m.PayloadJson).ToListAsync())
            .Count(p => JsonSerializer.Deserialize<PatientNotification.Payload>(p).Message == PatientMessage.Reminder));
    }
}
