using Microsoft.AspNetCore.Http;
using Nabda.Payments;
using Nabda.PublicPages.Dto;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Nabda.Web.Host.Pages
{
    /// <summary>What a patient writes about a transfer they have made.</summary>
    public class ReceiptForm
    {
        // Above the largest allowed file, which StoredFileManager checks, with room for the other fields
        public const int MaxRequestBytes = 6 * 1024 * 1024;

        /// <summary>Where the money went, as <see cref="ValueOf"/> writes it.</summary>
        public string Method { get; set; }

        /// <summary>As typed, also in Arabic digits.</summary>
        public string Amount { get; set; }

        public string Reference { get; set; }

        public IFormFile File { get; set; }

        /// <returns>Such as InstaPay-12, or InstaPay alone for an account that the page did not show.</returns>
        public static string ValueOf(ClinicPaymentMethod method, int? accountId = null)
        {
            return accountId == null ? method.ToString() : FormattableString.Invariant($"{method}-{accountId}");
        }

        public bool TryReadAccount(out ClinicPaymentMethod method, out int? accountId)
        {
            var parts = (Method ?? "").Split(new[] { '-' }, 2);
            var id = 0;
            var isValid = Enum.TryParse(parts[0], out method) && Enum.IsDefined(typeof(ClinicPaymentMethod), method) &&
                (parts.Length == 1 || int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out id));
            accountId = isValid && parts.Length == 2 ? id : (int?)null;

            return isValid;
        }
    }

    /// <summary>For the partial page with the accounts and the form.</summary>
    public class ReceiptFormView
    {
        public GuestPageModel Page { get; set; }

        public ReceiptForm Form { get; set; }

        /// <summary>The page handler. Null for the only one of the page.</summary>
        public string Handler { get; set; }

        public IReadOnlyList<GuestPaymentAccountDto> Accounts { get; set; }

        /// <summary>
        /// Each account, and also another one of each method: the clinic may have hidden it after the patient transferred.
        /// </summary>
        public IEnumerable<(string Value, string Text)> Choices
        {
            get
            {
                var choices = Accounts
                    .Select(a => (Value: ReceiptForm.ValueOf(a.Method, a.Id), Text: NameOf(a.Method) + " - " + a.AccountNumber))
                    .ToList();
                foreach (var method in new[] { ClinicPaymentMethod.Wallet, ClinicPaymentMethod.InstaPay })
                {
                    // One that was hidden since the patient chose it is kept
                    var wasChosen = Form.TryReadAccount(out var chosen, out _) && chosen == method &&
                        choices.All(c => c.Value != Form.Method);
                    choices.Add((
                        wasChosen ? Form.Method : ReceiptForm.ValueOf(method),
                        Accounts.Count == 0 ? NameOf(method) : Page.Format("PublicOtherAccount", NameOf(method))));
                }

                return choices;
            }
        }

        public string NameOf(ClinicPaymentMethod method)
        {
            return Page.L(method == ClinicPaymentMethod.InstaPay ? "PublicInstaPay" : "PublicWallet");
        }
    }
}
