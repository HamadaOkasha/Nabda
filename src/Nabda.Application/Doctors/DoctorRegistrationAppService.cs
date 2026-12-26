using Abp.Auditing;
using Abp.Authorization;
using Abp.Domain.Uow;
using Abp.UI;
using Nabda.Captcha;
using Nabda.Doctors.Dto;
using Nabda.Otp;
using System.Threading.Tasks;

namespace Nabda.Doctors;

/// <summary>
/// Registration of a doctor: send a code to the phone, exchange the code for a proof, register with the proof.
/// Only the last step says whether the phone is registered.
/// </summary>
/// <remarks>Nothing is audited: the inputs are phones, codes, proofs and passwords.</remarks>
[AbpAllowAnonymous]
[DisableAuditing]
public class DoctorRegistrationAppService : NabdaAppServiceBase, IDoctorRegistrationAppService
{
    private readonly OtpManager _otpManager;
    private readonly DoctorRegistrationManager _registrationManager;
    private readonly ICaptchaVerifier _captcha;

    public DoctorRegistrationAppService(
        OtpManager otpManager,
        DoctorRegistrationManager registrationManager,
        ICaptchaVerifier captcha)
    {
        _otpManager = otpManager;
        _registrationManager = registrationManager;
        _captcha = captcha;
    }

    // No unit of work: the code is committed before it is sent.
    [UnitOfWork(IsDisabled = true)]
    public virtual async Task<SendOtpOutput> SendOtpAsync(SendOtpInput input)
    {
        if (!await _captcha.VerifyAsync(input.CaptchaToken))
        {
            throw new UserFriendlyException(L("CaptchaNotAccepted"));
        }

        var result = await _otpManager.RequestAsync(input.PhoneNumber, OtpPurpose.DoctorRegistration);
        if (result.Status == OtpRequestStatus.InvalidPhone)
        {
            throw new UserFriendlyException(L("InvalidPhoneNumber"));
        }

        return new SendOtpOutput
        {
            Reference = result.Reference,
            Sent = result.Status == OtpRequestStatus.Sent,
            ResendAfterSeconds = result.ResendAfterSeconds
        };
    }

    // No unit of work: a wrong try stays counted although the request fails.
    [UnitOfWork(IsDisabled = true)]
    public virtual async Task<VerifyOtpOutput> VerifyOtpAsync(VerifyOtpInput input)
    {
        var proof = await _otpManager.VerifyAsync(
            input.Reference, input.PhoneNumber, OtpPurpose.DoctorRegistration, input.Code);

        return proof == null
            ? throw new UserFriendlyException(L("CodeNotAccepted"))
            : new VerifyOtpOutput { Proof = proof };
    }

    // No unit of work: the manager commits, so that a session can be issued afterwards.
    [UnitOfWork(IsDisabled = true)]
    public virtual async Task RegisterAsync(RegisterDoctorInput input)
    {
        await _registrationManager.RegisterAsync(
            input.Proof, input.FullName, input.Password, input.SpecialtyId, input.ContactEmail);
    }
}
