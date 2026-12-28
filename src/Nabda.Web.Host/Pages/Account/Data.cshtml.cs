using Abp.Domain.Uow;
using Abp.Localization;
using Abp.UI;
using Microsoft.AspNetCore.Mvc;
using Nabda.Privacy;
using Nabda.PublicPages;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>What the law lets a patient ask about their own data.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class DataModel : AccountPageModel
    {
        public DataModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies, accounts)
        {
        }

        [BindProperty]
        public PersonalDataRequestKind? Kind { get; set; }

        [BindProperty]
        public string Details { get; set; }

        [BindProperty(SupportsGet = true)]
        public bool Sent { get; set; }

        public IReadOnlyList<PersonalDataRequestKind> Kinds { get; } =
            (PersonalDataRequestKind[])Enum.GetValues(typeof(PersonalDataRequestKind));

        public override string Title => L("PublicMyData");

        public async Task<IActionResult> OnGetAsync()
        {
            return await LoadAsync() ?? Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            Sent = false;
            if (Kind == null || !Enum.IsDefined(typeof(PersonalDataRequestKind), Kind.Value))
            {
                FieldErrors[nameof(Kind)] = L("PublicRequiredField");
                return Page();
            }

            try
            {
                await Accounts.AskAboutDataAsync(Account, Kind.Value, Details);
            }
            catch (UserFriendlyException exception)
            {
                FieldErrors[nameof(Details)] = exception.Message;
                return Page();
            }

            return Redirect(HomePath + "/data?sent=true");
        }
    }
}
