using Microsoft.AspNetCore.Http;
using Nabda.Subscriptions;
using System;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Models
{
    public class UploadPaymentReceiptModel
    {
        public int PlanId { get; set; }

        [Range(1, PlatformPayment.MaxMonths)]
        public int Months { get; set; }

        [EnumDataType(typeof(PlatformPaymentMethod))]
        public PlatformPaymentMethod Method { get; set; }

        [Required]
        [StringLength(PlatformPayment.MaxReferenceNumberLength)]
        public string ReferenceNumber { get; set; }

        [Range(0, (double)SubscriptionPlan.MaxPrice * PlatformPayment.MaxMonths)]
        public decimal Amount { get; set; }

        /// <summary>The day in Egypt.</summary>
        [Required]
        public DateOnly? PaidOn { get; set; }

        public IFormFile File { get; set; }
    }
}
