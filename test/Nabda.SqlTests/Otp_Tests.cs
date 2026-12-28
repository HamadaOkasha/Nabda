using Abp.Auditing;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Abp.Localization;
using Abp.Timing;
using Castle.Core.Logging;
using Microsoft.EntityFrameworkCore;
using Nabda.EntityFrameworkCore;
using Nabda.Notifications;
using Nabda.Otp;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Transactions;
using Xunit;

namespace Nabda.SqlTests;

public class Otp_Tests : NabdaSqlTestBase, IAsyncLifetime
{
    private const string Phone = "01012345678";
    private const string Normalized = "+201012345678";

    private readonly SmsScript _script;
    private readonly RecordingLogger _logger;
    private readonly TestClientInfoProvider _client;
    private readonly RecordingOtpAlert _alert;
    private readonly ManualClockProvider _clock = new();
    private IClockProvider _previousClock;

    public Otp_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
        _script = Resolve<SmsScript>();
        _logger = (RecordingLogger)Resolve<ILogger>();
        _client = (TestClientInfoProvider)Resolve<IClientInfoProvider>();
        _alert = (RecordingOtpAlert)Resolve<IOtpAlert>();
    }

    public async Task InitializeAsync()
    {
        _previousClock = Clock.Provider;
        _clock.Now = NextTestDay();
        Clock.Provider = _clock;
        _script.Reset();
        _logger.Lines.Clear();
        _client.ClientIpAddress = "198.51.100.1";
        _alert.Failure = null;
        _alert.HalfUsed.Clear();
        _alert.FewVerified.Clear();

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            await context.OtpCodes.ExecuteDeleteAsync();
            await context.NotificationLogs.ExecuteDeleteAsync();

            // The test database is not seeded, and localization needs a language.
            if (!await context.Languages.AnyAsync(l => l.TenantId == null))
            {
                context.Languages.Add(new ApplicationLanguage(null, "en", "English"));
                context.Languages.Add(new ApplicationLanguage(null, "ar", "Arabic"));
                await context.SaveChangesAsync();
            }
        });
    }

    public Task DisposeAsync()
    {
        Clock.Provider = _previousClock;
        _script.Reset();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task A_Code_Should_Give_One_Proof_Which_Is_Used_Once()
    {
        var (reference, code) = await RequestAsync();
        var otp = (await CodesAsync()).Single();
        otp.Phone.ShouldBe(Normalized);
        otp.ExpiresAt.ShouldBe(_clock.Now.AddMinutes(5));
        otp.CodeHash.Length.ShouldBe(32);

        var proof = await VerifyAsync(reference, code);

        proof.ShouldNotBeNull();
        (await VerifyAsync(reference, code)).ShouldBeNull();
        (await ConsumeAsync(proof)).ShouldBe(Normalized);
        (await ConsumeAsync(proof)).ShouldBeNull();
    }

    [Fact]
    public async Task Parallel_Requests_With_The_Right_Code_Should_Give_One_Proof()
    {
        var (reference, code) = await RequestAsync();

        var proofs = await ParallelAsync(5, _ => VerifyAsync(reference, code));

        proofs.Count(p => p != null).ShouldBe(1);
    }

    [Fact]
    public async Task Parallel_Requests_To_Use_A_Proof_Should_Succeed_Once()
    {
        var (reference, code) = await RequestAsync();
        var proof = await VerifyAsync(reference, code);

        var phones = await ParallelAsync(5, _ => ConsumeAsync(proof));

        phones.Count(p => p != null).ShouldBe(1);
    }

    [Fact]
    public async Task Five_Parallel_Wrong_Attempts_Should_Use_Up_The_Code()
    {
        var (reference, code) = await RequestAsync();

        (await ParallelAsync(5, i => VerifyAsync(reference, Wrong(code)))).ShouldAllBe(p => p == null);

        (await CodesAsync()).Single().Attempts.ShouldBe(5);
        (await VerifyAsync(reference, code)).ShouldBeNull();
    }

    [Fact]
    public async Task The_Fifth_Attempt_Should_Still_Be_Accepted_And_No_More_Counted()
    {
        var (reference, code) = await RequestAsync();
        for (var i = 0; i < 4; i++)
        {
            (await VerifyAsync(reference, Wrong(code))).ShouldBeNull();
        }

        (await VerifyAsync(reference, code)).ShouldNotBeNull();

        var (second, secondCode) = await RequestAsync("01112345678");
        await ParallelAsync(20, _ => VerifyAsync(second, Wrong(secondCode), phone: "01112345678"));
        (await CodesAsync()).Single(c => c.PublicId == second).Attempts.ShouldBe(5);
    }

    [Fact]
    public async Task A_Failed_Verification_Should_Count_Even_If_The_Caller_Rolls_Back()
    {
        var (reference, code) = await RequestAsync();

        using (Resolve<IUnitOfWorkManager>().Begin())
        {
            await VerifyAsync(reference, Wrong(code));
        }

        (await CodesAsync()).Single().Attempts.ShouldBe(1);
    }

    [Fact]
    public async Task Another_Phone_Purpose_Or_Reference_Should_Be_Refused_Without_Counting()
    {
        var (reference, code) = await RequestAsync();

        (await VerifyAsync(reference, code, phone: "01112345678")).ShouldBeNull();
        (await VerifyAsync(reference, code, OtpPurpose.PasswordReset)).ShouldBeNull();
        (await VerifyAsync(Guid.NewGuid(), code)).ShouldBeNull();

        (await CodesAsync()).Single().Attempts.ShouldBe(0);
        var proof = await VerifyAsync(reference, code, phone: "+20 101 234 5678");
        (await ConsumeAsync(proof, OtpPurpose.PasswordReset)).ShouldBeNull();
        (await ConsumeAsync("not a proof")).ShouldBeNull();
        (await ConsumeAsync(new string('z', 64))).ShouldBeNull();
        (await ConsumeAsync(proof)).ShouldBe(Normalized);
    }

    [Fact]
    public async Task A_Code_Should_Be_Accepted_In_Arabic_Digits()
    {
        var (reference, code) = await RequestAsync();

        var arabic = new string(code.Select(c => (char)('\u0660' + c - '0')).ToArray());

        (await VerifyAsync(reference, arabic)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Code_And_Proof_Should_Expire()
    {
        var (reference, code) = await RequestAsync();
        _clock.Now += TimeSpan.FromMinutes(5);
        (await VerifyAsync(reference, code)).ShouldBeNull();

        var (second, secondCode) = await RequestAsync();
        _clock.Now += TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1);
        var proof = await VerifyAsync(second, secondCode);
        proof.ShouldNotBeNull();

        _clock.Now += TimeSpan.FromMinutes(15);
        (await ConsumeAsync(proof)).ShouldBeNull();
    }

    [Fact]
    public async Task A_Rollback_Should_Restore_The_Proof()
    {
        var (reference, code) = await RequestAsync();
        var proof = await VerifyAsync(reference, code);

        using (Resolve<IUnitOfWorkManager>().Begin(TransactionScopeOption.RequiresNew))
        {
            (await Resolve<OtpManager>().ConsumeAsync(proof, OtpPurpose.Booking)).ShouldBe(Normalized);
        }

        (await ConsumeAsync(proof)).ShouldBe(Normalized);
    }

    [Fact]
    public async Task Request_And_Consume_Should_Demand_The_Right_Kind_Of_Unit_Of_Work()
    {
        await Should.ThrowAsync<InvalidOperationException>(
            () => Resolve<OtpManager>().ConsumeAsync("proof", OtpPurpose.Booking));

        await Should.ThrowAsync<InvalidOperationException>(() => InUnitOfWorkAsync(
            () => (Task)Resolve<OtpManager>().RequestAsync(Phone, OtpPurpose.Booking)));

        (await CodesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_Invalid_Phone_Should_Send_Nothing()
    {
        var result = await Resolve<OtpManager>().RequestAsync("01312345678", OtpPurpose.Booking);

        result.Status.ShouldBe(OtpRequestStatus.InvalidPhone);
        _script.Sent.ShouldBeEmpty();
        (await CodesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Phone_Should_Wait_Sixty_Seconds_Whatever_The_Purpose()
    {
        var first = await Resolve<OtpManager>().RequestAsync(Phone, OtpPurpose.Booking, "hold-1");
        first.ResendAfterSeconds.ShouldBe(60);
        (await CodesAsync()).Single().ReferenceId.ShouldBe("hold-1");

        _clock.Now += TimeSpan.FromSeconds(45);
        var early = await Resolve<OtpManager>().RequestAsync(Phone, OtpPurpose.PasswordReset);
        early.ShouldBe(new OtpRequestResult(OtpRequestStatus.LimitReached, null, 15));

        _clock.Now += TimeSpan.FromSeconds(15);
        (await SendAsync(Phone)).Status.ShouldBe(OtpRequestStatus.Sent);
        _script.Sent.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_Phone_Should_Get_Five_Codes_An_Hour()
    {
        for (var i = 0; i < 5; i++)
        {
            (await SendAsync(Phone)).Status.ShouldBe(OtpRequestStatus.Sent);
            _clock.Now += TimeSpan.FromMinutes(2);
        }

        var sixth = await SendAsync(Phone);
        sixth.Status.ShouldBe(OtpRequestStatus.LimitReached);
        sixth.ResendAfterSeconds.ShouldBe(50 * 60);
        (await SendAsync("01112345678")).Status.ShouldBe(OtpRequestStatus.Sent);

        _clock.Now += TimeSpan.FromMinutes(50);
        (await SendAsync(Phone)).Status.ShouldBe(OtpRequestStatus.Sent);
    }

    [Fact]
    public async Task Parallel_Requests_For_One_Phone_Should_Send_One_Code()
    {
        var results = await ParallelAsync(8, _ => SendAsync(Phone));

        results.Count(r => r.Status == OtpRequestStatus.Sent).ShouldBe(1);
        results.Count(r => r.Status == OtpRequestStatus.LimitReached).ShouldBe(7);
        _script.Sent.Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_Address_Should_Get_Five_Codes_A_Minute_And_Twenty_An_Hour()
    {
        _client.ClientIpAddress = "203.0.113.7";

        var results = await ParallelAsync(10, i => SendAsync(PhoneNumber(i)));
        results.Count(r => r.Status == OtpRequestStatus.Sent).ShouldBe(5);

        for (var minute = 1; minute < 4; minute++)
        {
            _clock.Now += TimeSpan.FromMinutes(1);
            for (var i = 0; i < 5; i++)
            {
                (await SendAsync(PhoneNumber(100 * minute + i))).Status.ShouldBe(OtpRequestStatus.Sent);
            }
        }

        _clock.Now += TimeSpan.FromMinutes(1);
        (await SendAsync(PhoneNumber(900))).Status.ShouldBe(OtpRequestStatus.LimitReached);

        _client.ClientIpAddress = "203.0.113.8";
        (await SendAsync(PhoneNumber(901))).Status.ShouldBe(OtpRequestStatus.Sent);
    }

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff:ffff:ffff:ffff", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("203.0.113.9", "::ffff:203.0.113.9", true)]
    [InlineData(null, null, true)] // Requests without an address share one limit
    public async Task Addresses_Should_Share_A_Limit_By_Network(string first, string second, bool shared)
    {
        _client.ClientIpAddress = first;
        for (var i = 0; i < 5; i++)
        {
            (await SendAsync(PhoneNumber(i))).Status.ShouldBe(OtpRequestStatus.Sent);
        }

        _client.ClientIpAddress = second;

        (await SendAsync(PhoneNumber(5))).Status.ShouldBe(
            shared ? OtpRequestStatus.LimitReached : OtpRequestStatus.Sent);
    }

    [Fact]
    public async Task A_Phone_Should_Get_Ten_Codes_A_Day()
    {
        for (var i = 0; i < 10; i++)
        {
            (await SendAsync(Phone)).Status.ShouldBe(OtpRequestStatus.Sent);
            _clock.Now += TimeSpan.FromMinutes(15);
        }

        var eleventh = await SendAsync(Phone);
        eleventh.Status.ShouldBe(OtpRequestStatus.LimitReached);
        eleventh.ResendAfterSeconds.ShouldBe((24 * 60 - 150) * 60);

        _clock.Now += TimeSpan.FromSeconds(eleventh.ResendAfterSeconds);
        (await SendAsync(Phone)).Status.ShouldBe(OtpRequestStatus.Sent);
    }

    [Fact]
    public async Task The_Platform_Should_Send_Two_Thousand_Codes_A_Day()
    {
        await AddCodesAsync(1998, _clock.Now.AddHours(-2));

        var results = await ParallelAsync(4, i => SendAsync(PhoneNumber(i)));

        results.Count(r => r.Status == OtpRequestStatus.Sent).ShouldBe(2);
        _clock.Now += TimeSpan.FromHours(22);
        (await SendAsync(PhoneNumber(10))).Status.ShouldBe(OtpRequestStatus.Sent);
    }

    [Fact]
    public async Task A_Failing_Alert_Should_Not_Change_The_Result()
    {
        await AddCodesAsync(150, _clock.Now.AddMinutes(-1), verified: true);
        _alert.Failure = new InvalidOperationException("secret detail");

        var result = await SendAsync(Phone);

        _alert.HalfUsed.Count.ShouldBe(1);
        result.Status.ShouldBe(OtpRequestStatus.Sent);
        result.Reference.ShouldNotBeNull();
        _script.Sent.Count.ShouldBe(1);
        _logger.Lines.ShouldContain(line => line.Contains("InvalidOperationException"));
        _logger.Lines.ShouldNotContain(line => line.Contains("secret detail"));
    }

    [Fact]
    public async Task The_Platform_Should_Send_Three_Hundred_Codes_An_Hour()
    {
        await AddCodesAsync(298, _clock.Now.AddMinutes(-30));

        var results = await ParallelAsync(6, i => SendAsync(PhoneNumber(i)));

        results.Count(r => r.Status == OtpRequestStatus.Sent).ShouldBe(2);
        results.Count(r => r.Status == OtpRequestStatus.LimitReached).ShouldBe(4);
        _clock.Now += TimeSpan.FromMinutes(30);
        (await SendAsync(PhoneNumber(10))).Status.ShouldBe(OtpRequestStatus.Sent);
    }

    [Theory]
    [InlineData(OtpPurpose.Booking)]
    [InlineData(OtpPurpose.BookingAccess)]
    [InlineData(OtpPurpose.PatientPasswordReset)]
    public async Task Public_Codes_Should_Leave_Room_For_Password_Resets(OtpPurpose purpose)
    {
        await AddCodesAsync(209, _clock.Now.AddMinutes(-30));
        (await SendAsync(PhoneNumber(1), purpose)).Status.ShouldBe(OtpRequestStatus.Sent);
        (await SendAsync(PhoneNumber(2), purpose)).Status.ShouldBe(OtpRequestStatus.LimitReached);
        (await SendAsync(PhoneNumber(2))).Status.ShouldBe(OtpRequestStatus.Sent);

        // The day
        await AddCodesAsync(1190, _clock.Now.AddHours(-3));
        _clock.Now += TimeSpan.FromHours(1);
        (await SendAsync(PhoneNumber(3), purpose)).Status.ShouldBe(OtpRequestStatus.LimitReached);
        (await SendAsync(PhoneNumber(3), OtpPurpose.DoctorRegistration)).Status.ShouldBe(OtpRequestStatus.Sent);
    }

    [Fact]
    public async Task Public_Codes_Should_Not_Use_Up_A_Phone()
    {
        for (var i = 0; i < 7; i++)
        {
            if (i == 4)
            {
                (await SendAsync(Phone, OtpPurpose.Booking)).Status.ShouldBe(OtpRequestStatus.LimitReached);
                (await SendAsync(Phone)).Status.ShouldBe(OtpRequestStatus.Sent);
                _clock.Now += TimeSpan.FromHours(1);
            }

            (await SendAsync(Phone, OtpPurpose.Booking)).Status.ShouldBe(OtpRequestStatus.Sent);
            _clock.Now += TimeSpan.FromMinutes(2);
        }

        _clock.Now += TimeSpan.FromHours(1);
        (await SendAsync(Phone, OtpPurpose.BookingAccess)).Status.ShouldBe(OtpRequestStatus.LimitReached);
        (await SendAsync(Phone)).Status.ShouldBe(OtpRequestStatus.Sent);
    }

    [Fact]
    public async Task A_Large_Network_Should_Share_An_Hourly_Limit()
    {
        await AddCodesAsync(99, _clock.Now.AddMinutes(-30), network: "2001:db8:1::/48");

        _client.ClientIpAddress = "2001:db8:1:2::1";
        (await SendAsync(PhoneNumber(1))).Status.ShouldBe(OtpRequestStatus.Sent);
        _client.ClientIpAddress = "2001:db8:1:ffff::1";
        (await SendAsync(PhoneNumber(2))).Status.ShouldBe(OtpRequestStatus.LimitReached);
        _client.ClientIpAddress = "2001:db8:2::1";
        (await SendAsync(PhoneNumber(3))).Status.ShouldBe(OtpRequestStatus.Sent);
        _client.ClientIpAddress = "203.0.113.9";
        (await SendAsync(PhoneNumber(4))).Status.ShouldBe(OtpRequestStatus.Sent);
    }

    [Fact]
    public async Task Half_Of_The_Platform_Limit_Should_Alert_Once_An_Hour()
    {
        await AddCodesAsync(148, _clock.Now.AddMinutes(-1), verified: true);

        await SendAsync(PhoneNumber(1));
        _alert.HalfUsed.ShouldBeEmpty();
        await SendAsync(PhoneNumber(2));
        await SendAsync(PhoneNumber(3));

        _alert.HalfUsed.ShouldBe(new[] { (150, 300) });

        _clock.Now += TimeSpan.FromHours(1);
        await AddCodesAsync(150, _clock.Now.AddMinutes(-1), verified: true);
        await SendAsync(PhoneNumber(4));
        _alert.HalfUsed.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(19, 0, false)] // Too few to tell
    [InlineData(20, 6, false)] // 30 percent
    [InlineData(20, 5, true)]
    public async Task Few_Verified_Codes_Should_Alert(int total, int verified, bool expected)
    {
        var created = _clock.Now.AddMinutes(-10);
        await AddCodesAsync(verified, created, verified: true);
        await AddCodesAsync(total - verified, created);
        // Neither a code that could still be entered nor one that was not sent says anything.
        await AddCodesAsync(10, _clock.Now.AddMinutes(-1));
        await AddCodesAsync(10, created, failed: true);

        await SendAsync(PhoneNumber(1));
        await SendAsync(PhoneNumber(2));

        _alert.FewVerified.ShouldBe(expected ? new[] { (verified, total) } : Array.Empty<(int, int)>());
    }

    [Fact]
    public async Task A_Failed_Send_Should_Waive_The_Wait_But_Count_Towards_The_Hour()
    {
        // A provider error can quote the text.
        _script.OnSend = (message, _) => throw new InvalidOperationException($"Cannot send '{message.Body}'");

        var results = new List<OtpRequestResult>();
        for (var i = 0; i < 6; i++)
        {
            results.Add(await SendAsync(Phone));
        }

        results.Take(5).ShouldAllBe(r =>
            r.Status == OtpRequestStatus.SendFailed && r.Reference != null && r.ResendAfterSeconds == 0);
        results[5].Status.ShouldBe(OtpRequestStatus.LimitReached);
        (await CodesAsync()).ShouldAllBe(c => c.SendFailedAt == _clock.Now);
        _logger.Lines.ShouldNotContain(line => line.Contains("Cannot send"));
    }

    [Fact]
    public async Task A_Send_That_Times_Out_Should_Leave_The_Code_Valid()
    {
        var manager = Resolve<OtpManager>();
        manager.SendTimeout.ShouldBe(TimeSpan.FromSeconds(10));
        manager.SendTimeout = TimeSpan.FromMilliseconds(200);
        string text = null;
        _script.OnSend = async (message, token) =>
        {
            text = message.Body;
            await Task.Delay(Timeout.Infinite, token);
        };

        var result = await manager.RequestAsync(Phone, OtpPurpose.Booking).WaitAsync(TimeSpan.FromSeconds(8));

        result.Status.ShouldBe(OtpRequestStatus.SendFailed);
        (await VerifyAsync(result.Reference.Value, CodeIn(text))).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    public async Task The_Message_Should_Fit_One_Sms_And_Warn_Against_Sharing(string language)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        try
        {
            await RequestAsync();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }

        var body = _script.Sent.Single().Body;
        body.Length.ShouldBeLessThanOrEqualTo(70);
        body.ShouldContain(language == "ar" ? "لا تشاركه" : "Do not share");
        CodeIn(body).Length.ShouldBe(6);
    }

    [Fact]
    public async Task The_Code_And_The_Proof_Should_Not_Reach_Logs_Or_The_Database()
    {
        var (reference, code) = await RequestAsync();
        await VerifyAsync(reference, Wrong(code));
        var proof = await VerifyAsync(reference, code);
        await ConsumeAsync(proof);

        _logger.Lines.ShouldNotBeEmpty();
        _logger.Lines.ShouldNotContain(line => line.Contains(code) || line.Contains(proof));
        (await StringColumnsContainingAsync(code)).ShouldBeEmpty();
        (await StringColumnsContainingAsync(proof)).ShouldBeEmpty();
        // The search does find what is there.
        (await StringColumnsContainingAsync(Normalized)).ShouldContain("OtpCodes.Phone");
    }

    private Task<OtpRequestResult> SendAsync(string phone, OtpPurpose purpose = OtpPurpose.PasswordReset)
    {
        return Resolve<OtpManager>().RequestAsync(phone, purpose);
    }

    private async Task<(Guid Reference, string Code)> RequestAsync(string phone = Phone)
    {
        // Past the wait after an earlier code.
        _clock.Now += TimeSpan.FromMinutes(1);
        var result = await SendAsync(phone, OtpPurpose.Booking);
        result.Status.ShouldBe(OtpRequestStatus.Sent);

        return (result.Reference.Value, CodeIn(_script.Sent.Last().Body));
    }

    private Task<string> VerifyAsync(
        Guid reference, string code, OtpPurpose purpose = OtpPurpose.Booking, string phone = Phone)
    {
        return Resolve<OtpManager>().VerifyAsync(reference, phone, purpose, code);
    }

    private Task<string> ConsumeAsync(string proof, OtpPurpose purpose = OtpPurpose.Booking)
    {
        return InUnitOfWorkAsync(() => Resolve<OtpManager>().ConsumeAsync(proof, purpose));
    }

    private static string CodeIn(string text)
    {
        return Regex.Match(text, "[0-9]{6}").Value;
    }

    private static string Wrong(string code)
    {
        return ((int.Parse(code) + 1) % 1_000_000).ToString("D6");
    }

    private static string PhoneNumber(int i)
    {
        return $"0100000{i:D4}";
    }

    private async Task<NabdaDbContext> ContextAsync()
    {
        return await Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }

    private Task<List<OtpCode>> CodesAsync()
    {
        return InUnitOfWorkAsync(async () => await (await ContextAsync()).OtpCodes.AsNoTracking().ToListAsync());
    }

    private Task AddCodesAsync(int count, DateTime created, bool verified = false, bool failed = false, string network = null)
    {
        return InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            context.OtpCodes.AddRange(Enumerable.Range(0, count).Select(i => new OtpCode
            {
                PublicId = Guid.NewGuid(),
                Phone = "+2015" + Guid.NewGuid().ToString("N").Substring(0, 8),
                Purpose = OtpPurpose.Booking,
                CodeHash = new byte[OtpCode.HashLength],
                ClientNetwork = network,
                CreationTime = created,
                ExpiresAt = created.AddMinutes(5),
                VerifiedAt = verified ? created : null,
                SendFailedAt = failed ? created : null
            }));
            await context.SaveChangesAsync();
        });
    }
}
