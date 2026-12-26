using Abp.Authorization.Users;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Models.TokenAuth
{
    public class PortalLoginModel
    {
        /// <summary>A phone number, or the user name or email of platform staff.</summary>
        [Required]
        [StringLength(AbpUserBase.MaxEmailAddressLength)]
        public string Login { get; set; }

        [Required]
        [StringLength(AbpUserBase.MaxPlainPasswordLength)]
        public string Password { get; set; }

        public bool RememberMe { get; set; }

        public string DeviceName { get; set; }
    }
}
