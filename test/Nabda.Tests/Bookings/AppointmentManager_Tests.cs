using Abp.Domain.Uow;
using Abp.UI;
using Nabda.Bookings;
using Shouldly;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Bookings;

public class AppointmentManager_Tests : NabdaTestBase
{
    [Fact]
    public async Task Should_Refuse_A_Change_That_Is_Not_Allowed()
    {
        var manager = Resolve<AppointmentManager>();
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();

        var cancelled = new Appointment { Status = AppointmentStatus.CancelledByPatient };
        await Should.ThrowAsync<UserFriendlyException>(
            () => manager.ChangeStatusAsync(cancelled, AppointmentStatus.Confirmed, AppointmentActor.Staff));
        cancelled.Status.ShouldBe(AppointmentStatus.CancelledByPatient);
    }
}
