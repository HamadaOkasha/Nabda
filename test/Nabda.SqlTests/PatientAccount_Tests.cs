using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Otp;
using Nabda.Patients;
using Nabda.Privacy;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

/// <summary>The optional accounts of patients, and which bookings they show.</summary>
public class PatientAccount_Tests : OpenClinicSqlTestBase
{
    private const string Password = "Patient-123";

    public PatientAccount_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private PatientAccountManager Accounts => Resolve<PatientAccountManager>();

    [Fact]
    public async Task A_Withdrawal_Should_Count_At_Once_And_Only_For_Their_Own_Consents()
    {
        var clinic = await CreateOpenClinicAsync();
        var phone = NewPhone();
        using (ActFor(clinic))
        {
            await BookAsync(clinic, 11, phone, "Mona Ali");
            await BookAsync(clinic, 12, phone, "Omar Ali");
        }

        var user = await RegisterAsync(phone);
        var requests = Resolve<PersonalDataRequestManager>();
        var asked = await requests.CreateAsync(PersonalDataRequestKind.WithdrawConsent, "Mona Ali", phone, null, user.Id);
        (await requests.CreateAsync(PersonalDataRequestKind.WithdrawConsent, "Mona Ali", phone, null, user.Id)).Id.ShouldBe(asked.Id);

        async Task<List<(string Name, bool Withdrawn)>> ReadAsync() => (await InClinicAsync(clinic, c => (
                from consent in c.PatientConsents
                join patient in c.Patients on consent.PatientId equals patient.Id
                where patient.Phone == phone
                select new { patient.FullName, consent.WithdrawnAt }).ToListAsync()))
            .Select(c => (c.FullName, c.WithdrawnAt != null)).ToList();

        var consents = await ReadAsync();
        consents.Where(c => c.Name == "Mona Ali").ShouldAllBe(c => c.Withdrawn);
        consents.Single(c => c.Name == "Omar Ali").Withdrawn.ShouldBeFalse();

        // They book again, and agree to that. The answer to the old request leaves it alone
        using (ActFor(clinic))
        {
            await BookAsync(clinic, 13, phone, "Mona Ali");
        }

        await requests.CloseAsync(asked.Id, "Done", user.Id);
        (await ReadAsync()).Count(c => c.Name == "Mona Ali" && !c.Withdrawn).ShouldBe(1);

        // Asked twice while the first request is open: also what they agreed to in between
        await requests.CreateAsync(PersonalDataRequestKind.WithdrawConsent, "Mona Ali", phone, null, user.Id);
        using (ActFor(clinic))
        {
            await BookAsync(clinic, 10, phone, "Mona Ali");
        }

        await requests.CreateAsync(PersonalDataRequestKind.WithdrawConsent, "Mona Ali", phone, null, user.Id);
        (await ReadAsync()).Where(c => c.Name == "Mona Ali").ShouldAllBe(c => c.Withdrawn);
    }

