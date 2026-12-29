using Abp.Application.Services.Dto;
using Abp.Authorization.Users;
using Abp.Localization;
using Abp.UI;
using Castle.MicroKernel.Registration;
using Microsoft.Extensions.Configuration;
using Nabda.Authorization;
using Nabda.Files;
using Nabda.Notifications;
using NSubstitute;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Bookings.Dto;
using Nabda.Doctors;
using Nabda.Patients;
using Nabda.Data;
using Nabda.Payments;
using Nabda.Payments.Dto;
using Nabda.Queue;
using Nabda.Queue.Dto;
using Nabda.Tests.Branches;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Bookings;

/// <summary>A suspended clinic signs in and reads, and changes nothing.</summary>
public class SuspendedClinic_Tests : ClinicSetupTestBase
{
    private readonly int _doctorId;

    public SuspendedClinic_Tests()
    {
        var tenantId = AbpSession.TenantId.Value;
        (var userId, _doctorId) = AddDoctor(UserType.Doctor, tenantId);
        UsingDbContext(tenantId, context => context.UserPermissions.AddRange(new[]
        {
            PermissionNames.Clinic_Appointments_View, PermissionNames.Clinic_Appointments_Create,
            PermissionNames.Clinic_Appointments_Edit, PermissionNames.Clinic_Appointments_Confirm,
            PermissionNames.Clinic_Appointments_Cancel, PermissionNames.Clinic_Payments_View,
            PermissionNames.Clinic_Payments_Verify, PermissionNames.Clinic_Payments_Refund, PermissionNames.Clinic_Queue
        }.Select(p => new UserPermissionSetting { TenantId = tenantId, UserId = userId, Name = p, IsGranted = true })));
        ActAs(userId, tenantId, _doctorId);
        LocalIocManager.IocContainer.Register(Component.For<IFileStore>().Instance(Substitute.For<IFileStore>()).IsDefault());
        LocalIocManager.IocContainer.Register(Component.For<NotificationSettings>()
            .Instance(NotificationSettings.Read(new ConfigurationBuilder().Build(), true)));
        SetAccountStatus(_doctorId, AccountStatus.Suspended);
    }

    [Fact]
    public async Task Every_Change_Should_Be_Refused_With_The_Reason()
    {
        var id = new EntityDto<long>(1);
        var session = new QueueSessionInput { ScheduleSessionId = 1, Date = new DateOnly(2030, 1, 7) };
        var appointments = Resolve<IAppointmentAppService>();
        var payments = Resolve<IAppointmentPaymentAppService>();
        var queue = Resolve<IQueueAppService>();

        var changes = new Func<Task>[]
        {
            () => appointments.CreateAsync(new CreateAppointmentDto
            {
                Key = Guid.NewGuid(), BranchId = 1, ServiceId = 1, ScheduleSessionId = 1, SessionDate = new DateOnly(2030, 1, 7),
                FullName = "Mona", PhoneNumber = "01012345678", ConsentVersion = ConsentText.CurrentVersion, Language = "ar"
            }),
            () => appointments.ConfirmAsync(id),
            () => appointments.CancelAsync(new CancelAppointmentDto { Id = 1, Reason = "Test" }),
            () => appointments.RescheduleAsync(new RescheduleAppointmentDto
            {
                Id = 1, Key = Guid.NewGuid(), BranchId = 1, ScheduleSessionId = 1, SessionDate = new DateOnly(2030, 1, 7)
            }),
            () => appointments.SetContactedAsync(new SetContactedDto { Id = 1, IsContacted = true }),
            () => payments.AcceptAsync(new AcceptPaymentDto { Id = 1, Amount = 1, ReferenceNumber = "1" }),
            () => payments.RejectAsync(new RejectPaymentDto { Id = 1, Reason = "Test" }),
            () => payments.RecordAsync(new RecordPaymentDto { Key = Guid.NewGuid(), AppointmentId = 1, Amount = 1, Method = ClinicPaymentMethod.Cash }),
            () => payments.RefundAsync(new RefundPaymentDto { Key = Guid.NewGuid(), Id = 1, Amount = 1, Method = ClinicPaymentMethod.Cash, Reason = "Test" }),
            () => payments.AddChargeAsync(new AddChargeDto { Key = Guid.NewGuid(), AppointmentId = 1, Description = "Test", Amount = 1 }),
            () => payments.VoidChargeAsync(new VoidChargeDto { Id = 1, Reason = "Test" }),
            () => queue.CheckInAsync(id),
            () => queue.CallNextAsync(session),
            () => queue.StartAsync(id),
            () => queue.FinishAsync(id),
            () => queue.SkipAsync(id),
            () => queue.LeaveAsync(id),
            () => queue.ReturnToWaitingAsync(id),
            () => queue.MarkUrgentAsync(new MarkUrgentDto { Id = 1, Reason = "Test" }),
            () => queue.UnmarkUrgentAsync(id),
            () => queue.CloseSessionAsync(session)
        };

        foreach (var change in changes)
        {
            (await Should.ThrowAsync<UserFriendlyException>(change)).Message.ShouldBe(L("ClinicSuspended"));
        }

        await appointments.GetAllAsync(new GetAppointmentsDto { From = new DateOnly(2030, 1, 7), To = new DateOnly(2030, 1, 8) });
        await payments.GetAllAsync(new GetPaymentsDto());
        await queue.GetAsync(new GetDailyQueueDto());
    }

    private string L(string name)
    {
        return Resolve<ILocalizationManager>().GetString(NabdaConsts.LocalizationSourceName, name);
    }
}
