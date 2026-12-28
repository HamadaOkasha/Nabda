using Abp.Authorization.Users;
using Castle.MicroKernel.Registration;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.Geography;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Tests.Branches;

/// <summary>Doctors before and after payment for the tests of the clinic setup.</summary>
public abstract class ClinicSetupTestBase : NabdaTestBase
{
    protected FakeDoctor CurrentDoctor { get; } = new();

    protected FakeAppointments Appointments { get; } = new();

    /// <param name="fakeAppointments">False to ask the appointments of the database.</param>
    protected ClinicSetupTestBase(bool fakeAppointments = true)
    {
        LocalIocManager.IocContainer.Register(
            Component.For<ICurrentDoctor>().Instance(CurrentDoctor).IsDefault());

        if (fakeAppointments)
        {
            LocalIocManager.IocContainer.Register(
                Component.For<IAffectedAppointments>().Instance(Appointments).IsDefault());
        }
    }

    protected int MarkazId(int skip = 0)
    {
        return UsingDbContext(null, context => context.GeoUnits.Where(u => u.Level == GeoLevel.Markaz)
            .OrderBy(u => u.Id).Skip(skip).First().Id);
    }

    /// <summary>Signs in as a new doctor who has not paid.</summary>
    protected int ActAsNewApplicant()
    {
        var (userId, doctorId) = AddDoctor(UserType.Applicant, null);
        ActAs(userId, null, doctorId);
        return doctorId;
    }

    protected void ActAs(long userId, int? tenantId, int? doctorId)
    {
        AbpSession.TenantId = tenantId;
        AbpSession.UserId = userId;
        CurrentDoctor.DoctorId = doctorId;
    }

    protected (long UserId, int DoctorId) AddDoctor(UserType userType, int? tenantId)
    {
        // A doctor's account moves to the clinic with the payment; until then it belongs to no tenant
        var userId = AddUser(userType, userType == UserType.Doctor ? tenantId : null);
        var doctor = new Doctor
        {
            UserId = userId, TenantId = tenantId, Slug = "d" + userId, FullName = "d", NormalizedName = "d", SpecialtyId = 1
        };
        UsingDbContext(null, context => context.Doctors.Add(doctor));

        return (userId, doctor.Id);
    }

    protected void SetAccountStatus(int doctorId, AccountStatus status)
    {
        UsingDbContext(null, context => context.Doctors.Single(d => d.Id == doctorId).AccountStatus = status);
    }

    protected long AddUser(UserType userType, int? tenantId, params string[] permissions)
    {
        var name = "u" + UsingDbContext(null, context => context.Users.Count() + 1) + userType + tenantId;
        var user = new User
        {
            TenantId = tenantId, UserType = userType, UserName = name, Name = name, Surname = name,
            EmailAddress = name + "@example.com", Password = "x", IsActive = true
        };
        user.SetNormalizedNames();
        UsingDbContext(tenantId, context => context.Users.Add(user));
        UsingDbContext(tenantId, context => context.UserPermissions.AddRange(permissions.Select(p =>
            new UserPermissionSetting { TenantId = tenantId, UserId = user.Id, Name = p, IsGranted = true })));

        return user.Id;
    }

    protected class FakeDoctor : ICurrentDoctor
    {
        public int? DoctorId { get; set; }
    }

    protected class FakeAppointments : IAffectedAppointments
    {
        public List<(int? BranchId, int? ServiceId, long Id)> Rows { get; } = new();

        public Task<IReadOnlyList<long>> GetFutureAsync(int? branchId, int? serviceId)
        {
            return Task.FromResult<IReadOnlyList<long>>(Rows
                .Where(r => (branchId == null || r.BranchId == branchId) && (serviceId == null || r.ServiceId == serviceId))
                .Select(r => r.Id).ToList());
        }

        public Task<IReadOnlyList<long>> GetFutureAsync(AppointmentScope scope)
        {
            return GetFutureAsync(scope.BranchId, scope.ServiceId);
        }

        public Task<bool> HasUnfinishedAsync(int scheduleSessionId)
        {
            return Task.FromResult(Rows.Count > 0);
        }

        public Task ForgetContactedAsync(IReadOnlyList<long> appointmentIds) => Task.CompletedTask;
    }
}
