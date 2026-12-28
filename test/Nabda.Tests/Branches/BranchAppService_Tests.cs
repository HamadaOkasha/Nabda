using Abp.Application.Editions;
using Abp.Application.Features;
using Abp.Application.Services.Dto;
using Abp.Authorization;
using Abp.Domain.Entities;
using Abp.Domain.Uow;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Nabda.Branches;
using Nabda.Branches.Dto;
using Nabda.Doctors;
using Nabda.Dto;
using Nabda.Features;
using Nabda.Geography;
using Nabda.Locking;
using Castle.MicroKernel.Registration;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Branches;

public class BranchAppService_Tests : ClinicSetupTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Doctor_Should_Manage_Their_Branches(bool paid)
    {
        var doctorId = ActAsOwner(paid);

        var branch = await CreateAsync(" فرع قنا ", phone: "٠١٠١٢٣٤٥٦٧٨");
        branch.Name.ShouldBe("فرع قنا");
        branch.Phone.ShouldBe("+201012345678");
        branch.IsActive.ShouldBeTrue();
        branch.IsPublished.ShouldBeFalse();
        var row = await UsingDbContextAsync(context => Task.FromResult(context.Branches.Single(b => b.Id == branch.Id)));
        row.OwnerDoctorId.ShouldBe(doctorId);
        row.TenantId.ShouldBe(AbpSession.TenantId);

        var updated = await Service.UpdateAsync(new UpdateBranchDto
        {
            Id = branch.Id, Name = "Nag Hammadi", Address = "2 street", GeoUnitId = MarkazId(1),
            Latitude = 26.05m, Longitude = 32.24m, Phone = "096 533 1234"
        });
        updated.Phone.ShouldBe("+20965331234");
        updated.GeoUnitId.ShouldBe(MarkazId(1));

        await Service.PublishAsync(new EntityDto(branch.Id));
        (await HasPublishedBranchAsync(doctorId)).ShouldBeTrue();
        await Service.PauseAsync(new ConfirmChangeDto { Id = branch.Id });
        (await HasPublishedBranchAsync(doctorId)).ShouldBeFalse();
        await Service.ResumeAsync(new EntityDto(branch.Id));
        (await Service.GetAsync(new EntityDto(branch.Id))).IsPublished.ShouldBeTrue();
        (await Service.UnpublishAsync(new ConfirmChangeDto { Id = branch.Id })).Saved.ShouldBeTrue();
        (await HasPublishedBranchAsync(doctorId)).ShouldBeFalse();

        (await Service.PauseAsync(new ConfirmChangeDto { Id = branch.Id })).Saved.ShouldBeTrue();
        var paused = await Service.GetAsync(new EntityDto(branch.Id));
        paused.IsActive.ShouldBeFalse();
        paused.InactiveReason.ShouldBe(BranchInactiveReason.Doctor);
        await Service.ResumeAsync(new EntityDto(branch.Id));
        var resumed = await Service.GetAsync(new EntityDto(branch.Id));
        resumed.IsActive.ShouldBeTrue();
        resumed.InactiveReason.ShouldBeNull();

        await Service.DeleteAsync(new EntityDto(branch.Id));
        (await Service.GetAllAsync(new PagedRequestDto())).TotalCount.ShouldBe(0);
    }

    [Fact]
    public async Task A_Branch_Should_Be_In_An_Active_Area_Of_Markaz_Level_Or_Lower()
    {
        ActAsNewApplicant();
        var branch = await CreateAsync("b");
        var governorate = UsingDbContext(null, c => c.GeoUnits.First(u => u.Level == GeoLevel.Governorate).Id);

        await ShouldBeInvalidAsync(() => CreateAsync("b", geoUnitId: governorate));
        await ShouldBeInvalidAsync(() => CreateAsync("b", geoUnitId: 100000));

        var inactive = MarkazId(1);
        UsingDbContext(null, c => c.GeoUnits.Single(u => u.Id == inactive).IsActive = false);
        await ShouldBeInvalidAsync(() => CreateAsync("b", geoUnitId: inactive));
        await ShouldBeInvalidAsync(() => Service.UpdateAsync(Update(branch, inactive)));

        // Nor in an area under a deactivated one
        var parent = UsingDbContext(null, c => c.GeoUnits.Single(u => u.Id == branch.GeoUnitId).ParentId);
        var other = MarkazId(2);
        foreach (var ancestor in new[] { parent, UsingDbContext(null, c => c.GeoUnits.Single(u => u.Id == parent).ParentId) })
        {
            UsingDbContext(null, c => c.GeoUnits.Single(u => u.Id == ancestor).IsActive = false);
            await ShouldBeInvalidAsync(() => CreateAsync("b", geoUnitId: other));
            UsingDbContext(null, c => c.GeoUnits.Single(u => u.Id == ancestor).IsActive = true);
        }

        // A branch that is already there can still be edited
        UsingDbContext(null, c => c.GeoUnits.Single(u => u.Id == branch.GeoUnitId).IsActive = false);
        await Service.UpdateAsync(Update(branch, branch.GeoUnitId));
    }

    [Fact]
    public async Task Coordinates_And_Phone_Should_Be_Checked()
    {
        ActAsNewApplicant();

        (await CreateAsync("qalyubia", phone: "013 3221234")).Phone.ShouldBe("+20133221234");
        await ShouldBeInvalidAsync(() => CreateAsync("b", phone: "013322123"));
        await ShouldBeInvalidAsync(() => CreateAsync("b", phone: "12345"));
        await ShouldBeInvalidAsync(() => Service.CreateAsync(new CreateBranchDto
        {
            Name = "b", Address = "a", GeoUnitId = MarkazId(), Latitude = 26
        }));
    }

    [Fact]
    public async Task Before_Payment_The_Limit_Should_Be_That_Of_The_Highest_Plan()
    {
        var standard = UsingDbContext(null, c => c.Editions.Single().Id);
        UsingDbContext(null, c => c.EditionFeatureSettings.Add(
            new EditionFeatureSetting(standard, NabdaFeatures.MaxBranches, "1")));
        AddPlan(2);
        AddPlan(3);
        var deleted = AddPlan(10);
        UsingDbContext(null, c => c.Editions.Remove(c.Editions.Single(e => e.Id == deleted)));
        ActAsNewApplicant();

        var first = await CreateAsync("1");
        await CreateAsync("2");
        await CreateAsync("3");
        await ShouldBeInvalidAsync(() => CreateAsync("4"));

        // Only active branches count, and resuming one is limited too
        await Service.PauseAsync(new ConfirmChangeDto { Id = first.Id });
        await CreateAsync("4");
        await ShouldBeInvalidAsync(() => Service.ResumeAsync(new EntityDto(first.Id)));
    }

    [Fact]
    public async Task A_Plan_That_Says_Nothing_Should_Count_With_The_Default()
    {
        AddPlan(2); // Standard has no value of its own
        ActAsNewApplicant();

        for (var i = 0; i < 5; i++)
        {
            await CreateAsync("b" + i);
        }

        await ShouldBeInvalidAsync(() => CreateAsync("over"));
    }

    [Fact]
    public async Task A_Lock_That_Is_Not_Free_In_Time_Should_Ask_To_Try_Again()
    {
        ActAsNewApplicant();
        LocalIocManager.IocContainer.Register(
            Component.For<IAppLock>().ImplementedBy<BusyAppLock>().Named("busy").IsDefault());

        await ShouldBeInvalidAsync(() => CreateAsync("b"));
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        await Should.ThrowAsync<UserFriendlyException>(() => Resolve<GeoUnitManager>().LockForUseAsync(MarkazId()));
    }

    private class BusyAppLock : IAppLock
    {
        public Task AcquireAsync(string name, TimeSpan? timeout = null) => Task.FromException(new TimeoutException());

        public Task AcquireSharedAsync(string name, TimeSpan? timeout = null) => Task.FromException(new TimeoutException());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Disabled_User_Should_Lose_Access_At_Once(bool paid)
    {
        ActAsOwner(paid);
        var branch = await CreateAsync("b");
        var userId = AbpSession.UserId;
        UsingDbContext(c => c.Users.IgnoreQueryFilters().Single(u => u.Id == userId).IsActive = false);

        await RefusedAsync(() => Service.GetAsync(new EntityDto(branch.Id)));
        await RefusedAsync(() => Service.GetAllAsync(new PagedRequestDto()));
        await RefusedAsync(() => CreateAsync("c"));
    }

    [Fact]
    public async Task Without_A_Plan_The_Limit_Should_Be_Five_And_No_Doctor_Should_Have_More_Than_Twenty()
    {
        ActAsNewApplicant();

        var active = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            active.Add((await CreateAsync("b" + i)).Id);
        }

        await ShouldBeInvalidAsync(() => CreateAsync("over the active limit"));

        foreach (var id in active)
        {
            await Service.PauseAsync(new ConfirmChangeDto { Id = id });
        }

        for (var i = 5; i < 20; i++)
        {
            var branch = await CreateAsync("b" + i);
            await Service.PauseAsync(new ConfirmChangeDto { Id = branch.Id });
        }

        await ShouldBeInvalidAsync(() => CreateAsync("over the total limit"));
    }

    [Fact]
    public async Task After_Payment_The_Limit_Should_Be_That_Of_The_Clinic_Plan()
    {
        var plan = AddPlan(1);
        AddPlan(3);
        UsingDbContext(null, c => c.Tenants.Single(t => t.Id == 1).EditionId = plan);
        ActAsOwner(paid: true);

        await CreateAsync("1");
        await ShouldBeInvalidAsync(() => CreateAsync("2"));
    }

    [Fact]
    public async Task Coming_Appointments_Should_Be_Confirmed_Before_A_Branch_Is_Closed_And_Keep_It_From_Being_Deleted()
    {
        var doctorId = ActAsNewApplicant();
        var branch = await CreateAsync("b");
        await Service.PublishAsync(new EntityDto(branch.Id));
        Appointments.Rows.Add((branch.Id, 1, 7));
        Appointments.Rows.Add((branch.Id, 2, 8));

        foreach (var confirmed in new[] { 0, 1 })
        {
            var input = new ConfirmChangeDto { Id = branch.Id, ConfirmedAppointmentCount = confirmed };
            var paused = await Service.PauseAsync(input);
            var unpublished = await Service.UnpublishAsync(input);

            paused.Saved.ShouldBeFalse();
            unpublished.Saved.ShouldBeFalse();
            paused.AffectedAppointmentIds.ShouldBe(new long[] { 7, 8 });
        }

        var unchanged = await Service.GetAsync(new EntityDto(branch.Id));
        unchanged.IsActive.ShouldBeTrue();
        unchanged.IsPublished.ShouldBeTrue();
        await ShouldBeInvalidAsync(() => Service.DeleteAsync(new EntityDto(branch.Id)));

        var seen = new ConfirmChangeDto { Id = branch.Id, ConfirmedAppointmentCount = 2 };
        (await Service.PauseAsync(seen)).Saved.ShouldBeTrue();
        (await Service.UnpublishAsync(seen)).Saved.ShouldBeTrue();
        (await HasPublishedBranchAsync(doctorId)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_Doctors_Branch_Should_Not_Be_Found(bool paid)
    {
        ActAsNewApplicant();
        var theirs = await CreateAsync("theirs");
        ActAsOwner(paid);

        var id = new EntityDto(theirs.Id);
        var confirm = new ConfirmChangeDto { Id = theirs.Id };
        await NotFoundAsync(() => Service.GetAsync(id));
        await NotFoundAsync(() => Service.UpdateAsync(Update(theirs, theirs.GeoUnitId)));
        await NotFoundAsync(() => Service.PublishAsync(id));
        await NotFoundAsync(() => Service.UnpublishAsync(confirm));
        await NotFoundAsync(() => Service.PauseAsync(confirm));
        await NotFoundAsync(() => Service.ResumeAsync(id));
        await NotFoundAsync(() => Service.DeleteAsync(id));
        (await Service.GetAllAsync(new PagedRequestDto())).Items.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(UserType.Patient, null)]
    [InlineData(UserType.PlatformStaff, null)]
    [InlineData(UserType.Receptionist, 1)] // Without the permission
    public async Task Others_Should_Be_Refused(UserType userType, int? tenantId)
    {
        var (_, doctorId) = AddDoctor(UserType.Applicant, tenantId);
        ActAs(AddUser(userType, tenantId), tenantId, doctorId);

        var id = new EntityDto(1);
        var confirm = new ConfirmChangeDto { Id = 1 };
        await RefusedAsync(() => Service.GetAllAsync(new PagedRequestDto()));
        await RefusedAsync(() => Service.GetAsync(id));
        await RefusedAsync(() => CreateAsync("b"));
        await RefusedAsync(() => Service.UpdateAsync(new UpdateBranchDto { Id = 1, Name = "n", Address = "a" }));
        await RefusedAsync(() => Service.PublishAsync(id));
        await RefusedAsync(() => Service.UnpublishAsync(confirm));
        await RefusedAsync(() => Service.PauseAsync(confirm));
        await RefusedAsync(() => Service.ResumeAsync(id));
        await RefusedAsync(() => Service.DeleteAsync(id));
    }

    [Theory]
    [InlineData(PermissionNames.Clinic_Appointments_View)]
    [InlineData(PermissionNames.Clinic_Queue)]
    public async Task A_Receptionist_Should_Only_Read(string permission)
    {
        ActAsOwner(paid: true);
        var branch = await CreateAsync("b");
        AbpSession.UserId = AddUser(UserType.Receptionist, 1, permission);

        (await Service.GetAllAsync(new PagedRequestDto())).TotalCount.ShouldBe(1);
        (await Service.GetAsync(new EntityDto(branch.Id))).Name.ShouldBe("b");
        await RefusedAsync(() => Service.DeleteAsync(new EntityDto(branch.Id)));
    }

    [Theory]
    [InlineData(false, AccountStatus.Suspended)]
    [InlineData(false, AccountStatus.Disabled)]
    [InlineData(true, AccountStatus.Suspended)]
    [InlineData(true, AccountStatus.Disabled)]
    public async Task A_Doctor_Whose_Account_Is_Not_Active_Should_Only_Read(bool paid, AccountStatus status)
    {
        var doctorId = ActAsOwner(paid);
        var branch = await CreateAsync("b");
        SetAccountStatus(doctorId, status);

        (await Service.GetAsync(new EntityDto(branch.Id))).Name.ShouldBe("b");
        await RefusedAsync(() => CreateAsync("c"));
        await RefusedAsync(() => Service.PublishAsync(new EntityDto(branch.Id)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Rejected_Licence_Should_Not_Block_The_Setup(bool paid)
    {
        var doctorId = ActAsOwner(paid);
        UsingDbContext(null, c => c.Doctors.Single(d => d.Id == doctorId).VerificationStatus = VerificationStatus.Rejected);

        await CreateAsync("b");
    }

    private IBranchAppService Service => Resolve<IBranchAppService>();

    private int ActAsOwner(bool paid)
    {
        if (!paid)
        {
            return ActAsNewApplicant();
        }

        LoginAsDefaultTenantAdmin();
        return AddDoctor(UserType.Doctor, 1).DoctorId;
    }

    private Task<BranchDto> CreateAsync(string name, int? geoUnitId = null, string phone = null)
    {
        return Service.CreateAsync(new CreateBranchDto
        {
            Name = name, Address = "1 street", GeoUnitId = geoUnitId ?? MarkazId(), Phone = phone
        });
    }

    private static UpdateBranchDto Update(BranchDto branch, int geoUnitId)
    {
        return new UpdateBranchDto { Id = branch.Id, Name = "n", Address = "a", GeoUnitId = geoUnitId };
    }

    private async Task<bool> HasPublishedBranchAsync(int doctorId)
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        var result = await Resolve<Nabda.Doctors.IPublishedBranchCheck>().HasPublishedBranchAsync(doctorId);
        await unitOfWork.CompleteAsync();

        return result;
    }

    private int AddPlan(int maxBranches)
    {
        var edition = new Edition { Name = "p" + maxBranches, DisplayName = "p" };
        UsingDbContext(null, c => c.Editions.Add(edition));
        UsingDbContext(null, c => c.EditionFeatureSettings.Add(
            new EditionFeatureSetting(edition.Id, NabdaFeatures.MaxBranches, maxBranches.ToString())));

        return edition.Id;
    }

    private static Task ShouldBeInvalidAsync(System.Func<Task> action)
    {
        return Should.ThrowAsync<UserFriendlyException>(action);
    }

    private static Task NotFoundAsync(System.Func<Task> action)
    {
        return Should.ThrowAsync<EntityNotFoundException>(action);
    }

    private static Task RefusedAsync(System.Func<Task> action)
    {
        return Should.ThrowAsync<AbpAuthorizationException>(action);
    }
}
