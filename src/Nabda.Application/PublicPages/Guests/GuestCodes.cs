using Abp.Domain.Services;
using Abp.UI;
using Nabda.Otp;
using Nabda.PublicPages.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.PublicPages.Guests;

/// <summary>The codes that visitors enter on the public pages. What went wrong is thrown as a text for them.</summary>
public class GuestCodes : DomainService
{
    private readonly OtpManager _otp;

    public GuestCodes(OtpManager otp)
    {
        _otp = otp;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    /// <summary>
    /// An operation of one form. Without the key, anyone who enters the phone of someone else would get the reference of
    /// the waiting code, and could use up its attempts.
    /// </summary>
    public static string OperationOf(string name, Guid formKey)
    {
        return $"{name}:{(formKey == Guid.Empty ? Guid.NewGuid() : formKey):N}";
    }

    /// <param name="operation">
    /// What the code is for. If a form was sent twice, its second request gets the code of the first, so no other
    /// visitor may know it.
    /// </param>
    /// <param name="tenantId">The clinic that the message is for, or null for the platform.</param>
    /// <exception cref="UserFriendlyException">No code is on its way.</exception>
    public async Task<GuestCodeDto> SendAsync(string phone, OtpPurpose purpose, string operation, int? tenantId)
    {
        var result = await RequestAsync(phone, purpose, operation, tenantId);
        if (result.Status == OtpRequestStatus.LimitReached)
        {
            var waiting = await _otp.FindWaitingAsync(phone, purpose, operation);
            if (waiting != null)
            {
                return new GuestCodeDto { Reference = waiting.Value };
            }
        }

        return ToDto(result);
    }

    /// <exception cref="UserFriendlyException">No other code is on its way. The last one may still work.</exception>
    public async Task<GuestCodeDto> SendAgainAsync(string phone, OtpPurpose purpose, string operation, int? tenantId)
    {
        return ToDto(await RequestAsync(phone, purpose, operation, tenantId));
    }

    private async Task<OtpRequestResult> RequestAsync(string phone, OtpPurpose purpose, string operation, int? tenantId)
    {
        try
        {
            return await _otp.RequestAsync(phone, purpose, operation, tenantId);
        }
        catch (TimeoutException)
        {
            // Too many visitors ask for a code at once
            throw new UserFriendlyException(L("PublicCodeNotSent"));
        }
    }

    /// <summary>The same code, by SMS.</summary>
    public async Task<GuestCodeDto> SendBySmsAsync(Guid reference, string phone, OtpPurpose purpose, int? tenantId)
    {
        return ToDto(await _otp.SendBySmsAsync(reference, phone, purpose, tenantId));
    }

    private GuestCodeDto ToDto(OtpRequestResult result)
    {
        switch (result.Status)
        {
            case OtpRequestStatus.Sent:
                return new GuestCodeDto { Reference = result.Reference.Value, CanSendBySms = result.CanSendBySms };
            case OtpRequestStatus.InvalidPhone:
                throw new UserFriendlyException(L("InvalidPhoneNumber"));
            case OtpRequestStatus.LimitReached when result.ResendAfterSeconds <= 120:
                throw new UserFriendlyException(L("PublicCodeWaitSeconds", result.ResendAfterSeconds));
            case OtpRequestStatus.LimitReached:
                throw new UserFriendlyException(L("OtpLimitReached"));
            default:
                throw new UserFriendlyException(L("PublicCodeNotSent"));
        }
    }
}
