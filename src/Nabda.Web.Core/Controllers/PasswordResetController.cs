using Abp.Auditing;
using Abp.Domain.Uow;
using Abp.UI;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nabda.Authentication;
using Nabda.Authorization.Login;
using Nabda.Models.TokenAuth;
using Nabda.Notifications;
using Nabda.Otp;
using System.Threading.Tasks;

namespace Nabda.Controllers
{
    /// <summary>
    /// A forgotten password, in three steps: ask for a code, verify it, set the new password with the proof. A code
    /// that did not arrive by WhatsApp can also be asked for by SMS. No answer depends on whether the phone has an
    /// account. Nothing here is audited.
    /// </summary>
    [Route("api/[controller]/[action]")]
    [DisableAuditing]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken] // No cookie acts here
    public class PasswordResetController : NabdaControllerBase
    {
        private readonly OtpManager _otpManager;
        private readonly PasswordResetManager _passwordResetManager;
        private readonly IPasswordResetGuard _guard;

        public PasswordResetController(
            OtpManager otpManager,
            PasswordResetManager passwordResetManager,
            IPasswordResetGuard guard)
        {
            _otpManager = otpManager;
            _passwordResetManager = passwordResetManager;
            _guard = guard;
        }

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task<ResetCodeResultModel> RequestCode([FromBody] RequestResetCodeModel model)
        {
            if (!await _guard.AllowsAsync(model.CaptchaToken))
            {
                throw new UserFriendlyException(L("PasswordResetUnavailable"));
            }

            var result = await _otpManager.RequestAsync(model.Phone, GetPurpose(model));

            switch (result.Status)
            {
                case OtpRequestStatus.InvalidPhone:
                    throw new UserFriendlyException(L("InvalidPhoneNumber"));
                case OtpRequestStatus.LimitReached:
                    throw new UserFriendlyException(L("OtpLimitReached"));
                default:
                    // A message that timed out may still arrive, so a failed send gets its reference too.
                    return new ResetCodeResultModel
                    {
                        Reference = result.Reference.Value,
                        ResendAfterSeconds = result.ResendAfterSeconds,
                        Channel = result.Channel == NotificationChannel.WhatsApp ? "whatsapp" : "sms",
                        CanSendBySms = result.CanSendBySms
                    };
            }
        }

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task SendCodeBySms([FromBody] SendResetCodeBySmsModel model)
        {
            if (!await _guard.AllowsAsync(model.CaptchaToken))
            {
                throw new UserFriendlyException(L("PasswordResetUnavailable"));
            }

            var result = await _otpManager.SendBySmsAsync(model.Reference, model.Phone, GetPurpose(model));

            // One answer for every refusal. A message that timed out may still arrive, so it is not an error.
            if (result.Status == OtpRequestStatus.NotAllowed)
            {
                throw new UserFriendlyException(L("PasswordResetSmsRefused"));
            }
        }

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task<ResetProofResultModel> VerifyCode([FromBody] VerifyResetCodeModel model)
        {
            var proof = await _otpManager.VerifyAsync(model.Reference, model.Phone, GetPurpose(model), model.Code);
            if (proof == null)
            {
                throw new UserFriendlyException(L("PasswordResetCodeRejected"));
            }

            return new ResetProofResultModel { Proof = proof };
        }

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task SetPassword([FromBody] SetForgottenPasswordModel model)
        {
            if (!await _passwordResetManager.SetPasswordAsync(model.Proof, GetClient(model), model.NewPassword))
            {
                throw new UserFriendlyException(L("PasswordResetExpired"));
            }
        }

        private static LoginClient GetClient(PasswordResetModel model)
        {
            return model.Client == "patient" ? LoginClient.Patient : LoginClient.Portal;
        }

        private static OtpPurpose GetPurpose(PasswordResetModel model)
        {
            return PasswordResetManager.GetPurpose(GetClient(model));
        }
    }
}
