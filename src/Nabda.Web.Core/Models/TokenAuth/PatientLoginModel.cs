using Abp.Authorization.Users;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Models.TokenAuth
{
    public class PatientLoginModel
    {
        [Required]
        [StringLength(AbpUserBase.MaxPhoneNumberLength)]
        public string Phone { get; set; }

        [Required]
        [StringLength(AbpUserBase.MaxPlainPasswordLength)]
        public string Password { get; set; }

        public bool RememberMe { get; set; }

        public string DeviceName { get; set; }
    }
}
