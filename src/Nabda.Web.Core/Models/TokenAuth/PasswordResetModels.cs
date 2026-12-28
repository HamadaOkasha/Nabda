using Abp.Authorization.Users;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Models.TokenAuth
{
    public abstract class PasswordResetModel
    {
        /// <summary>"portal" for doctors, receptionists and applicants, "patient" for patients.</summary>
        [Required]
        [StringLength(16)]
        [RegularExpression("^(portal|patient)$")]
        public string Client { get; set; }
    }

    public class RequestResetCodeModel : PasswordResetModel
    {
        [Required]
        [StringLength(32)]
        public string Phone { get; set; }

        [StringLength(4096)]
        public string CaptchaToken { get; set; }
    }

    public class SendResetCodeBySmsModel : PasswordResetModel
    {
        public Guid Reference { get; set; }

        [Required]
        [StringLength(32)]
        public string Phone { get; set; }

        [StringLength(4096)]
        public string CaptchaToken { get; set; }
    }

    public class VerifyResetCodeModel : PasswordResetModel
    {
        public Guid Reference { get; set; }

        [Required]
        [StringLength(32)]
        public string Phone { get; set; }

        [Required]
        [StringLength(16)]
        public string Code { get; set; }
    }

    public class SetForgottenPasswordModel : PasswordResetModel
    {
        [Required]
        [StringLength(64)]
        public string Proof { get; set; }

        [Required]
        [StringLength(AbpUserBase.MaxPlainPasswordLength)]
        public string NewPassword { get; set; }
    }

    public class ResetCodeResultModel
    {
        public Guid Reference { get; set; }

        public int ResendAfterSeconds { get; set; }

        /// <summary>"whatsapp" or "sms".</summary>
        public string Channel { get; set; }

        /// <summary>Whether "send by SMS" can be offered after the wait.</summary>
        public bool CanSendBySms { get; set; }
    }

    public class ResetProofResultModel
    {
        public string Proof { get; set; }
    }
}
