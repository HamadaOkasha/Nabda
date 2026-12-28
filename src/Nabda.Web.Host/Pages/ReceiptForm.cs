using Microsoft.AspNetCore.Http;
using Nabda.Payments;
using Nabda.PublicPages.Dto;
using System.Collections.Generic;
using System.Linq;

namespace Nabda.Web.Host.Pages
{
    /// <summary>What a patient writes about a transfer they have made.</summary>
    public class ReceiptForm
    {
        // Above the largest allowed file, which StoredFileManager checks, with room for the other fields
        public const int MaxRequestBytes = 6 * 1024 * 1024;

        public ClinicPaymentMethod Method { get; set; }

        /// <summary>As typed, also in Arabic digits.</summary>
        public string Amount { get; set; }

        public string Reference { get; set; }

        public IFormFile File { get; set; }
    }

    /// <summary>For the partial page with the accounts and the form.</summary>
    public class ReceiptFormView
    {
        public GuestPageModel Page { get; set; }

        public ReceiptForm Form { get; set; }

        /// <summary>The page handler. Null for the only one of the page.</summary>
        public string Handler { get; set; }

        public IReadOnlyList<GuestPaymentAccountDto> Accounts { get; set; }

        /// <summary>All, if the clinic has hidden its accounts since: the patient may have transferred before that.</summary>
        public IEnumerable<ClinicPaymentMethod> Methods => Accounts.Count == 0
            ? new[] { ClinicPaymentMethod.Wallet, ClinicPaymentMethod.InstaPay }
            : Accounts.Select(a => a.Method).Distinct();

        public string NameOf(ClinicPaymentMethod method)
        {
            return Page.L(method == ClinicPaymentMethod.InstaPay ? "PublicInstaPay" : "PublicWallet");
        }
    }
}
