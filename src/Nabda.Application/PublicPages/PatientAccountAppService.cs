using Abp;
using Abp.Application.Services;
using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Uow;
using Abp.UI;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Notifications;
using Nabda.Otp;
using Nabda.Patients;
using Nabda.Privacy;
using Nabda.PublicPages.Dto;
using Nabda.PublicPages.Guests;
using Nabda.Validation;
using System;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>For the Razor pages only: it is not an API. A code is never sent in a unit of work, so it has none.</summary>
[RemoteService(false)]
[AbpAllowAnonymous]
[DisableAuditing]
[UnitOfWork(IsDisabled = true)]
public class PatientAccountAppService : NabdaAppServiceBase, IPatientAccountAppService
{
    private static readonly OtpPurpose Purpose = PasswordResetManager.GetPurpose(LoginClient.Patient);

    private readonly PatientAccountManager _accounts;
    private readonly PatientAccountBookings _bookings;
    private readonly PasswordResetManager _passwords;
    private readonly GuestCodes _codes;
    private readonly OtpManager _otp;
    private readonly PersonalDataRequestManager _requests;
    private readonly UserNotices _notices;
    private readonly NoticeReader _noticeReader;

    public PatientAccountAppService(
        PatientAccountManager accounts,
        PatientAccountBookings bookings,
        PasswordResetManager passwords,
        GuestCodes codes,
        OtpManager otp,
        PersonalDataRequestManager requests,
        UserNotices notices,
        NoticeReader noticeReader)
    {
        _accounts = accounts;
        _bookings = bookings;
        _passwords = passwords;
        _codes = codes;
        _otp = otp;
        _requests = requests;
        _notices = notices;
        _noticeReader = noticeReader;
    }

    public async Task<GuestCodeDto> SendCodeAsync(string phone, Guid formKey, bool again = false)
    {
        // A waiting code is found by the normalized number
        if (!PhoneNumbers.TryNormalize(phone, out var normalized))
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        var operation = GuestCodes.OperationOf("account", formKey);

        return again
            ? await _codes.SendAgainAsync(normalized, Purpose, operation, null)
            : await _codes.SendAsync(normalized, Purpose, operation, null);
    }

    public async Task<GuestCodeDto> SendBySmsAsync(Guid reference, string phone)
    {
        return await _codes.SendBySmsAsync(reference, phone, Purpose, null);
    }

    public Task<string> VerifyAsync(Guid reference, string phone, string code)
    {
        return _otp.VerifyAsync(reference, phone, Purpose, code);
    }

    public async Task<PatientAccountState> GetStateAsync(string phone)
    {
        return PhoneNumbers.TryNormalize(phone, out var normalized)
            ? await _accounts.GetStateAsync(normalized)
            : PatientAccountState.None;
    }

    public async Task<PatientAccountDto> RegisterAsync(RegisterPatientDto input)
    {
        return ToDto(await _accounts.RegisterAsync(
            input.Proof, new PatientDetails(input.FullName, input.ConsentVersion), input.Password));
    }

    public Task<bool> SetPasswordAsync(string proof, string password)
    {
        return _passwords.SetPasswordAsync(proof, LoginClient.Patient, password);
    }

    public async Task<PatientAccountDto> FindByPhoneAsync(string phone)
    {
        return PhoneNumbers.TryNormalize(phone, out var normalized)
            ? ToDto(await _accounts.FindActiveAsync(normalized))
            : null;
    }

    public async Task<PatientAccountDto> FindSignedInAsync(long userId, string stampHash)
    {
        return ToDto(await _accounts.FindSignedInAsync(userId, stampHash));
    }

    public Task RenameAsync(PatientAccountDto account, string fullName)
    {
        return _accounts.RenameAsync(account.UserId, fullName);
    }

    public Task AskAboutDataAsync(PatientAccountDto account, PersonalDataRequestKind kind, string details)
    {
        if (details?.Trim().Length > PersonalDataRequest.MaxDetailsLength)
        {
            throw new UserFriendlyException(L("PublicTooLong", PersonalDataRequest.MaxDetailsLength));
        }

        return _requests.CreateAsync(kind, account.FullName, account.Phone, details, account.UserId);
    }

    public async Task<AccountBookingsDto> GetBookingsAsync(PatientAccountDto account, bool isUpcoming, int page)
    {
        var (total, items) = await _bookings.GetAsync(
            account.UserId, isUpcoming, (page - 1) * AccountBookingsDto.PageSize, AccountBookingsDto.PageSize);

        return new AccountBookingsDto { Page = page, TotalCount = total, Items = items };
    }

    public async Task<AccountNoticesDto> GetNoticesAsync(PatientAccountDto account, int page)
    {
        var notices = await _noticeReader.GetAsync(
            Identify(account), true, (page - 1) * AccountNoticesDto.PageSize, AccountNoticesDto.PageSize);

        return new AccountNoticesDto { Page = page, TotalCount = notices.TotalCount, Items = notices.Items };
    }

    public Task<int> CountUnreadNoticesAsync(PatientAccountDto account)
    {
        return _notices.CountUnreadAsync(Identify(account), true);
    }

    public Task MarkNoticesReadAsync(PatientAccountDto account, Guid? id)
    {
        return _notices.MarkReadAsync(Identify(account), id);
    }

    public Task<bool> LinkAsync(PatientAccountDto account, string number)
    {
        return _accounts.LinkAsync(account.UserId, account.Phone, number);
    }

    public Task<bool> OwnsAsync(PatientAccountDto account, string number)
    {
        return _accounts.OwnsAsync(account.UserId, account.Phone, number);
    }

    private static UserIdentifier Identify(PatientAccountDto account)
    {
        return new UserIdentifier(null, account.UserId);
    }

    private static PatientAccountDto ToDto(User user)
    {
        return user == null ? null : new PatientAccountDto
        {
            UserId = user.Id,
            StampHash = SecretToken.Hash(user.SecurityStamp),
            FullName = PhoneAccounts.GetName(user),
            Phone = user.PhoneNumber
        };
    }
}
