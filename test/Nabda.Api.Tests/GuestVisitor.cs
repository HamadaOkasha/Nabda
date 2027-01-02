using Abp.Dependency;
using Microsoft.Data.SqlClient;
using Nabda.Bookings;
using Nabda.Notifications;
using Nabda.SqlTests;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nabda.Api.Tests;

/// <summary>Someone with a phone and a browser that runs no scripts.</summary>
public class GuestVisitor
{
    private readonly ApiFixture _api;
    private readonly Dictionary<string, string> _cookies = new();
    private readonly string _phone;
    private string _account = "InstaPay";

    /// <param name="phone">None for a new one.</param>
    public GuestVisitor(ApiFixture api, string phone = null)
    {
        _phone = phone ?? "010" + RandomNumberGenerator.GetInt32(100_000_000).ToString("D8");
        _api = api;
    }

    /// <summary>Books, finds the appointment again, moves it and cancels it.</summary>
    public async Task BookAsync(string slug)
    {
        // The one branch and service are chosen already
        var times = await GetAsync("/ar/book/times/" + slug);
        times.ShouldContain("noindex");
        times.ShouldContain("السبت");
        var links = Regex.Matches(times, "href=\"(/ar/book/details/[^\"]+)\"").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();
        links.Count.ShouldBeGreaterThan(10);
        ShouldBeAtStep(times, 1);

        // Everything missing: every field says so, and nothing is sent
        var details = await GetAsync(links[3]);
        ShouldBeAtStep(details, 2);
        details.ShouldContain("200 جنيه");
        details.ShouldContain("نص مؤقت");
        details.ShouldNotContain("checked");
        var rejected = await ReadAsync(await PostAsync(links[3], details, new()));
        Regex.Matches(rejected, "aria-invalid=\"true\"").Count.ShouldBe(3);
        CodesSent().ShouldBeEmpty();

        var form = new Dictionary<string, string>
        {
            ["FullName"] = "سارة محمد", ["Phone"] = _phone, ["Consent"] = Value(details, "Consent")
        };
        (await ReadAsync(await PostAsync(links[3], details, new(form) { ["Phone"] = "0101" }))).ShouldContain("رقم موبايل مصري");
        CodesSent().ShouldBeEmpty();

        // The same form twice keeps one time and sends one code
        ShouldLeadTo(await PostAsync(links[3], details, form), "/ar/book/code");
        ShouldLeadTo(await PostAsync(links[3], details, form), "/ar/book/code");
        CodesSent().Count.ShouldBe(1);
        _cookies["nabda_booking"].ShouldNotContain(_phone);
        (await GetAsync("/ar/book/times/" + slug)).ShouldNotContain(WebUtility.HtmlEncode(links[3]));

        // Back to correct the name: their own time is free for them, but not for someone else
        var again = await GetAsync(links[3]);
        again.ShouldContain("value=\"سارة محمد\"");
        again.ShouldNotContain("checked");
        var own = new Dictionary<string, string>(_cookies);
        _cookies.Remove("nabda_booking");
        (await GetAsync(links[3])).ShouldNotContain("name=\"FullName\"");
        _cookies["nabda_booking"] = own["nabda_booking"];

        // Another time instead: the first is free again, and its form cannot bring it back
        var code = await GetAsync("/ar/book/code");
        ShouldBeAtStep(code, 3);
        (await PostAsync("/ar/book/code?handler=Other", code, new())).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        (await GetAsync("/ar/book/times/" + slug)).ShouldContain(WebUtility.HtmlEncode(links[3]));
        details = await ReadAsync(await PostAsync(links[3], details, new(form)));
        details.ShouldContain("انتهت دقائق حجز الموعد لك");
        details.ShouldContain("سارة محمد");
        // Too soon for another code, so nothing is kept
        (await ReadAsync(await PostAsync(links[3], details, new(form)))).ShouldContain("انتظر");
        (await GetAsync("/ar/book/times/" + slug)).ShouldContain(WebUtility.HtmlEncode(links[3]));
        await LetTimePassAsync();
        details = await GetAsync(links[4]);
        ShouldLeadTo(await PostAsync(links[4], details, new(form)), "/ar/book/code");

        code = await GetAsync("/ar/book/code");
        code.ShouldContain("سارة محمد");
        (await ReadAsync(await PostAsync("/ar/book/code", code, new() { ["Code"] = Wrong(CodesSent()[1]) }))).ShouldContain("الرمز غير صحيح");
        (await ReadAsync(await PostAsync("/ar/book/code?handler=Again", code, new()))).ShouldContain("انتظر");
        // A double click: both answers lead to the one appointment
        var right = new Dictionary<string, string> { ["Code"] = CodesSent()[1] };
        foreach (var booked in await Task.WhenAll(
                     PostAsync("/ar/book/code", code, right), PostAsync("/ar/book/code", code, right)))
        {
            ShouldLeadTo(booked, "/ar/booking/details");
        }

        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/ar/book/code")), "/ar/booking/details");

        var appointment = await GetAsync("/ar/booking/details");
        appointment.ShouldContain("في انتظار موافقة العيادة");
        appointment.ShouldContain("سارة محمد");
        var number = Regex.Match(appointment, "<bdi dir=\"ltr\">([2-9A-Z]{8})</bdi></strong>").Groups[1].Value;
        number.Length.ShouldBe(8);

        // Another day: only the number and the phone, and nothing before the code
        _cookies.Clear();
        await LetTimePassAsync();
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/booking/details")), "/en/booking");
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/booking/move")), "/en/booking");
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/book/code")), "/en/booking");
        var track = await GetAsync("/en/booking");
        (await ReadAsync(await PostAsync("/en/booking", track, new() { ["Number"] = number, ["Phone"] = "01000000000" })))
            .ShouldContain("There is no booking");
        CodesSent().Count.ShouldBe(2);
        var find = new Dictionary<string, string>
        {
            ["Number"] = number.ToLowerInvariant(), ["Phone"] = _phone, ["FormKey"] = Value(track, "FormKey")
        };
        ShouldLeadTo(await PostAsync("/en/booking", track, find), "/en/booking/code");

        // Without this browser's cookie only the same form gets the waiting code
        _cookies.Remove("nabda_appointment");
        (await ReadAsync(await PostAsync("/en/booking", track, new(find) { ["FormKey"] = Guid.NewGuid().ToString() })))
            .ShouldContain("class=\"problem\"");
        ShouldLeadTo(await PostAsync("/en/booking", track, find), "/en/booking/code");
        CodesSent().Count.ShouldBe(3);
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/booking/details")), "/en/booking");
        ShouldLeadTo(await PostAsync("/en/booking/details?handler=Cancel", track, new()), "/en/booking");
        code = await GetAsync("/en/booking/code");
        (await ReadAsync(await PostAsync("/en/booking/code", code, new() { ["Code"] = Wrong(CodesSent()[2]) }))).ShouldContain("The code is wrong");
        ShouldLeadTo(await PostAsync("/en/booking/code", code, new() { ["Code"] = CodesSent()[2] }), "/en/booking/details");

        // Moves once
        appointment = await GetAsync("/en/booking/details");
        appointment.ShouldContain("/en/booking/move");
        var move = await GetAsync("/en/booking/move");
        var slots = Regex.Matches(move, "name=\"Slot\" value=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        ShouldLeadTo(await PostAsync("/en/booking/move", move, new() { ["Slot"] = slots[0] }), "/en/booking/details");
        appointment = await GetAsync("/en/booking/details");
        appointment.ShouldContain("5:00 pm");
        appointment.ShouldNotContain("/en/booking/move");
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/booking/move")), "/en/booking/details");

        // Another site cannot cancel it: the form has a token
        (await PostAsync("/en/booking/details?handler=Cancel", "", new())).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        ShouldLeadTo(await PostAsync("/en/booking/details?handler=Cancel", appointment, new()), "/en/booking/details");
        appointment = await GetAsync("/en/booking/details");
        appointment.ShouldContain("Cancelled by the patient");
        appointment.ShouldNotContain("Yes, cancel it");

        await HaveAccountAsync(number);
    }

    /// <summary>Finds the visit that is over, and books its one follow-up with a double click.</summary>
    public async Task FollowUpAsync(string number)
    {
        var track = await GetAsync("/en/booking");
        ShouldLeadTo(await PostAsync("/en/booking", track, new()
        {
            ["Number"] = number, ["Phone"] = _phone, ["FormKey"] = Value(track, "FormKey")
        }), "/en/booking/code");
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/booking/followup")), "/en/booking");
        var code = await GetAsync("/en/booking/code");
        ShouldLeadTo(await PostAsync("/en/booking/code", code, new() { ["Code"] = CodesSent().Last() }), "/en/booking/details");
        (await GetAsync("/en/booking/details")).ShouldContain("/en/booking/followup");

        var page = await GetAsync("/en/booking/followup");
        page.ShouldNotContain("[P"); // A missing text
        page.ShouldContain("EGP 20");
        (await ReadAsync(await PostAsync("/en/booking/followup", page, new() { ["Slot"] = "x" }))).ShouldContain("class=\"problem\"");
        var form = new Dictionary<string, string>
        {
            ["Key"] = Value(page, "Key"), ["Branch"] = Value(page, "Branch"),
            ["Slot"] = Regex.Match(page, "name=\"Slot\" value=\"([^\"]+)\"").Groups[1].Value
        };
        foreach (var booked in await Task.WhenAll(
                     PostAsync("/en/booking/followup", page, form), PostAsync("/en/booking/followup", page, form)))
        {
            ShouldLeadTo(booked, "/en/booking/details");
        }

        var appointment = await GetAsync("/en/booking/details");
        appointment.ShouldNotContain(number);
        appointment.ShouldNotContain("/en/booking/followup");
        appointment.ShouldContain("EGP 20");
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/booking/followup")), "/en/booking/details");
    }

    /// <summary>The appointment lost its time: takes the nearest other one, with a double click.</summary>
    public async Task ChooseAfterAbsenceAsync()
    {
        const string away = "/en/booking/away";
        (await GetAsync("/en/booking/details")).ShouldContain(away);
        var page = await GetAsync(away);
        page.ShouldNotContain("[P"); // A missing text
        (await ReadAsync(await PostAsync(away, page, new() { ["Slot"] = "x" }))).ShouldContain("class=\"problem\"");
        var form = new Dictionary<string, string>
        {
            ["Branch"] = Value(page, "Branch"), ["Slot"] = Regex.Match(page, "name=\"Slot\" value=\"([^\"]+)\"").Groups[1].Value
        };
        foreach (var chosen in await Task.WhenAll(PostAsync(away, page, form), PostAsync(away, page, form)))
        {
            ShouldLeadTo(chosen, "/en/booking/details");
        }

        (await GetAsync("/en/booking/details")).ShouldNotContain(away);
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, away)), "/en/booking/details");
    }

    /// <summary>Wants no other time.</summary>
    public async Task DeclineAfterAbsenceAsync()
    {
        const string away = "/en/booking/away";
        var page = await GetAsync(away);
        ShouldLeadTo(await PostAsync(away + "?handler=Decline", page, new()), "/en/booking/details");
        (await GetAsync("/en/booking/details")).ShouldContain("Cancelled");
    }

    /// <summary>A procedure says what it asks and that the clinic books it. No page offers its times.</summary>
    public async Task ShouldNotBookProcedureAsync(string slug, int branchId, int serviceId)
    {
        var page = await GetAsync("/ar/doctor/" + slug, isPrivate: false);
        page.ShouldContain("صيام 6 ساعات");
        page.ShouldContain("من 18 إلى 40 سنة");
        page.ShouldContain("احجز كشفًا أولًا");
        // The times of the visit that can be booked, and only the link to the other language keeps the address
        var times = await GetAsync($"/ar/book/times/{slug}?branch={branchId}&service={serviceId}");
        times.ShouldContain("/ar/book/details/" + slug);
        times.ShouldNotContain($"service={serviceId}&amp;");
    }

    /// <summary>Makes an account, sees the booking there, forgets the password and signs out.</summary>
    private async Task HaveAccountAsync(string number)
    {
        _cookies.Clear();
        await LetTimePassAsync();
        await LetMessagesGoAsync();
        await ShouldBeSignedOutAsync();
        var login = await GetAsync("/en/account/login");
        (await ReadAsync(await PostAsync("/en/account/login", login, new() { ["Phone"] = _phone, ["Password"] = "Wrong-123" })))
            .ShouldContain("class=\"problem\"");

        var password = await ProvePhoneAsync();
        password.ShouldContain("Create the account");
        Regex.Matches(await ReadAsync(await PostAsync("/en/account/password", password, new())), "aria-invalid=\"true\"").Count.ShouldBe(3);
        var form = new Dictionary<string, string>
        {
            ["FullName"] = "سارة محمد", ["Password"] = "123", ["Consent"] = Value(password, "Consent")
        };
        (await ReadAsync(await PostAsync("/en/account/password", password, form))).ShouldContain("class=\"problem\"");
        form["Password"] = "Patient-123";
        ShouldLeadTo(await PostAsync("/en/account/password", password, form), "/en/account");
        ShouldLeadTo(await PostAsync("/en/account/password", password, form), "/en/account"); // Sent twice

        // What was booked as a guest, with the same name
        var account = await GetAsync("/en/account");
        account.ShouldContain("Hello, سارة محمد");
        account.ShouldContain("Cancelled by the patient");
        account.ShouldNotContain("[P"); // A missing text
        Value(account, "Number").ShouldBe(number);
        (await ReadAsync(await PostAsync("/en/account?handler=Add", account, new()))).ShouldContain("This field is required.");
        (await ReadAsync(await PostAsync("/en/account?handler=Add", account, new() { ["Number"] = "ABCD2345" })))
            .ShouldContain("There is no booking");
        ShouldLeadTo(await PostAsync("/en/account?handler=Open", account, new() { ["Number"] = "ABCD2345" }), "/en/account");
        ShouldLeadTo(await PostAsync("/en/account?handler=Open", account, new() { ["Number"] = number }), "/en/booking/details");
        (await GetAsync("/en/booking/details")).ShouldContain("<a class=\"button back\" href=\"/en/account\">Back to my account</a>");
        (await GetAsync("/en/booking/details")).ShouldNotContain("free account");

        await ReadNoticesAsync(number);

        var profile = await GetAsync("/en/account/profile");
        ShouldLeadTo(
            await PostAsync("/en/account/profile", profile, new() { ["FullName"] = "Sara <b>Ali" }), "/en/account/profile?saved=true");
        (await GetAsync("/en/account")).ShouldContain("Hello, Sara &lt;b&gt;Ali");

        var data = await GetAsync("/en/account/data");
        (await ReadAsync(await PostAsync("/en/account/data", data, new()))).ShouldContain("aria-invalid=\"true\"");
        ShouldLeadTo(
            await PostAsync("/en/account/data", data, new() { ["Kind"] = "4", ["Details"] = "Please" }), "/en/account/data?sent=true");

        // A new password signs out every other browser
        var other = _cookies["nabda_account"];
        await LetTimePassAsync();
        password = await ProvePhoneAsync();
        password.ShouldNotContain("name=\"FullName\"");
        ShouldLeadTo(await PostAsync("/en/account/password", password, new() { ["Password"] = "Patient-456" }), "/en/account");
        var mine = _cookies["nabda_account"];
        _cookies["nabda_account"] = other;
        await ShouldBeSignedOutAsync();
        _cookies["nabda_account"] = mine;
        profile = await GetAsync("/en/account/profile");

        // They proved the phone for a new password, and signed out instead
        await LetTimePassAsync();
        await ProvePhoneAsync();
        ShouldLeadTo(await PostAsync("/en/account/profile?handler=Logout", profile, new()), "/en");
        await ShouldBeSignedOutAsync();
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/account/password")), "/en/account/start");
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/booking/details")), "/en/booking");
        login = await GetAsync("/en/account/login");
        (await ReadAsync(await PostAsync("/en/account/login", login, new() { ["Phone"] = _phone, ["Password"] = "Patient-123" })))
            .ShouldContain("class=\"problem\"");
        ShouldLeadTo(
            await PostAsync("/en/account/login", login, new() { ["Phone"] = _phone, ["Password"] = "Patient-456" }), "/en/account");
    }

    /// <summary>Two are new. Opening one leads to its booking, and the rest are marked at once.</summary>
    private async Task ReadNoticesAsync(string number)
    {
        (await GetAsync("/en/account/notifications")).ShouldContain("There are no notifications yet");
        var userId = (await IocManager.Instance.Resolve<Nabda.Patients.PatientAccountManager>().FindActiveAsync("+2" + _phone)).Id;
        foreach (var (message, time) in new[] { (PatientMessage.Confirmed, new TimeOnly(17, 30)), (PatientMessage.FollowUpReminder, (TimeOnly?)null) })
        {
            await IocManager.Instance.Resolve<UserNotices>().SendAsync(
                Random.Shared.NextInt64(1L << 40, 1L << 50), Notices.For(message), null, new[] { userId },
                new NoticeData(number, new DateOnly(2030, 1, 7), time, "Dr <b>Test"));
        }

        (await GetAsync("/en/account")).ShouldContain("Notifications (2 new)");
        var page = await GetAsync("/en/account/notifications");
        page.ShouldContain("Appointment confirmed");
        page.ShouldContain("5:30 pm");
        page.ShouldContain("You can book it until Monday");
        page.ShouldContain("Dr &lt;b&gt;Test");
        ShouldLeadTo(await PostAsync("/en/account/notifications?handler=Open", page, new()
        {
            ["Id"] = Value(page, "Id"), ["Number"] = number
        }), "/en/booking/details");
        (await GetAsync("/en/account")).ShouldContain("Notifications (1 new)");
        ShouldLeadTo(await PostAsync("/en/account/notifications?handler=Open", page, new()
        {
            ["Id"] = Guid.NewGuid().ToString(), ["Number"] = "ABCD2345"
        }), "/en/account/notifications");
        ShouldLeadTo(await PostAsync("/en/account/notifications?handler=ReadAll", page, new()), "/en/account/notifications");
        (await GetAsync("/en/account/notifications")).ShouldNotContain("Mark all as read");
    }

    /// <returns>The page that asks for the password.</returns>
    private async Task<string> ProvePhoneAsync()
    {
        var sent = CodesSent().Count;
        var start = await GetAsync("/en/account/start");
        (await ReadAsync(await PostAsync("/en/account/start", start, new() { ["Phone"] = "12" }))).ShouldContain("class=\"problem\"");
        var form = new Dictionary<string, string> { ["Phone"] = _phone, ["FormKey"] = Value(start, "FormKey") };
        ShouldLeadTo(await PostAsync("/en/account/start", start, form), "/en/account/code");
        ShouldLeadTo(await PostAsync("/en/account/start", start, new() { ["Phone"] = _phone }), "/en/account/code"); // Twice

        // Without this browser's cookie only the same form gets the waiting code
        _cookies.Remove("nabda_account_code", out var waiting);
        (await ReadAsync(await PostAsync("/en/account/start", start, new() { ["Phone"] = _phone }))).ShouldContain("class=\"problem\"");
        ShouldLeadTo(await PostAsync("/en/account/start", start, form), "/en/account/code");
        _cookies["nabda_account_code"] = waiting;
        CodesSent().Count.ShouldBe(sent + 1);
        var code = await GetAsync("/en/account/code");
        (await ReadAsync(await PostAsync("/en/account/code", code, new() { ["Code"] = Wrong(CodesSent().Last()) })))
            .ShouldContain("The code is wrong");
        ShouldLeadTo(await PostAsync("/en/account/code", code, new() { ["Code"] = CodesSent().Last() }), "/en/account/password");

        return await GetAsync("/en/account/password");
    }

    private async Task ShouldBeSignedOutAsync()
    {
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/account/notifications")), "/en/account/login");
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/account")), "/en/account/login");
    }

    /// <summary>Books a time that needs a deposit of 50 pounds, as far as the receipt.</summary>
    public async Task PayDepositAsync(string slug, string reference)
    {
        (await GetAsync("/en/doctor/" + slug, isPrivate: false)).ShouldContain("EGP 50");
        var times = await GetAsync("/en/book/times/" + slug);
        var link = WebUtility.HtmlDecode(Regex.Matches(times, "href=\"(/en/book/details/[^\"]+)\"")[7].Groups[1].Value);
        var details = await GetAsync(link);
        details.ShouldContain("you transfer EGP 50 first");
        ShouldLeadTo(await PostAsync(link, details, new()
        {
            ["FullName"] = "Huda Ali", ["Phone"] = _phone, ["Consent"] = Value(details, "Consent")
        }), "/en/book/code");

        // No payment page before the code
        ShouldLeadTo(await SendAsync(new HttpRequestMessage(HttpMethod.Get, "/en/book/pay")), "/en/book/code");
        var code = await GetAsync("/en/book/code");
        var right = new Dictionary<string, string> { ["Code"] = CodesSent().Single() };
        foreach (var next in await Task.WhenAll(
                     PostAsync("/en/book/code", code, right), PostAsync("/en/book/code", code, right)))
        {
            ShouldLeadTo(next, "/en/book/pay");
        }

        var pay = await GetAsync("/en/book/pay");
        ShouldBeAtStep(pay, 4);
        pay.ShouldContain("clinic@instapay");
        _account = Regex.Match(pay, "value=\"(InstaPay-[0-9]+)\"").Groups[1].Value;
        pay.ShouldContain("Mobile wallet - another account");
        pay.ShouldNotContain("[P"); // A missing text
        Value(pay, "Receipt.Amount").ShouldBe("50");
        var rejected = await ReadAsync(await SendReceiptAsync("/en/book/pay", pay, "", "x", null));
        Regex.Matches(rejected, "aria-invalid=\"true\"").Count.ShouldBe(3);
        var account = _account;
        _account = "InstaPay-x";
        rejected = await ReadAsync(await SendReceiptAsync("/en/book/pay", pay, reference, "50", ApiTestBase.Png));
        Regex.Match(rejected, "<[^>]*aria-invalid=\"true\"[^>]*>").Value.ShouldContain("Receipt.Method");
        _account = account;
        rejected = await ReadAsync(await SendReceiptAsync("/en/book/pay", pay, reference, "50", new byte[] { 1, 2, 3 }));
        rejected.ShouldContain("class=\"problem\"");

        // Arabic digits, and a double click
        foreach (var booked in await Task.WhenAll(
                     SendReceiptAsync("/en/book/pay", pay, reference, "٥٠", ApiTestBase.Png),
                     SendReceiptAsync("/en/book/pay", pay, reference, "٥٠", ApiTestBase.Png)))
        {
            ShouldLeadTo(booked, "/en/booking/details");
        }

        (await GetAsync("/en/booking/details")).ShouldContain("We have your receipt");
    }

    /// <summary>After the clinic has rejected the first receipt.</summary>
    public async Task PayAgainAsync(string reason, string reference)
    {
        const string page = "/en/booking/details";
        var appointment = await GetAsync(page);
        appointment.ShouldContain(reason);
        ShouldLeadTo(await SendReceiptAsync(page + "?handler=Receipt", appointment, reference, "50", ApiTestBase.Png), page);
        (await GetAsync(page)).ShouldNotContain("type=\"file\"");
    }

    public async Task ShouldSeeAsync(string text)
    {
        (await GetAsync("/en/booking/details")).ShouldContain(text);
    }

    private Task<HttpResponseMessage> SendReceiptAsync(string path, string page, string reference, string amount, byte[] file)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(_account), "Receipt.Method" }, { new StringContent(amount), "Receipt.Amount" },
            { new StringContent(reference), "Receipt.Reference" },
            { new StringContent(Value(page, "__RequestVerificationToken")), "__RequestVerificationToken" }
        };
        if (file != null)
        {
            form.Add(new ByteArrayContent(file), "Receipt.File", "receipt.png");
        }

        return SendAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = form });
    }

    /// <summary>Reports a page, after two forms that are not complete.</summary>
    public async Task ReportAsync(string slug, string details)
    {
        var path = "/en/report/" + slug;
        var page = await GetAsync(path);
        page.ShouldContain("noindex");
        page.ShouldNotContain("[P"); // A missing text

        (await ReadAsync(await PostAsync(path, page, new() { ["Reason"] = "" }))).ShouldContain("This field is required");
        var rejected = await ReadAsync(await PostAsync(path, page, new() { ["Reason"] = "4", ["Details"] = " " }));
        rejected.ShouldContain("id=\"DetailsError\">This field is required");
        rejected = await ReadAsync(await PostAsync(path, page, new() { ["Reason"] = "1", ["Details"] = new string('x', 501) }));
        rejected.ShouldContain("500 characters");
        (await ReadAsync(await PostAsync(path, page, new() { ["Reason"] = "9" }))).ShouldContain("This field is required");

        ShouldLeadTo(await PostAsync(path, page, new() { ["Reason"] = "2", ["Details"] = details }), path + "?sent=true");
        (await GetAsync(path + "?sent=true")).ShouldContain("We have received your report");
    }

    /// <summary>As if the last code had been sent a while ago.</summary>
    private async Task LetTimePassAsync()
    {
        await using var connection = new SqlConnection(_api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "UPDATE OtpCodes SET CreationTime = DATEADD(day, -2, CreationTime) WHERE Phone = @phone", connection);
        command.Parameters.AddWithValue("@phone", "+2" + _phone);
        (await command.ExecuteNonQueryAsync()).ShouldBeGreaterThan(0);
    }

    /// <summary>What was booked before the account is not in its notices, unless the outbox comes to it later.</summary>
    private async Task LetMessagesGoAsync()
    {
        await using var connection = new SqlConnection(_api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM OutboxMessages WHERE ProcessedAt IS NULL AND FailedAt IS NULL AND NextAttemptAt <= @now", connection);
        command.Parameters.AddWithValue("@now", DateTime.UtcNow);
        for (var i = 0; (int)await command.ExecuteScalarAsync() > 0; i++)
        {
            i.ShouldBeLessThan(120, "The outbox stands still.");
            await Task.Delay(500);
        }
    }

    private List<string> CodesSent()
    {
        return IocManager.Instance.Resolve<SmsScript>().Sent
            .Where(m => m.Recipient == "+2" + _phone)
            .Select(m => Regex.Match(m.Body, "(?<![0-9])[0-9]{6}(?![0-9])").Value)
            .Where(c => c != "").ToList();
    }

    private static string Wrong(string code) => code == "111111" ? "222222" : "111111";

    private static string Value(string html, string name)
    {
        return Regex.Match(html, $"name=\"{name}\"[^>]*? value=\"([^\"]*)\"").Groups[1].Value;
    }

    /// <summary>The page says which step of the booking this is, and only one.</summary>
    private static void ShouldBeAtStep(string html, int step)
    {
        var steps = Regex.Matches(Regex.Match(html, "<ol class=\"progress\".*?</ol>", RegexOptions.Singleline).Value, "<li[^>]*>");
        steps.Select((item, index) => item.Value.Contains("aria-current=\"step\"") ? index + 1 : 0).Where(number => number > 0).ShouldBe([step]);
    }

    private static void ShouldLeadTo(HttpResponseMessage response, string path)
    {
        // What the page says is wrong, if it was shown again
        var html = response.Content.ReadAsStringAsync().Result;
        response.StatusCode.ShouldBe(HttpStatusCode.Redirect,
            string.Join("; ", Regex.Matches(html, "<p class=\"(problem|field-error)\"[^>]*>([^<]+)<").Select(m => m.Groups[2].Value)));
        response.Headers.Location.ToString().ShouldBe(path);
    }

    private async Task<string> GetAsync(string path, bool isPrivate = true)
    {
        var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, path));
        if (isPrivate)
        {
            response.Headers.CacheControl.NoStore.ShouldBeTrue();
        }

        return await ReadAsync(response);
    }

    private static async Task<string> ReadAsync(HttpResponseMessage response)
    {
        var html = await response.Content.ReadAsStringAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, html);
        // The browser's own messages are not in the language of the page. The first wrong field is shown instead
        Regex.Matches(html, "<form(?![^>]* novalidate)").Count.ShouldBe(0);
        Regex.Matches(html, " autofocus").Count.ShouldBe(html.Contains("aria-invalid=\"true\"") ? 1 : 0);

        return html;
    }

    /// <param name="page">Where the form was, for its hidden fields.</param>
    private Task<HttpResponseMessage> PostAsync(string path, string page, Dictionary<string, string> fields)
    {
        fields = new Dictionary<string, string>(fields);
        foreach (var name in new[] { "Key", "__RequestVerificationToken" })
        {
            fields.TryAdd(name, Value(page, name));
        }

        return SendAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(fields) });
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        if (_cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", _cookies.Select(c => $"{c.Key}={c.Value}")));
        }

        var response = await _api.Client.SendAsync(request);
        lock (_cookies)
        {
            KeepCookies(response);
        }

        return response;
    }

    private void KeepCookies(HttpResponseMessage response)
    {
        foreach (var cookie in response.Headers.TryGetValues("Set-Cookie", out var values) ? values : Array.Empty<string>())
        {
            var parts = cookie.Split(';')[0].Split('=', 2);
            if (parts[1] == "")
            {
                _cookies.Remove(parts[0]);
                continue;
            }

            cookie.ShouldContain("httponly", Case.Insensitive);
            cookie.ShouldContain("samesite=strict", Case.Insensitive);
            _cookies[parts[0]] = parts[1];
        }
    }
}
