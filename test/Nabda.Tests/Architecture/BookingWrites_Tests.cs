using Shouldly;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Nabda.Tests.Architecture;

/// <summary>
/// Only the booking managers, which require the booking locks, add appointments and holds. This reads the text of each
/// file, so it catches the usual ways of adding a row, not every possible one.
/// </summary>
public class BookingWrites_Tests
{
    private static readonly string[] Managers =
    {
        "Nabda.Core/Bookings/AppointmentManager.cs",
        "Nabda.Core/Bookings/AppointmentHoldManager.cs"
    };

    private static readonly Regex Repository = new(@"\bIRepository<\s*(Appointment|AppointmentHold)\b");
    private static readonly Regex Insert = new(@"\.Insert(OrUpdate)?(AndGetId)?(Async)?\s*\(");
    private static readonly Regex SetAdd = new(
        @"(\b(Appointments|AppointmentHolds)|\bSet<(Appointment|AppointmentHold)>\(\))\s*\.Add(Range)?(Async)?\s*\(");

    [Fact]
    public void Only_The_Managers_Should_Add_Appointments_And_Holds()
    {
        var adding = NabdaCode.SourceFiles().Where(f => Adds(f.Text)).Select(f => f.File);

        adding.ShouldBe(Managers, ignoreOrder: true);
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

    private static bool Adds(string code)
    {
        return SetAdd.IsMatch(code) || Repository.IsMatch(code) && Insert.IsMatch(code);
    }
}
