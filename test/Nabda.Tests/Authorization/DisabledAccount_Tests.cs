using Abp;
using Abp.Authorization;
using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Events.Bus.Entities;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization;
using Nabda.Authorization.Users;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Authorization;

public class DisabledAccount_Tests : NabdaTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_Permission_Check_Should_Refuse_A_Disabled_Or_Deleted_Account(bool host)
    {
        if (host)
        {
            LoginAsHostAdmin();
        }

        var permission = host ? PermissionNames.Platform_Geography : PermissionNames.Clinic_Branches;
        var userId = AbpSession.UserId.Value;

        await ShouldBeGrantedAsync(permission, userId, true);
        await ChangeAsync(userId, user => user.IsActive = false);
        await ShouldBeGrantedAsync(permission, userId, false);
        await ChangeAsync(userId, user => user.IsActive = true);
        await ShouldBeGrantedAsync(permission, userId, true);
        await ChangeAsync(userId, null);
        await ShouldBeGrantedAsync(permission, userId, false);
    }

    [Fact]
    public async Task The_Account_Should_Not_Be_Read_On_Every_Check()
    {
        var checker = Resolve<IPermissionChecker>();
        (await checker.IsGrantedAsync(PermissionNames.Clinic_Branches)).ShouldBeTrue();

        // A change that raises no event, as one saved by another server
        var userId = AbpSession.UserId;
        UsingDbContext(context =>
        {
            context.EntityChangeEventHelper = NullEntityChangeEventHelper.Instance;
            context.Users.IgnoreQueryFilters().Single(u => u.Id == userId).IsActive = false;
        });

        (await checker.IsGrantedAsync(PermissionNames.Clinic_Branches)).ShouldBeTrue();
    }

    private async Task ShouldBeGrantedAsync(string permission, long userId, bool expected)
    {
        var checker = Resolve<IPermissionChecker>();
        var user = new UserIdentifier(AbpSession.TenantId, userId);

        (await checker.IsGrantedAsync(permission)).ShouldBe(expected);
        checker.IsGranted(permission).ShouldBe(expected);
        (await checker.IsGrantedAsync(user, permission)).ShouldBe(expected);
        checker.IsGranted(user, permission).ShouldBe(expected);

        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        var userManager = Resolve<UserManager>();
        // ABP cannot look for the permissions of a deleted user, but the answer comes first
        (await userManager.IsGrantedAsync(userId, permission)).ShouldBe(expected);
        userManager.IsGranted(userId, permission).ShouldBe(expected);
        await unitOfWork.CompleteAsync();
    }

    /// <summary>Changes the user, or deletes them.</summary>
    private async Task ChangeAsync(long userId, Action<User> change)
    {
        using var unitOfWork = Resolve<IUnitOfWorkManager>().Begin();
        var users = Resolve<IRepository<User, long>>();
        var user = await users.GetAsync(userId);
        if (change == null)
        {
            await users.DeleteAsync(user);
        }
        else
        {
            change(user);
        }

        await unitOfWork.CompleteAsync();
    }
}
