using Abp.Authorization;
using Abp.Authorization.Users;
using Abp.Domain.Uow;
using Castle.MicroKernel.Registration;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Data;
using Nabda.Doctors;
using Shouldly;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Doctors;

public class DoctorAccess_Tests : NabdaTestBase
{
    private const string Branches = PermissionNames.Clinic_Branches;
    private const string Schedule = PermissionNames.Clinic_Schedule;
    private const string Settings = PermissionNames.Clinic_Settings;
    private const string View = PermissionNames.Clinic_Appointments_View;
    private const string Create = PermissionNames.Clinic_Appointments_Create;

    private readonly FakeDoctor _doctor = new();

    public DoctorAccess_Tests()
    {
        LocalIocManager.IocContainer.Register(Component.For<ICurrentDoctor>().Instance(_doctor).IsDefault());
    }

    [Theory]
    [InlineData(Branches)]
    [InlineData(PermissionNames.Clinic_Services)]
    [InlineData(Schedule)]
    [InlineData(Branches, View)] // Reading
    [InlineData(Schedule, Create)] // The availability preview
    public async Task Applicant_Should_Set_Up_Their_Own_Clinic(params string[] permissions)
    {
        var (userId, doctorId) = AddDoctor(UserType.Applicant, null);
        ActAsApplicant(userId, doctorId);

        (await CheckAsync(permissions)).ShouldBe(doctorId);
    }

    [Theory]
    [InlineData(Settings)]
    [InlineData(Create)] // Staff booking and walk-ins
    [InlineData(View)]
    public async Task Applicant_Should_Be_Refused_What_Is_For_Clinics(string permission)
    {
        var (userId, doctorId) = AddDoctor(UserType.Applicant, null);
        ActAsApplicant(userId, doctorId);

        await ShouldBeRefusedAsync(permission);
    }

    [Fact]
    public async Task Applicant_Without_Their_Own_Unpaid_Doctor_Should_Be_Refused()
    {
        var (userId, doctorId) = AddDoctor(UserType.Applicant, null);
        var (_, otherDoctorId) = AddDoctor(UserType.Applicant, null);
        var (paidUserId, paidDoctorId) = AddDoctor(UserType.Applicant, 1);

        ActAsApplicant(userId, null);
        await ShouldBeRefusedAsync(Branches);
        ActAsApplicant(userId, otherDoctorId);
        await ShouldBeRefusedAsync(Branches);
        ActAsApplicant(paidUserId, paidDoctorId); // Signed in before paying
        await ShouldBeRefusedAsync(Branches);
    }

    [Theory]
    [InlineData(UserType.Patient)]
    [InlineData(UserType.PlatformStaff)]
    [InlineData(UserType.Doctor)]
    public async Task Other_Users_Without_A_Clinic_Should_Be_Refused(UserType userType)
    {
        var (userId, doctorId) = AddDoctor(userType, null);
        ActAsApplicant(userId, doctorId);

        await ShouldBeRefusedAsync(Branches);
    }

    [Fact]
    public async Task Platform_Admin_And_Anonymous_Should_Be_Refused()
    {
        var (_, doctorId) = AddDoctor(UserType.Applicant, null);
        LoginAsHostAdmin();
        _doctor.DoctorId = doctorId;
        await ShouldBeRefusedAsync(Branches);

        AbpSession.UserId = null;
        await ShouldBeRefusedAsync(Branches);
        AbpSession.TenantId = 1; // A header of an anonymous request
        await ShouldBeRefusedAsync(Branches);
    }

    [Fact]
    public async Task Clinic_User_With_The_Permission_Should_Work_On_The_Clinic_Doctor()
    {
        var (_, doctorId) = AddDoctor(UserType.Doctor, 1);
        _doctor.DoctorId = doctorId + 100; // Ignored in a clinic

        (await CheckAsync(Branches)).ShouldBe(doctorId);
        (await CheckAsync(Settings)).ShouldBe(doctorId);
    }

    [Fact]
    public async Task Clinic_User_Should_Need_One_Of_The_Permissions()
    {
        var (_, doctorId) = AddDoctor(UserType.Doctor, 1);
        var receptionist = AddUser(UserType.Receptionist, 1);
        UsingDbContext(1, context => context.UserPermissions.Add(
            new UserPermissionSetting { TenantId = 1, UserId = receptionist, Name = View, IsGranted = true }));
        AbpSession.UserId = receptionist;

        await ShouldBeRefusedAsync(Branches);
        (await CheckAsync(Branches, View)).ShouldBe(doctorId);
    }

    private async Task<int> CheckAsync(params string[] permissions)
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        var doctorId = await Resolve<DoctorAccess>().CheckAsync(permissions);
        await unitOfWork.CompleteAsync();

        return doctorId;
    }

    private Task ShouldBeRefusedAsync(params string[] permissions)
    {
        return Should.ThrowAsync<AbpAuthorizationException>(() => CheckAsync(permissions));
    }

    private void ActAsApplicant(long userId, int? doctorId)
    {
        AbpSession.TenantId = null;
        AbpSession.UserId = userId;
        _doctor.DoctorId = doctorId;
    }

    private (long UserId, int DoctorId) AddDoctor(UserType userType, int? tenantId)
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

    private long AddUser(UserType userType, int? tenantId)
    {
        var name = "u" + UsingDbContext(null, context => context.Users.Count() + 1) + userType + tenantId;
        var user = new User
        {
            TenantId = tenantId, UserType = userType, UserName = name, Name = name, Surname = name,
            EmailAddress = name + "@example.com", Password = "x", IsActive = true
        };
        user.SetNormalizedNames();
        UsingDbContext(tenantId, context => context.Users.Add(user));

        return user.Id;
    }

    private class FakeDoctor : ICurrentDoctor
    {
        public int? DoctorId { get; set; }
    }
}
