using Nabda.Bookings;
using Shouldly;
using System;
using System.Linq;
using Xunit;

namespace Nabda.Tests.Bookings;

public class AppointmentStatus_Tests
{
    [Theory]
    [InlineData(AppointmentStatus.Pending, "Confirmed,ReschedulingPending,CancelledByDoctor,CancelledByPatient")]
    [InlineData(AppointmentStatus.Confirmed, "ReschedulingPending,Completed,CancelledByDoctor,CancelledByPatient,NoShow")]
    [InlineData(AppointmentStatus.ReschedulingPending, "Confirmed,CancelledByDoctor,CancelledByPatient")]
    [InlineData(AppointmentStatus.Completed, "")]
    [InlineData(AppointmentStatus.CancelledByDoctor, "")]
    [InlineData(AppointmentStatus.CancelledByPatient, "")]
    [InlineData(AppointmentStatus.NoShow, "")]
    public void Should_Allow_Only_These_Changes(AppointmentStatus from, string allowed)
    {
        var actual = Enum.GetValues<AppointmentStatus>().Where(to => AppointmentManager.CanChange(from, to));

        string.Join(",", actual).ShouldBe(allowed);
    }
}
