using Abp.Domain.Repositories;
using Abp.Domain.Services;
using Abp.Domain.Uow;
using Abp.Timing;
using Abp.UI;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Locking;
using Nabda.Otp;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Patients;

public enum PatientAccountState
{
    None,
    Active,

    /// <summary>Stopped by the platform or deleted. Its phone cannot get another one.</summary>
    Stopped
}

/// <summary>
/// The optional accounts of patients, one for a phone number. An account shows the bookings of the
/// <see cref="Patient"/>s that are linked to it. A family can share one phone, so the phone alone links nobody: it also
/// takes the same name, or the number of a booking.
/// </summary>
public class PatientAccountManager : DomainService
{
    private readonly PhoneAccounts _accounts;
    private readonly UserManager _userManager;
    private readonly OtpManager _otp;
    private readonly LoginAccountChecker _checker;
    private readonly IAppLock _appLock;
    private readonly PatientManager _patientManager;
    private readonly PhoneBookings _phoneBookings;
    private readonly IRepository<User, long> _users;
    private readonly IRepository<Patient, long> _patients;

    public PatientAccountManager(
        PhoneAccounts accounts,
        UserManager userManager,
        OtpManager otp,
        LoginAccountChecker checker,
        IAppLock appLock,
        PatientManager patientManager,
        PhoneBookings phoneBookings,
        IRepository<User, long> users,
        IRepository<Patient, long> patients)
    {
        _accounts = accounts;
        _userManager = userManager;
        _otp = otp;
        _checker = checker;
        _appLock = appLock;
        _patientManager = patientManager;
        _phoneBookings = phoneBookings;
        _users = users;
        _patients = patients;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>Tell it only to someone who has proven the phone.</summary>
    /// <param name="phone">Normalized.</param>
    [UnitOfWork]
    public virtual async Task<PatientAccountState> GetStateAsync(string phone)
    {
        using (CurrentUnitOfWork.DisableFilter(AbpDataFilters.SoftDelete))
        {
            var user = await FindAsync(phone);

            return user == null ? PatientAccountState.None
                : user.IsActive && !user.IsDeleted ? PatientAccountState.Active
                : PatientAccountState.Stopped;
        }
    }

    /// <summary>
    /// Makes the account of the proven phone, and links what was booked with this phone and name before. A refusal rolls
    /// everything back, and the proof stays usable.
    /// </summary>
    /// <param name="proof">From <see cref="OtpManager.VerifyAsync"/>, as for a forgotten password.</param>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<User> RegisterAsync(string proof, PatientDetails details, string password)
    {
        var name = _patientManager.CleanName(details.FullName);
        await _accounts.CheckPasswordAsync(password);

        // The phone comes from the proof, never from the request
        var phone = await _otp.ConsumeAsync(proof, PasswordResetManager.GetPurpose(LoginClient.Patient))
            ?? throw new UserFriendlyException(L("PatientProofNotAccepted"));

        await _appLock.AcquireAsync(AppLockNames.PatientPhone(phone), BookingTransaction.LockTimeout);
        if (await GetStateAsync(phone) != PatientAccountState.None)
        {
            throw new UserFriendlyException(L("PatientAlreadyRegistered"));
        }

        var user = await _accounts.CreateAsync(
            UserType.Patient, PasswordLoginManager.GetPatientUserName(phone), phone, name, password);
        var patient = await _patientManager.AgreeAsync(Clock.Now, phone, details, ConsentChannel.Code);
        patient.UserId = user.Id;

        return user;
    }

    /// <summary>
    /// Shows the bookings of the person that this appointment is for in the account, if it is of the account's phone.
    /// Doing it again changes nothing.
    /// </summary>
    /// <returns>False if there is no such appointment.</returns>
    [UnitOfWork(isTransactional: true)]
    public virtual async Task<bool> LinkAsync(long userId, string phone, string number)
    {
        var found = await _phoneBookings.FindAsync(number, phone);
        if (found == null)
        {
            return false;
        }

        var patient = await _patients.GetAsync(found.Value.PatientId);
        patient.UserId ??= userId;

        return patient.UserId == userId;
    }

    /// <summary>
    /// Changes how the site greets them and what it fills in. It links no bookings: that takes more than a name.
    /// </summary>
    [UnitOfWork]
    public virtual async Task RenameAsync(long userId, string fullName)
    {
        PhoneAccounts.SetName(await _users.GetAsync(userId), _patientManager.CleanName(fullName));
    }

    /// <returns>Whether the appointment is for a person of this account.</returns>
    [UnitOfWork]
    public virtual async Task<bool> OwnsAsync(long userId, string phone, string number)
    {
        var found = await _phoneBookings.FindAsync(number, phone);

        return found != null && (await _patients.GetAsync(found.Value.PatientId)).UserId == userId;
    }

    /// <summary>The active account of a phone, or null.</summary>
    /// <param name="phone">Normalized.</param>
    [UnitOfWork]
    public virtual async Task<User> FindActiveAsync(string phone)
    {
        var user = await FindAsync(phone);

        return user?.IsActive == true ? user : null;
    }

    /// <summary>Whose signed-in browser this is, or null if the account was stopped or its password has changed since.</summary>
    [UnitOfWork]
    public virtual async Task<User> FindSignedInAsync(long userId, string securityStampHash)
    {
        var user = (await _checker.CheckAsync(userId, null, securityStampHash)).User;

        return user?.UserType == UserType.Patient ? user : null;
    }

    private async Task<User> FindAsync(string phone)
    {
        return await (await _users.GetAllAsync()).AsNoTracking().FirstOrDefaultAsync(
            PasswordLoginManager.PatientAccounts(
                _userManager.NormalizeName(PasswordLoginManager.GetPatientUserName(phone))));
    }
}
