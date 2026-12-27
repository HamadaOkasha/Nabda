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

        /// <summary>Cut to the stored length, so the limit is only against abuse.</summary>
        [StringLength(1024)]
        public string DeviceName { get; set; }
    }
}
