using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Shouldly;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class LoginTicket_Tests : LoginSqlTestBase
{
    private readonly LoginTicketManager _manager;

    public LoginTicket_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        _manager = Resolve<LoginTicketManager>();
    }

    [Fact]
    public async Task Ticket_Should_Work_Once_For_An_Account_On_It()
    {
        var first = await CreateUserAsync(await CreateTenantAsync());
        var second = await CreateUserAsync(await CreateTenantAsync());
        var ticket = await CreateAsync(first, second);

        var result = await ConsumeAsync(ticket, second.Id);

        result.Succeeded.ShouldBeTrue();
        result.User.Id.ShouldBe(second.Id);
        result.RememberMe.ShouldBeTrue();
        result.DeviceName.ShouldBe("test device");
        (await ConsumeAsync(ticket, second.Id)).Succeeded.ShouldBeFalse();
        (await ConsumeAsync(ticket, first.Id)).Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task Should_Store_Only_Hashes()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var ticket = await CreateAsync(user);

        var hash = SecretToken.Hash(ticket);
        var row = (await ReadAllAsync<LoginTicket>(q => q.Where(t => t.TokenHash == hash))).Single();

        var stored = JsonSerializer.Serialize(row);
        stored.ShouldNotContain(ticket, Case.Insensitive);
        stored.ShouldNotContain(user.SecurityStamp, Case.Insensitive);
    }

    [Fact]
    public async Task Parallel_Use_Should_Succeed_Once()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var ticket = await CreateAsync(user);
        Task<LoginTicketResult> second = null;

        await InUnitOfWorkAsync(async () =>
        {
            (await _manager.ConsumeAsync(ticket, user.Id)).Succeeded.ShouldBeTrue();

            // The first use is not committed, so the second one has to wait for it.
            using (ExecutionContext.SuppressFlow())
            {
                second = Task.Run(() => ConsumeAsync(ticket, user.Id));
            }

            (await Task.WhenAny(second, Task.Delay(1000))).ShouldNotBe(second);
        });

        (await second.WaitAsync(Deadline)).Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task Expired_Ticket_Should_Fail()
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var ticket = await CreateAsync(user);

        Time.Offset = LoginTicketManager.Lifetime + TimeSpan.FromSeconds(1);

        (await ConsumeAsync(ticket, user.Id)).Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task Ticket_Should_Fail_For_An_Account_That_Is_Not_On_It()
    {
        var tenantId = await CreateTenantAsync();
        var user = await CreateUserAsync(tenantId);
        var other = await CreateUserAsync(tenantId);
        var ticket = await CreateAsync(user);

        (await ConsumeAsync(ticket, other.Id)).Succeeded.ShouldBeFalse();
        (await ConsumeAsync("unknown", user.Id)).Succeeded.ShouldBeFalse();
        (await ConsumeAsync(ticket, user.Id)).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData("stamp")]
    [InlineData("user")]
    [InlineData("tenant")]
    public async Task Chosen_Account_Should_Be_Checked_Again(string change)
    {
        var user = await CreateUserAsync(await CreateTenantAsync());
        var ticket = await CreateAsync(user);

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

        (await ConsumeAsync(ticket, user.Id)).Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task Platform_Account_Should_Be_Accepted()
    {
        var user = await CreateUserAsync(null);

        (await ConsumeAsync(await CreateAsync(user), user.Id)).Succeeded.ShouldBeTrue();
    }

    private Task<string> CreateAsync(params User[] users)
    {
        return InUnitOfWorkAsync(() => _manager.CreateAsync(users, true, "test device"));
    }

    private Task<LoginTicketResult> ConsumeAsync(string ticket, long userId)
    {
        return InUnitOfWorkAsync(() => _manager.ConsumeAsync(ticket, userId));
    }
}
