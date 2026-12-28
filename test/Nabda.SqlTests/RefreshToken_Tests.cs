using Abp.Configuration;
using Abp.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Configuration;
using Nabda.EntityFrameworkCore;
using Nabda.Locking;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class RefreshToken_Tests : LoginSqlTestBase
{
    private static readonly TimeSpan AfterRetryWindow = RefreshTokenManager.RetryWindow + TimeSpan.FromSeconds(1);

    private readonly RefreshTokenManager _manager;

    public RefreshToken_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        _manager = Resolve<RefreshTokenManager>();
    }

    [Fact]
    public async Task Rotation_Should_Replace_The_Token_Within_The_Same_Family()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);

        var result = await RotateAsync(first.Token);

        result.Status.ShouldBe(RefreshStatus.Success);
        result.Token.Token.ShouldNotBe(first.Token);
        result.Token.UserId.ShouldBe(user.Id);
        result.Token.TenantId.ShouldBe(user.TenantId);

        var rows = await TokensOfAsync(user);
        rows.Count.ShouldBe(2);
        rows[1].FamilyId.ShouldBe(rows[0].FamilyId);
        rows[1].FamilyExpiresAt.ShouldBe(rows[0].FamilyExpiresAt);
        rows[1].RevokedAt.ShouldBeNull();
        rows[0].RevokeReason.ShouldBe(RefreshTokenRevokeReason.Rotated);
        rows[0].ReplacedById.ShouldBe(rows[1].Id);
    }

    [Fact]
    public async Task Should_Store_Only_Hashes()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);
        var second = (await RotateAsync(first.Token)).Token;

        var rows = await TokensOfAsync(user);

        var stored = JsonSerializer.Serialize(rows);
        stored.ShouldNotContain(first.Token, Case.Insensitive);
        stored.ShouldNotContain(second.Token, Case.Insensitive);
        stored.ShouldNotContain(user.SecurityStamp, Case.Insensitive);
        rows.Select(r => r.TokenHash).ShouldBe(new[] { SecretToken.Hash(first.Token), SecretToken.Hash(second.Token) });
        Convert.FromHexString(first.Token).Length.ShouldBe(32);
    }

    [Fact]
    public async Task Used_Token_Within_The_Window_Should_Get_Another_Token()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);
        var second = (await RotateAsync(first.Token)).Token;

        Time.Offset = RefreshTokenManager.RetryWindow - TimeSpan.FromSeconds(2);
        var repeated = await RotateAsync(first.Token);

        repeated.Status.ShouldBe(RefreshStatus.Success);
        repeated.Token.Token.ShouldNotBe(second.Token);
        (await TokensOfAsync(user)).Count.ShouldBe(3);
        (await RotateAsync(second.Token)).Status.ShouldBe(RefreshStatus.Success);
        (await RotateAsync(repeated.Token.Token)).Status.ShouldBe(RefreshStatus.Success);

        // The repeated request did not make the window longer
        Time.Offset = AfterRetryWindow;
        (await RotateAsync(first.Token)).Status.ShouldBe(RefreshStatus.Invalid);
        (await TokensOfAsync(user)).ShouldAllBe(t => t.RevokedAt != null);
    }

    [Fact]
    public async Task Used_Token_Should_Not_Bring_Back_A_Session_That_Was_Ended()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);
        var second = (await RotateAsync(first.Token)).Token;

        await InUnitOfWorkAsync(() => _manager.RevokeFamilyAsync(second.Token, LoginClient.Portal));

        (await RotateAsync(first.Token)).Status.ShouldBe(RefreshStatus.Invalid);
        (await TokensOfAsync(user)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Reuse_After_The_Window_Should_Revoke_The_Family()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);
        var otherSession = await IssueAsync(user);
        var second = (await RotateAsync(first.Token)).Token;

        Time.Offset = AfterRetryWindow;
        (await RotateAsync(first.Token)).Status.ShouldBe(RefreshStatus.Invalid);

        // Read in a new transaction: the revocation is committed.
        var latest = (await TokensOfAsync(user)).Single(t => t.TokenHash == SecretToken.Hash(second.Token));
        latest.RevokeReason.ShouldBe(RefreshTokenRevokeReason.Reuse);
        (await RotateAsync(second.Token)).Status.ShouldBe(RefreshStatus.Invalid);
        (await RotateAsync(otherSession.Token)).Status.ShouldBe(RefreshStatus.Success);
    }

    [Fact]
    public async Task Parallel_Refreshes_Should_Each_Get_A_Token()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);
        var familyId = (await TokensOfAsync(user)).Single().FamilyId;
        var refreshes = new List<Task<RefreshResult>>();

        // Hold the lock of the family until both requests are waiting for it.
        await InUnitOfWorkAsync(async () =>
        {
            await Resolve<IAppLock>().AcquireAsync("RefreshTokenFamily:" + familyId.ToString("N"));

            refreshes.Add(StartOutside(() => RotateAsync(first.Token)));
            refreshes.Add(StartOutside(() => RotateAsync(first.Token)));

            await WaitForLockWaitersAsync(2);
        });

        var results = await Task.WhenAll(refreshes).WaitAsync(Deadline);

        results.ShouldAllBe(r => r.Status == RefreshStatus.Success);
        results[0].Token.Token.ShouldNotBe(results[1].Token.Token);
        var rows = await TokensOfAsync(user);
        rows.Count.ShouldBe(3);
        rows.Count(r => r.RevokedAt == null).ShouldBe(2);
    }

    [Fact]
    public async Task Revoking_During_A_Refresh_Should_Also_Revoke_The_New_Token()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);
        Task revocation = null;

        await InUnitOfWorkAsync(async () =>
        {
            (await _manager.RotateAsync(first.Token, LoginClient.Portal)).Status.ShouldBe(RefreshStatus.Success);

            // Not committed yet, so the revocation cannot see the new token until it gets the lock.
            revocation = StartOutside(async () =>
            {
                await InUnitOfWorkAsync(() => _manager.RevokeAllForUserAsync(user.Id, RefreshTokenRevokeReason.PasswordChanged));
                return true;
            });

            await WaitForLockWaitersAsync(1);
        });

        await revocation.WaitAsync(Deadline);

        var rows = await TokensOfAsync(user);
        rows.Count.ShouldBe(2);
        rows.ShouldAllBe(r => r.RevokedAt != null);
        rows[1].RevokeReason.ShouldBe(RefreshTokenRevokeReason.PasswordChanged);
    }

    [Theory]
    [InlineData("stamp", RefreshTokenRevokeReason.SecurityStampChanged)]
    [InlineData("user", RefreshTokenRevokeReason.UserInactive)]
    [InlineData("tenant", RefreshTokenRevokeReason.TenantInactive)]
    public async Task Refresh_Should_Stop_When_The_Account_Changed(string change, RefreshTokenRevokeReason reason)
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);

        switch (change)
        {
            case "stamp":
                await ChangeUserAsync(user, u => u.SecurityStamp = Guid.NewGuid().ToString());
                break;
            case "user":
                await ChangeUserAsync(user, u => u.IsActive = false);
                break;
            default:
                await DeactivateTenantAsync(user.TenantId.Value);
                break;
        }

        (await RotateAsync(first.Token)).Status.ShouldBe(RefreshStatus.Invalid);

        var row = (await TokensOfAsync(user)).Single();
        row.RevokeReason.ShouldBe(reason);
    }

    [Fact]
    public async Task Platform_User_Should_Refresh()
    {
        var user = await CreateUserAsync(null);
        var first = await IssueAsync(user);

        (await RotateAsync(first.Token)).Status.ShouldBe(RefreshStatus.Success);
    }

    [Fact]
    public async Task Token_Should_Only_Work_For_Its_Own_Client()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var first = await IssueAsync(user);

        (await RotateAsync(first.Token, LoginClient.Patient)).Status.ShouldBe(RefreshStatus.Invalid);
        (await RotateAsync("unknown")).Status.ShouldBe(RefreshStatus.Invalid);
        (await RotateAsync(first.Token)).Status.ShouldBe(RefreshStatus.Success);
    }

    [Fact]
    public async Task Logout_And_Revoking_A_Clinic_Should_End_Only_Those_Sessions()
    {
        var doctor = await CreateUserAsync(await CreateTenantAsync());
        var otherClinic = await CreateUserAsync(await CreateTenantAsync());
        var loggedOut = await IssueAsync(doctor);
        var sameUser = await IssueAsync(doctor);
        var other = await IssueAsync(otherClinic);

        await InUnitOfWorkAsync(() => _manager.RevokeFamilyAsync(loggedOut.Token, LoginClient.Portal));

        (await RotateAsync(loggedOut.Token)).Status.ShouldBe(RefreshStatus.Invalid);
        var kept = (await RotateAsync(sameUser.Token)).Token;

        await InUnitOfWorkAsync(
            () => _manager.RevokeAllForTenantAsync(doctor.TenantId.Value, RefreshTokenRevokeReason.TenantInactive));

        (await RotateAsync(kept.Token)).Status.ShouldBe(RefreshStatus.Invalid);
        (await RotateAsync(other.Token)).Status.ShouldBe(RefreshStatus.Success);
    }

    [Theory]
    [InlineData(LoginClient.Portal, false, 12, 12)]
    [InlineData(LoginClient.Portal, true, 7 * 24, 30 * 24)]
    [InlineData(LoginClient.Patient, false, 30 * 24, 90 * 24)]
    public async Task Session_Should_End_After_The_Idle_Time_And_At_Its_Fixed_End(
        LoginClient client, bool rememberMe, int idleHours, int maximumHours)
    {
        var idle = TimeSpan.FromHours(idleHours);
        var margin = TimeSpan.FromMinutes(1);
        var user = await CreateUserAsync(await CreateTenantAsync());
        var unused = await IssueAsync(user, client, rememberMe);
        var used = await IssueAsync(user, client, rememberMe);

        (unused.ExpiresAt - Time.Now.ToUniversalTime()).ShouldBeInRange(idle - margin, idle);

        // Use one session shortly before each idle limit until its fixed end is reached.
        var end = TimeSpan.FromHours(maximumHours);
        for (var elapsed = idle - margin; elapsed < end; elapsed += idle - margin)
        {
            Time.Offset = elapsed;
            var result = await RotateAsync(used.Token, client);
            result.Status.ShouldBe(RefreshStatus.Success);
            used = result.Token;
        }

        var familyEnds = (await TokensOfAsync(user)).Select(t => t.FamilyExpiresAt).Distinct().ToList();
        familyEnds.Count.ShouldBe(2);
        used.ExpiresAt.ShouldBe(familyEnds.Max());

        Time.Offset = end + margin;
        (await RotateAsync(used.Token, client)).Status.ShouldBe(RefreshStatus.Invalid);

        Time.Offset = idle + margin;
        (await RotateAsync(unused.Token, client)).Status.ShouldBe(RefreshStatus.Invalid);
    }

    [Fact]
    public async Task Host_Setting_Should_Change_The_Lifetime()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        await SetSessionHoursAsync("1");

        try
        {
            var token = await IssueAsync(user);

            (token.ExpiresAt - Time.Now.ToUniversalTime()).ShouldBeLessThanOrEqualTo(TimeSpan.FromHours(1));
        }
        finally
        {
            await SetSessionHoursAsync("12");
        }
    }

    private Task SetSessionHoursAsync(string hours)
    {
        return InUnitOfWorkAsync(() => Resolve<ISettingManager>()
            .ChangeSettingForApplicationAsync(AppSettingNames.PortalSessionHours, hours));
    }

    private Task<IssuedRefreshToken> IssueAsync(
        User user, LoginClient client = LoginClient.Portal, bool rememberMe = false)
    {
        return InUnitOfWorkAsync(() => _manager.IssueAsync(user, client, rememberMe, "test device"));
    }

    private Task<RefreshResult> RotateAsync(string token, LoginClient client = LoginClient.Portal)
    {
        return InUnitOfWorkAsync(() => _manager.RotateAsync(token, client));
    }

    private Task<List<RefreshToken>> TokensOfAsync(User user)
    {
        return ReadAllAsync<RefreshToken>(q => q.Where(t => t.UserId == user.Id).OrderBy(t => t.Id));
    }

    private Task WaitForLockWaitersAsync(int count)
    {
        var dbContextProvider = Resolve<IDbContextProvider<NabdaDbContext>>();

        return Task.Run(async () =>
        {
            using var unitOfWork = Resolve<Abp.Domain.Uow.IUnitOfWorkManager>()
                .Begin(System.Transactions.TransactionScopeOption.RequiresNew);

            while (await SqlAppLock.CountWaitingAsync(dbContextProvider) < count)
            {
                await Task.Delay(20);
            }

            await unitOfWork.CompleteAsync();
        }).WaitAsync(Deadline);
    }

    /// <summary>Starts work that does not join the unit of work of the caller.</summary>
    private static Task<T> StartOutside<T>(Func<Task<T>> work)
    {
        using (System.Threading.ExecutionContext.SuppressFlow())
        {
            return Task.Run(work);
        }
    }
}
