using Abp.Application.Services;
using Nabda.Patients;
using Nabda.Privacy;
using Nabda.PublicPages.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>
/// The optional account of a patient. A new account and a forgotten password take the same way: a code to the phone, then
/// the password. Only someone with the code learns whether the phone has an account. A refusal is a
/// <see cref="Abp.UI.UserFriendlyException"/> with a text for the patient.
/// </summary>
public interface IPatientAccountAppService : IApplicationService
{
    /// <param name="formKey">
    /// Made for the form. The same form sent twice gets the same code, and nobody else gets its reference.
    /// </param>
    Task<GuestCodeDto> SendCodeAsync(string phone, Guid formKey, bool again = false);

    Task<GuestCodeDto> SendBySmsAsync(Guid reference, string phone);

    /// <returns>The proof for one of the next steps, or null if the code is wrong or too old.</returns>
    Task<string> VerifyAsync(Guid reference, string phone, string code);

    /// <summary>For someone who has proven the phone.</summary>
    Task<PatientAccountState> GetStateAsync(string phone);

    Task<PatientAccountDto> RegisterAsync(RegisterPatientDto input);

    /// <returns>False if the proof is too old or was used.</returns>
    Task<bool> SetPasswordAsync(string proof, string password);

    /// <summary>For a caller that has checked the code of this phone.</summary>
    /// <returns>Null if there is no active account.</returns>
    Task<PatientAccountDto> FindByPhoneAsync(string phone);

    /// <returns>Null if the browser has to sign in again.</returns>
    Task<PatientAccountDto> FindSignedInAsync(long userId, string stampHash);

    Task RenameAsync(PatientAccountDto account, string fullName);

    /// <summary>A request about their own data, for the employees who answer it.</summary>
    Task AskAboutDataAsync(PatientAccountDto account, PersonalDataRequestKind kind, string details);

    Task<AccountBookingsDto> GetBookingsAsync(PatientAccountDto account, bool isUpcoming, int page);

    Task<AccountNoticesDto> GetNoticesAsync(PatientAccountDto account, int page);

    /// <returns>No more than <see cref="Nabda.Notifications.UserNotices.MaxCounted"/>.</returns>
    Task<int> CountUnreadNoticesAsync(PatientAccountDto account);

    /// <param name="id">Null for all of them.</param>
    Task MarkNoticesReadAsync(PatientAccountDto account, Guid? id);

    /// <summary>Adds the person of a booking to the account, if it is of the account's phone.</summary>
    /// <returns>False if there is no such booking.</returns>
    Task<bool> LinkAsync(PatientAccountDto account, string number);

    /// <returns>Whether the booking is one of the account.</returns>
    Task<bool> OwnsAsync(PatientAccountDto account, string number);
}
