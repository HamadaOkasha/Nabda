using System.ComponentModel.DataAnnotations;

namespace Nabda.Models.TokenAuth
{
    /// <summary>Which of the two cookie sessions of this browser is meant.</summary>
    public class SessionModel
    {
        /// <summary>"portal" or "patient".</summary>
        [Required]
        [StringLength(16)]
        public string Client { get; set; }
    }
}
