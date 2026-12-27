using System.Collections.Generic;

namespace Nabda.Models.TokenAuth
{
    /// <summary>
    /// A session, or, when the password fits several accounts, the choice between them.
    /// </summary>
    public class LoginResultModel
    {
        public string AccessToken { get; set; }

        public string EncryptedAccessToken { get; set; }

        public int ExpireInSeconds { get; set; }

        public long? UserId { get; set; }

        public string UserType { get; set; }

        public bool RequiresClinicChoice { get; set; }

        public string Ticket { get; set; }

        public List<ClinicChoiceModel> Clinics { get; set; }
    }

    public class ClinicChoiceModel
    {
        public long AccountId { get; set; }

        /// <summary>Null for the person's own application, which has no clinic.</summary>
        public string ClinicName { get; set; }
    }
}
