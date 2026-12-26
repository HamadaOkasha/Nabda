using System.ComponentModel.DataAnnotations;

namespace Nabda.Models.TokenAuth
{
    public class SelectClinicModel
    {
        [Required]
        [StringLength(64)]
        public string Ticket { get; set; }

        public long AccountId { get; set; }
    }
}
