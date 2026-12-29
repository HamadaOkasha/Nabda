using Shouldly;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Nabda.Tests.Architecture;

/// <summary>
/// Only the booking managers, which require the booking locks, add appointments and holds or keep a hold longer. This
/// reads the text of each file, so it catches the usual ways of doing it, not every possible one.
/// </summary>
public class BookingWrites_Tests
{
    private static readonly string[] Managers =
    {
        "Nabda.Core/Bookings/AppointmentManager.cs",
        "Nabda.Core/Bookings/AppointmentHoldManager.cs"
    };

    private static readonly string[] HoldTimeKeepers =
    {
        "Nabda.Core/Bookings/AppointmentHold.cs",
        "Nabda.Core/Bookings/AppointmentHoldManager.cs"
    };

    private static readonly Regex Extend = new(@"\.TryExtendForReceipt\s*\(");
    private static readonly Regex Expiry = new(@"\bExpiresAt\s*[+\-]?=(?!=)");
    private static readonly Regex Hold = new(@"\bAppointmentHold(Manager|s)?\b");

    private static readonly Regex Repository = new(@"\bIRepository<\s*(Appointment|AppointmentHold)\b");
    private static readonly Regex Insert = new(@"\.Insert(OrUpdate)?(AndGetId)?(Async)?\s*\(");
    private static readonly Regex SetAdd = new(
        @"(\b(Appointments|AppointmentHolds)|\bSet<(Appointment|AppointmentHold)>\(\))\s*\.Add(Range)?(Async)?\s*\(");

    [Fact]
    public void Only_The_Managers_Should_Add_Appointments_And_Holds()
    {
        var adding = NabdaCode.SourceFiles().Where(f => Adds(f.Text)).Select(f => f.File);

        // Add absences, answers to offline work, entries of the queue, payments, medical visits and rights to follow-ups, and read the appointments they are for
        adding.ShouldBe(
            Managers.Append("Nabda.Core/Queue/QueueManager.cs").Append("Nabda.Core/Payments/AppointmentPaymentManager.cs")
                .Append("Nabda.Core/Medical/MedicalVisitManager.cs").Append("Nabda.Core/FollowUps/FollowUpManager.cs")
                .Append("Nabda.Core/Absences/EmergencyAbsenceManager.cs").Append("Nabda.Application/Offline/OfflineSync.cs"),
            ignoreOrder: true);
    }

    [Theory]
    [InlineData("IRepository<Appointment, long> a; a.InsertAsync(x);", true)]
    [InlineData("IRepository<AppointmentHold, long> a; a.InsertOrUpdateAndGetId(x);", true)]
    [InlineData("context.AppointmentHolds.Add(x);", true)]
    [InlineData("context.Set<Appointment>().AddRange(x);", true)]
    [InlineData("IRepository<Appointment, long> a; a.GetAllAsync();", false)]
    [InlineData("IRepository<AppointmentStatusHistory, long> a; a.InsertAsync(x);", false)]
    public void Should_See_The_Usual_Ways_Of_Adding(string code, bool adds)
    {
        Adds(code).ShouldBe(adds);
    }

    [Fact]
    public void Only_The_Hold_And_Its_Manager_Should_Keep_A_Hold_Longer()
    {
        var keeping = NabdaCode.SourceFiles().Where(f => KeepsLonger(f.Text)).Select(f => f.File);

        keeping.ShouldBe(HoldTimeKeepers, ignoreOrder: true);
    }

    [Theory]
    [InlineData("hold.TryExtendForReceipt(now);", true)]
    [InlineData("AppointmentHold h; h.ExpiresAt = now.AddDays(1);", true)]
    [InlineData("context.AppointmentHolds.First().ExpiresAt += time;", true)]
    [InlineData("AppointmentHold h; if (h.ExpiresAt == now) { } var live = h.ExpiresAt >= now;", false)]
    [InlineData("new LoginTicket { ExpiresAt = now };", false)]
    public void Should_See_A_Hold_Being_Kept_Longer(string code, bool keeps)
    {
        KeepsLonger(code).ShouldBe(keeps);
    }

    private static bool KeepsLonger(string code)
    {
        return Extend.IsMatch(code) || Hold.IsMatch(code) && Expiry.IsMatch(code);
    }

    private static bool Adds(string code)
    {
        return SetAdd.IsMatch(code) || Repository.IsMatch(code) && Insert.IsMatch(code);
    }
}
