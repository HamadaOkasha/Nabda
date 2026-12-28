using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using Nabda.Validation;
using System;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>The phone of a new account, or of one whose password is forgotten. It does not say which.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class StartModel : AccountPageModel
    {
        public StartModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies, accounts)
        {
        }

        [BindProperty]
        public string Phone { get; set; }

        /// <summary>So that a form sent twice gets one code.</summary>
        [BindProperty]
        public Guid FormKey { get; set; } = Guid.NewGuid();

        public override string Title => L("PublicAccountStart");

        public void OnGet()
        {
        }

        public async Task<IActionResult> OnPostAsync()
        {
            Require(nameof(Phone), Phone);
            if (FieldErrors.Count > 0)
            {
                return Page();
            }

            GuestCodeDto code;
            try
            {
                code = await Accounts.SendCodeAsync(Phone, FormKey);
            }
            catch (UserFriendlyException exception)
            {
                // This browser asked before, and the code may still be on its way
                if (PhoneNumbers.AreSame(Cookies.Read<AccountCode>(HttpContext, AccountCode.Cookie)?.Phone, Phone))
                {
                    return Redirect(HomePath + "/code");
                }

                Error = exception.Message;
                return Page();
            }

            Cookies.Write(HttpContext, AccountCode.Cookie, new AccountCode
            {
                Phone = Phone, Reference = code.Reference, CanSendBySms = code.CanSendBySms
            }, AccountCode.Lifetime);

            return Redirect(HomePath + "/code");
        }
    }
}