    [Fact]
    public async Task A_Request_By_Phone_Should_Be_For_One_Person_Of_The_Family()
    {
        var clinic = await CreateOpenClinicAsync();
        var phone = NewPhone();
        using (ActFor(clinic))
        {
            await BookAsync(clinic, 11, phone, "Mona Ali");
            await BookAsync(clinic, 12, phone, "Omar Ali");
        }

        var requests = Resolve<PersonalDataRequestManager>();
        async Task<long> AskAsync(string name, PersonalDataRequestKind kind) =>
            (await requests.CreateAsync(kind, name, phone, null, null)).Id;
        var copy = await AskAsync("Mona Ali", PersonalDataRequestKind.Copy);
        (await AskAsync("mona  ali", PersonalDataRequestKind.Copy)).ShouldBe(copy);
        (await AskAsync("Omar Ali", PersonalDataRequestKind.Copy)).ShouldNotBe(copy);
        await Should.ThrowAsync<UserFriendlyException>(() => AskAsync("Nobody Ali", PersonalDataRequestKind.WithdrawConsent));

        // Pressed at the same time
        var same = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(
            () => AskAsync("Mona Ali", PersonalDataRequestKind.WithdrawConsent))));
        same.Distinct().ShouldHaveSingleItem();

        await requests.CloseAsync(same[0], "Done", 1);
        var withdrawn = await InClinicAsync(clinic, c => (
            from consent in c.PatientConsents
            join patient in c.Patients on consent.PatientId equals patient.Id
            where patient.Phone == phone && consent.WithdrawnAt != null
            select patient.FullName).Distinct().ToListAsync());
        withdrawn.ShouldBe(new[] { "Mona Ali" });
    }

    [Fact]
    public async Task An_Account_Should_Show_The_Bookings_Of_Its_Person_In_Every_Clinic()
    {
        var clinics = new[] { await CreateOpenClinicAsync(), await CreateOpenClinicAsync() };
        var phone = NewPhone();
        string first, brother;
        using (ActFor(clinics[0]))
        {
            first = await BookAsync(clinics[0], 11, phone, "Mona  ALI");
            brother = await BookAsync(clinics[0], 12, phone, "Omar Ali");
            await BookAsync(clinics[0], 13, NewPhone(), "Mona Ali");
        }

        var user = await RegisterAsync(phone);

        (await NumbersAsync(user, true)).ShouldBe(new[] { first });
        // Booked later, also by the reception of another clinic
        string second;
        using (ActFor(clinics[1]))
        {
            second = await BookAsync(clinics[1], 10, phone, "Mona Ali");
        }

        (await NumbersAsync(user, true)).ShouldBe(new[] { second, first });

        // Someone else with the same phone only by the number of their booking
        (await Accounts.OwnsAsync(user.Id, phone, brother)).ShouldBeFalse();
        (await Accounts.LinkAsync(user.Id, phone, brother.ToLowerInvariant())).ShouldBeTrue();
        (await Accounts.LinkAsync(user.Id, phone, brother)).ShouldBeTrue();
        (await Accounts.OwnsAsync(user.Id, phone, brother)).ShouldBeTrue();
        (await NumbersAsync(user, true)).ShouldBe(new[] { second, first, brother });

        using (ActFor(clinics[0]))
        {
            var id = await InClinicAsync(clinics[0], c => c.Appointments.Where(a => a.Number == first).Select(a => a.Id).SingleAsync());
            await Bookings.CancelByClinicAsync(id, false, "test");
        }

        (await NumbersAsync(user, true)).ShouldBe(new[] { second, brother });
        (await NumbersAsync(user, false)).ShouldBe(new[] { first });
        (await Resolve<PatientAccountBookings>().GetAsync(user.Id, true, 1, 1)).Items.Single().Number.ShouldBe(brother);
    }

    [Fact]
    public async Task Another_Phone_Should_Never_Reach_A_Booking()
    {
        var clinic = await CreateOpenClinicAsync();
        var phone = NewPhone();
        string number;
        using (ActFor(clinic))
        {
            number = await BookAsync(clinic, 10, phone, "Mona Ali");
        }

        var strangerPhone = NewPhone();
        var stranger = await RegisterAsync(strangerPhone);

        (await Accounts.LinkAsync(stranger.Id, strangerPhone, number)).ShouldBeFalse();
        (await Accounts.OwnsAsync(stranger.Id, strangerPhone, number)).ShouldBeFalse();
        (await NumbersAsync(stranger, true)).ShouldBeEmpty();
        // Nor by taking the name
        await Accounts.RenameAsync(stranger.Id, "Omar Ali");
        (await NumbersAsync(stranger, true)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_Phone_Should_Have_One_Account_Also_When_It_Registers_Twice_At_Once()
    {
        var phone = NewPhone();
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            try
            {
                return await RegisterAsync(phone);
            }
            catch (UserFriendlyException)
            {
                return null;
            }
        })));

        var user = results.Single(r => r != null);
        (user.UserType, user.TenantId, user.PhoneNumber).ShouldBe((UserType.Patient, (int?)null, phone));
        (await Accounts.GetStateAsync(phone)).ShouldBe(PatientAccountState.Active);
        await Should.ThrowAsync<UserFriendlyException>(() => RegisterAsync(phone));

        // Stopped by the platform: a code does not open it again
        await InUnitOfWorkAsync(async () =>
            (await (await ContextAsync()).Users.IgnoreQueryFilters().SingleAsync(u => u.Id == user.Id)).IsActive = false);
        (await Accounts.GetStateAsync(phone)).ShouldBe(PatientAccountState.Stopped);
        (await Accounts.FindActiveAsync(phone)).ShouldBeNull();
        await Should.ThrowAsync<UserFriendlyException>(() => RegisterAsync(phone));
    }

    [Theory]
    [InlineData("Mona Ali", "short", "test-1")]
    [InlineData("12", Password, "test-1")]
    [InlineData("Mona Ali", Password, null)]
    public async Task A_Refusal_Should_Leave_The_Code_Usable(string name, string password, string consent)
    {
        await CreateClinicAsync(); // Brings the languages, which the messages of refusals need
        var phone = NewPhone();
        var proof = await ProofAsync(phone, OtpPurpose.PatientPasswordReset);

        await Should.ThrowAsync<UserFriendlyException>(
            () => Accounts.RegisterAsync(proof, new PatientDetails(name, consent), password));
        (await Accounts.GetStateAsync(phone)).ShouldBe(PatientAccountState.None);

        await Accounts.RegisterAsync(proof, Mona, Password);
        await Should.ThrowAsync<UserFriendlyException>(() => Accounts.RegisterAsync(proof, Mona, Password));
    }

    [Fact]
    public async Task Only_Patients_Should_Be_Signed_In_And_Other_Accounts_Of_The_Phone_Stay_As_They_Are()
    {
        var phone = NewPhone();
        var doctor = await InUnitOfWorkAsync(() => Resolve<PhoneAccounts>().CreateAsync(
            UserType.Applicant, "doctor-" + Guid.NewGuid().ToString("N"), phone, "Ali", "Doctor-123"));
        var patient = await RegisterAsync(phone);
        (await Resolve<PasswordResetManager>().SetPasswordAsync(
            await ProofAsync(phone, OtpPurpose.PatientPasswordReset), LoginClient.Patient, "Patient-456")).ShouldBeTrue();

        var after = await ReadAsync(doctor.Id);
        (after.Password, after.SecurityStamp).ShouldBe((doctor.Password, doctor.SecurityStamp));
        (await FindSignedInAsync(after)).ShouldBeNull();
        (await FindSignedInAsync(patient)).ShouldBeNull(); // The password has changed
        patient = await ReadAsync(patient.Id);
        (await FindSignedInAsync(patient)).Id.ShouldBe(patient.Id);

        await InUnitOfWorkAsync(async () =>
            (await (await ContextAsync()).Users.IgnoreQueryFilters().SingleAsync(u => u.Id == patient.Id)).IsActive = false);
        (await FindSignedInAsync(patient)).ShouldBeNull();
    }

    [Theory]
    [InlineData("Mona")]
    [InlineData("Mohamed Mohamed")]
    [InlineData("Mona Ali Hassan")]
    public void A_Name_Should_Be_Shown_As_It_Was_Given(string name)
    {
        var user = new User();
        PhoneAccounts.SetName(user, name);

        PhoneAccounts.GetName(user).ShouldBe(name);
    }

    private Task<User> FindSignedInAsync(User user)
    {
        return Accounts.FindSignedInAsync(user.Id, SecretToken.Hash(user.SecurityStamp));
    }

    private Task<User> ReadAsync(long id)
    {
        return InUnitOfWorkAsync(async () =>
            await (await ContextAsync()).Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == id));
    }

    private async Task<User> RegisterAsync(string phone)
    {
        return await Accounts.RegisterAsync(await ProofAsync(phone, OtpPurpose.PatientPasswordReset), Mona, Password);
    }

    private Task<string> BookAsync(Clinic clinic, int hour, string phone, string name)
    {
        return Bookings.BookByClinicAsync(
            Guid.NewGuid(), Choice(clinic, hour), false, phone, Mona with { FullName = name }, ConsentChannel.Paper);
    }

    private async Task<List<string>> NumbersAsync(User user, bool isUpcoming)
    {
        var (total, items) = await Resolve<PatientAccountBookings>().GetAsync(user.Id, isUpcoming, 0, 10);
        total.ShouldBe(items.Count);

        return items.Select(i => i.Number).ToList();
    }
}
