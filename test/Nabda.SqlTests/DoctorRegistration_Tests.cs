using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.Localization;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Abp.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Captcha;
using Nabda.Data;
using Nabda.Doctors.Dto;
using Nabda.Sessions;
using Nabda.Sessions.Dto;
using Nabda.Doctors;
using Nabda.EntityFrameworkCore;
using Nabda.Otp;
using Nabda.Specialties;
using Shouldly;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.SqlTests;

public class DoctorRegistration_Tests : NabdaSqlTestBase, IAsyncLifetime
{
    private const string Password = "Test-only-Passw0rd";

    private static int _phone;

    // A phone of its own for every test: the tests share one database.
    private readonly string _phoneNumber = "+2015" + Interlocked.Increment(ref _phone).ToString("D8");
    private int _specialtyId;

    public DoctorRegistration_Tests(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    private string UserName => DoctorRegistrationManager.GetUserName(_phoneNumber);

    public async Task InitializeAsync()
    {
        var name = Guid.NewGuid().ToString("N");
        _specialtyId = await InUnitOfWorkAsync(() => Resolve<IRepository<Specialty>>().InsertAndGetIdAsync(
            new Specialty { NameAr = name, NameEn = name, NormalizedName = name }));

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();

            // The test database is not seeded, and localization needs a language.
            if (!await context.Languages.AnyAsync(l => l.TenantId == null))
            {
                context.Languages.Add(new ApplicationLanguage(null, "en", "English"));
                context.Languages.Add(new ApplicationLanguage(null, "ar", "Arabic"));
                await context.SaveChangesAsync();
            }
        });
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Registering_Should_Create_An_Account_A_Doctor_And_A_Draft_Application()
    {
        var proof = await ProofAsync();

        var user = await RegisterAsync(proof, fullName: "  أحمد   علي حسن ");

        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var saved = await context.Users.Include(u => u.Roles).SingleAsync(u => u.Id == user.Id);
            saved.TenantId.ShouldBeNull();
            saved.UserType.ShouldBe(UserType.Applicant);
            saved.UserName.ShouldBe("d." + _phoneNumber.Substring(1));
            saved.PhoneNumber.ShouldBe(_phoneNumber);
            saved.IsPhoneNumberConfirmed.ShouldBeTrue();
            saved.IsActive.ShouldBeTrue();
            saved.IsLockoutEnabled.ShouldBeTrue();
            saved.EmailAddress.ShouldEndWith("@accounts.nabda.invalid");
            saved.Roles.ShouldBeEmpty();
            (await Resolve<UserManager>().CheckPasswordAsync(saved, Password)).ShouldBeTrue();

            var doctor = await context.Doctors.SingleAsync(d => d.UserId == user.Id);
            doctor.Slug.ShouldMatch("^dr-[a-z0-9]{8}$");
            doctor.FullName.ShouldBe("أحمد   علي حسن");
            doctor.SpecialtyId.ShouldBe(_specialtyId);
            doctor.ContactEmail.ShouldBe("doctor@example.com");
            doctor.TenantId.ShouldBeNull();

            var application = await context.DoctorApplications.SingleAsync(a => a.DoctorId == doctor.Id);
            application.Status.ShouldBe(ApplicationStatus.Draft);
            application.TenantId.ShouldBeNull();

            (await Resolve<DoctorIdLookup>().FindAsync(saved)).ShouldBe(doctor.Id);
            (await Resolve<DoctorIdLookup>().FindAsync(new User { Id = long.MaxValue })).ShouldBeNull();
        });
    }

    [Fact]
    public async Task A_Registered_Phone_Should_Be_Refused_Also_After_Deletion_And_Nothing_Changed()
    {
        var user = await RegisterAsync(await ProofAsync());

        await ShouldBeRefusedAsync(await ProofAsync(), "DoctorAlreadyRegistered");

        await InUnitOfWorkAsync(() => Resolve<IRepository<User, long>>().DeleteAsync(user.Id));
        var proof = await ProofAsync();
        await ShouldBeRefusedAsync(proof, "DoctorAlreadyRegistered");

        // The refusal rolled back the whole transaction, the use of the proof included.
        (await IsConsumedAsync(proof)).ShouldBeFalse();
        (await CountAccountsAsync()).ShouldBe(1);
    }

    [Theory]
    [InlineData(UserType.Doctor, true)]
    [InlineData(UserType.Receptionist, false)]
    public async Task A_Phone_In_A_Clinic_Should_Be_Refused_Only_For_Its_Doctor(UserType type, bool refused)
    {
        await InUnitOfWorkAsync(() =>
        {
            var user = NewHostUser("c" + _phoneNumber.Substring(1), type);
            user.TenantId = 987654;
            user.PhoneNumber = _phoneNumber;
            return Resolve<IRepository<User, long>>().InsertAndGetIdAsync(user);
        });

        var proof = await ProofAsync();
        if (refused)
        {
            await ShouldBeRefusedAsync(proof, "DoctorAlreadyRegistered");
        }
        else
        {
            (await RegisterAsync(proof)).TenantId.ShouldBeNull();
        }
    }

    [Fact]
    public async Task A_Patient_Should_Be_Able_To_Register_As_A_Doctor()
    {
        var patientName = "p." + _phoneNumber.Substring(1);
        var patientId = await InUnitOfWorkAsync(() => Resolve<IRepository<User, long>>().InsertAndGetIdAsync(
            NewHostUser(patientName, UserType.Patient)));

        var user = await RegisterAsync(await ProofAsync());

        user.Id.ShouldNotBe(patientId);
        await InUnitOfWorkAsync(async () =>
        {
            var patient = await Resolve<IRepository<User, long>>().GetAsync(patientId);
            patient.UserType.ShouldBe(UserType.Patient);
            patient.Password.ShouldBe("not-used");
            patient.LastModificationTime.ShouldBeNull();
        });
    }

    [Fact]
    public async Task A_Proof_Should_Register_Only_Once()
    {
        var proof = await ProofAsync();
        await RegisterAsync(proof);

        await ShouldBeRefusedAsync(proof, "RegistrationProofNotAccepted");
        await ShouldBeRefusedAsync(new string('A', 64), "RegistrationProofNotAccepted");
        await ShouldBeRefusedAsync(await ProofAsync(purpose: OtpPurpose.PasswordReset), "RegistrationProofNotAccepted");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Parallel_Requests_Should_Create_One_Account(int proofCount)
    {
        var proofs = new string[proofCount];
        for (var i = 0; i < proofCount; i++)
        {
            proofs[i] = await ProofAsync();
        }

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(async () =>
        {
            try
            {
                await RegisterAsync(proofs[i % proofCount]);
                return null;
            }
            catch (UserFriendlyException exception)
            {
                return exception.Message;
            }
        })));

        outcomes.Count(message => message == null).ShouldBe(1);
        outcomes.Where(message => message != null)
            .ShouldAllBe(message => message == Text("DoctorAlreadyRegistered") || message == Text("RegistrationProofNotAccepted"));
        (await CountAccountsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task A_Failure_After_The_Proof_Is_Used_Should_Restore_It()
    {
        // Someone else holds the placeholder address, so creating the account fails.
        var blocker = NewHostUser("blocker" + Guid.NewGuid().ToString("N"), UserType.PlatformStaff);
        blocker.EmailAddress = UserName + "@accounts.nabda.invalid";
        blocker.NormalizedEmailAddress = blocker.EmailAddress.ToUpperInvariant();
        await InUnitOfWorkAsync(() => Resolve<IRepository<User, long>>().InsertAndGetIdAsync(blocker));
        var proof = await ProofAsync();

        await Should.ThrowAsync<UserFriendlyException>(() => RegisterAsync(proof));
        (await IsConsumedAsync(proof)).ShouldBeFalse();
        (await CountAccountsAsync()).ShouldBe(0);

        await InUnitOfWorkAsync(() => Resolve<IRepository<User, long>>().HardDeleteAsync(blocker));
        await RegisterAsync(proof);
        (await IsConsumedAsync(proof)).ShouldBeTrue();
    }

    [Fact]
    public async Task Bad_Input_Should_Be_Refused_Before_The_Proof_Is_Used()
    {
        var proof = await ProofAsync();

        await Should.ThrowAsync<UserFriendlyException>(() => RegisterAsync(proof, password: "short"));
        await Should.ThrowAsync<UserFriendlyException>(() => RegisterAsync(proof, fullName: "  "));
        // One character that normalizes to eighteen.
        await Should.ThrowAsync<UserFriendlyException>(() => RegisterAsync(proof, fullName: new string('\uFDFA', 20)));
        await Should.ThrowAsync<UserFriendlyException>(() => RegisterAsync(proof, specialtyId: int.MaxValue));
        await InUnitOfWorkAsync(async () =>
            (await Resolve<IRepository<Specialty>>().GetAsync(_specialtyId)).IsActive = false);
        await ShouldBeRefusedAsync(proof, "SpecialtyNotAvailable");

        (await IsConsumedAsync(proof)).ShouldBeFalse();
        (await CountAccountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Database_Should_Allow_One_Host_Account_Per_User_Name()
    {
        var users = Resolve<IRepository<User, long>>();
        var first = NewHostUser(UserName, UserType.Applicant);
        await InUnitOfWorkAsync(() => users.InsertAndGetIdAsync(first));

        var second = NewHostUser(UserName, UserType.Applicant);
        second.NormalizedEmailAddress += ".2";
        await Should.ThrowAsync<DbUpdateException>(() => InUnitOfWorkAsync(() => users.InsertAndGetIdAsync(second)));

        // A deleted account does not count: the manager refuses its phone itself.
        await InUnitOfWorkAsync(() => users.DeleteAsync(first.Id));
        await InUnitOfWorkAsync(() => users.InsertAndGetIdAsync(second));
    }

    [Fact]
    public async Task A_Failed_Session_Should_Leave_The_Doctor_Registered()
    {
        var service = new DoctorRegistrationAppService(
            Resolve<OtpManager>(), Resolve<DoctorRegistrationManager>(), Resolve<ICaptchaVerifier>(), new FailingIssuer());

        var output = await service.RegisterAsync(new RegisterDoctorInput
        {
            Proof = await ProofAsync(), FullName = "Mona Adel", Password = Password, SpecialtyId = _specialtyId
        });

        output.Session.ShouldBeNull();
        (await CountAccountsAsync()).ShouldBe(1);
    }

    [Fact]
    public void The_Login_Should_Find_The_Doctor_Profile()
    {
        Resolve<IDoctorIdLookup>().ShouldBeAssignableTo<DoctorIdLookup>();
    }

    private Task<User> RegisterAsync(
        string proof, string fullName = "Mona Adel", string password = Password, int? specialtyId = null)
    {
        return Resolve<DoctorRegistrationManager>().RegisterAsync(
            proof, fullName, password, specialtyId ?? _specialtyId, "doctor@example.com");
    }

    private async Task ShouldBeRefusedAsync(string proof, string textName)
    {
        var exception = await Should.ThrowAsync<UserFriendlyException>(() => RegisterAsync(proof));
        exception.Message.ShouldBe(Text(textName));
    }

    private string Text(string name)
    {
        return Resolve<ILocalizationManager>().GetString(NabdaConsts.LocalizationSourceName, name);
    }

    /// <summary>A verified code, as VerifyOtp leaves it.</summary>
    private async Task<string> ProofAsync(OtpPurpose purpose = OtpPurpose.DoctorRegistration)
    {
        var proof = RandomNumberGenerator.GetBytes(32);
        await InUnitOfWorkAsync(() => Resolve<IOtpCodeRepository>().InsertAsync(new OtpCode
        {
            PublicId = Guid.NewGuid(),
            Phone = _phoneNumber,
            Purpose = purpose,
            CodeHash = new byte[OtpCode.HashLength],
            CreationTime = Clock.Now,
            ExpiresAt = Clock.Now.AddMinutes(5),
            VerifiedAt = Clock.Now,
            ProofHash = SHA256.HashData(proof),
            ProofExpiresAt = Clock.Now.AddMinutes(15)
        }));

        return Convert.ToHexString(proof);
    }

    private Task<bool> IsConsumedAsync(string proof)
    {
        var hash = SHA256.HashData(Convert.FromHexString(proof));
        return InUnitOfWorkAsync(async () =>
            (await (await ContextAsync()).OtpCodes.SingleAsync(c => c.ProofHash == hash)).ConsumedAt != null);
    }

    /// <summary>Doctor profiles of this phone's accounts, deleted ones included.</summary>
    private Task<int> CountAccountsAsync()
    {
        var userName = UserName.ToUpperInvariant();
        return InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var ids = await context.Users.IgnoreQueryFilters()
                .Where(u => u.NormalizedUserName == userName).Select(u => u.Id).ToListAsync();

            return await context.Doctors.CountAsync(d => ids.Contains(d.UserId));
        });
    }

    private class FailingIssuer : IPortalSessionIssuer
    {
        public Task<PortalSessionDto> IssueAsync(User user)
        {
            throw new InvalidOperationException("Test");
        }
    }

    private static User NewHostUser(string userName, UserType type)
    {
        return new User
        {
            UserType = type,
            UserName = userName,
            NormalizedUserName = userName.ToUpperInvariant(),
            Name = "Test",
            Surname = "User",
            EmailAddress = userName + "@test.invalid",
            NormalizedEmailAddress = (userName + "@test.invalid").ToUpperInvariant(),
            Password = "not-used"
        };
    }

    private Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }
}
