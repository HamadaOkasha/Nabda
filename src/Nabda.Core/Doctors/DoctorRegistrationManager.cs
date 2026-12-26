using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.IdentityFramework;
using Abp.Authorization.Users;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Locking;
using Nabda.Otp;
using Nabda.Specialties;
using Nabda.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Transactions;

namespace Nabda.Doctors;

/// <summary>
/// Creates a doctor's account, profile and Draft application. No tenant is created.
/// </summary>
public class DoctorRegistrationManager : DomainService
{
    private const string SlugCharacters = "abcdefghijklmnopqrstuvwxyz0123456789";

    private readonly UserManager _userManager;
    private readonly OtpManager _otpManager;
    private readonly IAppLock _appLock;
    private readonly IRepository<User, long> _users;
    private readonly IRepository<Specialty> _specialties;
    private readonly IRepository<Doctor> _doctors;
    private readonly IRepository<DoctorApplication> _applications;

    public DoctorRegistrationManager(
        UserManager userManager,
        OtpManager otpManager,
        IAppLock appLock,
        IRepository<User, long> users,
        IRepository<Specialty> specialties,
        IRepository<Doctor> doctors,
        IRepository<DoctorApplication> applications)
    {
        _userManager = userManager;
        _otpManager = otpManager;
        _appLock = appLock;
        _users = users;
        _specialties = specialties;
        _doctors = doctors;
        _applications = applications;

        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>The user name of an applicant's account. A patient with the same phone has another one.</summary>
    /// <param name="normalizedPhone">A number from <see cref="Validation.PhoneNumbers.TryNormalize"/>.</param>
    public static string GetUserName(string normalizedPhone) => "d." + normalizedPhone.TrimStart('+');

    /// <summary>
    /// Registers the phone of the proof. It commits its own transaction, so that the caller can sign the doctor
    /// in afterwards. A refusal rolls everything back, and the proof stays usable.
    /// </summary>
    /// <param name="proof">From <see cref="OtpManager.VerifyAsync"/> for doctor registration.</param>
    public async Task<User> RegisterAsync(
        string proof, string fullName, string password, int specialtyId, string contactEmail)
    {
        fullName = (fullName ?? "").Trim();
        var normalizedName = ArabicText.Normalize(fullName);
        if (normalizedName.Length == 0)
        {
            throw new UserFriendlyException(L("NameRequired"));
        }

        // Normalizing expands some characters, so a name that fits can give a normalized one that does not.
        if (fullName.Length > Doctor.MaxNameLength || normalizedName.Length > Doctor.MaxNameLength)
        {
            throw new UserFriendlyException(L("NameTooLong", Doctor.MaxNameLength));
        }

        await CheckPasswordAsync(password);

        using var unitOfWork = UnitOfWorkManager.Begin(new UnitOfWorkOptions
        {
            Scope = TransactionScopeOption.RequiresNew,
            IsTransactional = true,
            IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted
        });

        User user;

        // Applicants and their profiles belong to no tenant.
        using (UnitOfWorkManager.Current.SetTenantId(null))
        {
            if (!await _specialties.GetAll().AnyAsync(s => s.Id == specialtyId && s.IsActive))
            {
                throw new UserFriendlyException(L("SpecialtyNotAvailable"));
            }

            // The phone comes from the proof, never from the request.
            var phone = await _otpManager.ConsumeAsync(proof, OtpPurpose.DoctorRegistration)
                ?? throw new UserFriendlyException(L("RegistrationProofNotAccepted"));

            await _appLock.AcquireAsync("DoctorRegistration:" + phone);
            await CheckNotRegisteredAsync(phone);

            user = await CreateUserAsync(phone, fullName, password);

            var doctor = new Doctor
            {
                UserId = user.Id,
                Slug = "dr-" + RandomNumberGenerator.GetString(SlugCharacters, 8),
                FullName = fullName,
                NormalizedName = normalizedName,
                SpecialtyId = specialtyId,
                ContactEmail = string.IsNullOrWhiteSpace(contactEmail) ? null : contactEmail.Trim()
            };
            await _doctors.InsertAndGetIdAsync(doctor);
            await _applications.InsertAsync(new DoctorApplication { DoctorId = doctor.Id });

            await unitOfWork.CompleteAsync();
        }

        return user;
    }

    private async Task CheckPasswordAsync(string password)
    {
        await _userManager.InitializeOptionsAsync(null);

        foreach (var validator in _userManager.PasswordValidators)
        {
            var result = await validator.ValidateAsync(_userManager, new User(), password ?? "");
            result.CheckErrors(LocalizationManager);
        }
    }

    private async Task CheckNotRegisteredAsync(string phone)
    {
        var userName = _userManager.NormalizeName(GetUserName(phone));

        // A deleted account keeps its phone: registering again must not give the name to a new one.
        using (UnitOfWorkManager.Current.DisableFilter(AbpDataFilters.SoftDelete))
        {
            if (await _users.GetAll().AnyAsync(u => u.TenantId == null && u.NormalizedUserName == userName))
            {
                throw new UserFriendlyException(L("DoctorAlreadyRegistered"));
            }
        }
    }

    private async Task<User> CreateUserAsync(string phone, string fullName, string password)
    {
        var userName = GetUserName(phone);
        var names = fullName.Split(' ', 2, System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);

        var user = new User
        {
            UserType = UserType.Applicant,
            UserName = userName,
            Name = Limit(names[0], AbpUserBase.MaxNameLength),
            Surname = Limit(names[names.Length - 1], AbpUserBase.MaxSurnameLength),
            PhoneNumber = phone,
            IsPhoneNumberConfirmed = true,
            // ABP needs a unique address. The doctor's real one is on the profile.
            EmailAddress = userName + "@accounts.nabda.invalid",
            Roles = new List<UserRole>()
        };
        user.SetNormalizedNames();

        (await _userManager.CreateAsync(user, password)).CheckErrors(LocalizationManager);
        await UnitOfWorkManager.Current.SaveChangesAsync(); // Gives the ID

        return user;
    }

    private static string Limit(string value, int length)
    {
        return value.Length > length ? value.Substring(0, length) : value;
    }
}
