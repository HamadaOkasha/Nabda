using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.MultiTenancy;
using Abp.UI;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Doctors;
using Nabda.Features;
using Nabda.Staff;
using Nabda.Staff.Dto;
using Nabda.Tests.Branches;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Staff;

public class StaffAppService_Tests : ClinicSetupTestBase
{
    private const string Phone = "01012345678";
    private const string Password = "Reception-2026!";

    private readonly int _tenantId;
    private readonly long _doctorUserId;
    private readonly int _doctorId;

    public StaffAppService_Tests()
    {
        _tenantId = AbpSession.TenantId.Value;
        (_doctorUserId, _doctorId) = AddDoctor(UserType.Doctor, _tenantId);
        UsingDbContext(_tenantId, context => context.UserPermissions.Add(new Abp.Authorization.Users.UserPermissionSetting
        {
            TenantId = _tenantId, UserId = _doctorUserId, Name = PermissionNames.Clinic_Staff, IsGranted = true
        }));
        ActAs(_doctorUserId, _tenantId, _doctorId);
    }

    private IStaffAppService Service => Resolve<IStaffAppService>();

    [Fact]
    public async Task A_Receptionist_Should_Have_Exactly_What_The_Doctor_Gives()
    {
        var staff = await CreateAsync(permissions: PermissionNames.Clinic_Appointments_View);

        staff.PhoneNumber.ShouldBe("+2" + Phone);
        staff.Permissions.ShouldBe(new[] { PermissionNames.Clinic_Appointments_View });
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Appointments_View)).ShouldBeTrue();
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Queue)).ShouldBeFalse();
        foreach (var permission in new[] { PermissionNames.Clinic_Staff, PermissionNames.Clinic_Branches, PermissionNames.Clinic_Settings })
        {
            (await IsGrantedAsync(staff.Id, permission)).ShouldBeFalse();
        }

        // Taken away and given
        await Service.UpdateAsync(new UpdateStaffInput
        {
            Id = staff.Id, Name = " سارة ", Permissions = new List<string> { PermissionNames.Clinic_Queue }
        });
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Appointments_View)).ShouldBeFalse();
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Queue)).ShouldBeTrue();
        var list = await Service.GetAllAsync();
        list.Items.Single().Name.ShouldBe("سارة");
        list.Items.Single().Permissions.ShouldBe(new[] { PermissionNames.Clinic_Queue });
        list.GrantablePermissions.ShouldNotContain(PermissionNames.Clinic_Staff);
    }

    [Fact]
    public async Task Permissions_Of_The_Doctor_Should_Not_Be_Given()
    {
        foreach (var permission in new[] { PermissionNames.Clinic_Staff, PermissionNames.Clinic_Payments_Refund, PermissionNames.Platform_Payments, "x" })
        {
            await ShouldBeRefusedAsync(() => CreateAsync(permissions: permission));
        }
    }

    [Fact]
    public async Task The_Limit_Of_The_Plan_Should_Count_Active_Receptionists()
    {
        await UsingDbContextAsync(async context =>
        {
            context.TenantFeatureSettings.Add(new TenantFeatureSetting(_tenantId, NabdaFeatures.MaxReceptionists, "1"));
            await context.SaveChangesAsync();
        });
        var first = await CreateAsync();

        await ShouldBeRefusedAsync(() => CreateAsync("01112345678"));

        await Service.DeactivateAsync(new EntityDto<long>(first.Id));
        await CreateAsync("01112345678");
        await ShouldBeRefusedAsync(() => Service.ActivateAsync(new EntityDto<long>(first.Id)));
        (await Service.GetAllAsync()).MaxActive.ShouldBe(1);
    }

    [Fact]
    public async Task One_Phone_Should_Be_Used_Once_In_A_Clinic()
    {
        var staff = await CreateAsync();

        await ShouldBeRefusedAsync(() => CreateAsync("+20 101 234 5678"));
        await ShouldBeRefusedAsync(() => CreateAsync("123"));

        // A receptionist who left can come back
        await Service.DeleteAsync(new EntityDto<long>(staff.Id));
        await CreateAsync();
    }

    [Fact]
    public async Task A_Disabled_Receptionist_Should_Be_Refused_At_Once()
    {
        var staff = await CreateAsync(permissions: PermissionNames.Clinic_Queue);
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Queue)).ShouldBeTrue();

        await Service.DeactivateAsync(new EntityDto<long>(staff.Id));
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Queue)).ShouldBeFalse();

        await Service.ActivateAsync(new EntityDto<long>(staff.Id));
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Queue)).ShouldBeTrue();
    }

    [Fact]
    public async Task Permissions_Of_A_Disabled_Receptionist_Should_Be_Kept_And_Changed()
    {
        var staff = await CreateAsync(permissions: new[] { PermissionNames.Clinic_Queue, PermissionNames.Clinic_Patients_View });
        await Service.DeactivateAsync(new EntityDto<long>(staff.Id));

        var listed = (await Service.GetAllAsync()).Items.Single();
        listed.IsActive.ShouldBeFalse();
        listed.Permissions.ShouldBe(new[] { PermissionNames.Clinic_Patients_View, PermissionNames.Clinic_Queue });

        await Service.UpdateAsync(new UpdateStaffInput
        {
            Id = staff.Id, Name = "Sara", Permissions = new List<string> { PermissionNames.Clinic_Queue }
        });
        await Service.ActivateAsync(new EntityDto<long>(staff.Id));
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Queue)).ShouldBeTrue();
        (await IsGrantedAsync(staff.Id, PermissionNames.Clinic_Patients_View)).ShouldBeFalse();
    }

    [Fact]
    public async Task The_Doctor_Should_End_A_Lockout()
    {
        var staff = await CreateAsync();
        LockOut(staff.Id);
        (await Service.GetAllAsync()).Items.Single().IsLocked.ShouldBeTrue();

        await Service.UnlockAsync(new EntityDto<long>(staff.Id));

        (await Service.GetAllAsync()).Items.Single().IsLocked.ShouldBeFalse();
    }

    [Fact]
    public async Task A_New_Password_Should_End_The_Lockout()
    {
        var staff = await CreateAsync();
        LockOut(staff.Id);
        (await Service.GetAllAsync()).Items.Single().IsLocked.ShouldBeTrue();

        await Service.SetPasswordAsync(new SetStaffPasswordInput { Id = staff.Id, NewPassword = "Another-2026!" });

        (await Service.GetAllAsync()).Items.Single().IsLocked.ShouldBeFalse();
        await Should.ThrowAsync<UserFriendlyException>(
            () => Service.SetPasswordAsync(new SetStaffPasswordInput { Id = staff.Id, NewPassword = "x" }));
    }

    [Fact]
    public async Task Only_Receptionists_Of_The_Clinic_Should_Be_Reached()
    {
        // Another clinic: the filter hides it, and the doctor's own account is not staff either
        var other = UsingDbContext(null, context =>
        {
            var tenant = new Nabda.MultiTenancy.Tenant("other", "other");
            context.Tenants.Add(tenant);
            context.SaveChanges();
            return tenant.Id;
        });
        var foreign = AddUser(UserType.Receptionist, other);

        foreach (var id in new[] { foreign, _doctorUserId })
        {
            await Should.ThrowAsync<EntityNotFoundException>(() => Service.DeactivateAsync(new EntityDto<long>(id)));
            await Should.ThrowAsync<EntityNotFoundException>(() => Service.SetPasswordAsync(
                new SetStaffPasswordInput { Id = id, NewPassword = Password }));
        }

        (await Service.GetAllAsync()).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Receptionists_And_Suspended_Clinics_Should_Not_Manage_Staff()
    {
        var staff = await CreateAsync(permissions: StaffPermissions.Grantable.ToArray());

        ActAs(staff.Id, _tenantId, null);
        await Should.ThrowAsync<AbpAuthorizationException>(() => Service.GetAllAsync());
        await Should.ThrowAsync<AbpAuthorizationException>(() => CreateAsync("01112345678"));

        ActAs(_doctorUserId, _tenantId, _doctorId);
        SetAccountStatus(_doctorId, AccountStatus.Suspended);
        await Should.ThrowAsync<AbpAuthorizationException>(() => CreateAsync("01112345678"));
        (await Service.GetAllAsync()).Items.Count.ShouldBe(1);
    }

    private void LockOut(long userId)
    {
        UsingDbContext(_tenantId, context =>
        {
            var user = context.Users.Single(u => u.Id == userId);
            user.IsLockoutEnabled = true;
            user.LockoutEndDateUtc = DateTime.UtcNow.AddHours(1);
        });
    }

    private Task<StaffDto> CreateAsync(string phone = Phone, params string[] permissions)
    {
        return Service.CreateAsync(new CreateStaffInput
        {
            Name = "Sara", PhoneNumber = phone, Password = Password, Permissions = permissions.ToList()
        });
    }

    private async Task ShouldBeRefusedAsync(Func<Task> work)
    {
        await Should.ThrowAsync<UserFriendlyException>(work);
    }

    private Task<bool> IsGrantedAsync(long userId, string permission)
    {
        return Resolve<IPermissionChecker>().IsGrantedAsync(new Abp.UserIdentifier(_tenantId, userId), permission);
    }
}
