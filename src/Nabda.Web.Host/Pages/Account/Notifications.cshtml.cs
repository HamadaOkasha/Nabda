using Abp.Domain.Uow;
using Abp.Localization;
using Microsoft.AspNetCore.Mvc;
using Nabda.Bookings;
using Nabda.Notifications;
using Nabda.Notifications.Dto;
using Nabda.PublicPages;
using Nabda.PublicPages.Dto;
using Nabda.Timing;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Pages.Account
{
    /// <summary>What Nabda has told a patient, also when a message did not reach their phone.</summary>
    [UnitOfWork(IsDisabled = true)]
    public class NotificationsModel : AccountPageModel
    {
        private const string PageKey = "p";

        public NotificationsModel(
            ILocalizationManager localizationManager,
            PublicSiteAddress address,
            GuestCookies cookies,
            IPatientAccountAppService accounts)
            : base(localizationManager, address, cookies, accounts)
        {
        }

        public override string Title => L("Notifications");

        public AccountNoticesDto Notices { get; private set; }

        public int Unread { get; private set; }

        private string ThisPath => HomePath + "/notifications";

        public async Task<IActionResult> OnGetAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            Notices = await Accounts.GetNoticesAsync(Account, ReadPage(PageKey));
            Unread = await Accounts.CountUnreadNoticesAsync(Account);

            return Page();
        }

        /// <summary>Opens the booking that a notice is about, and marks it as read.</summary>
        public async Task<IActionResult> OnPostOpenAsync(Guid id, string number)
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            await Accounts.MarkNoticesReadAsync(Account, id);

            return await OpenBookingAsync(number, ThisPath);
        }

        public async Task<IActionResult> OnPostReadAllAsync()
        {
            var elsewhere = await LoadAsync();
            if (elsewhere != null)
            {
                return elsewhere;
            }

            await Accounts.MarkNoticesReadAsync(Account, null);

            return Redirect(ThisPath);
        }

        public string PathOfPage(int number)
        {
            return ThisPath + FormattableString.Invariant($"?{PageKey}={number}");
        }

        public string SentOn(NoticeDto notice)
        {
            return Day(DateOnly.FromDateTime(EgyptTime.ToLocal(notice.CreationTime)));
        }

        /// <summary>The doctor, and when it is or until when it can be booked.</summary>
        public IEnumerable<string> Details(NoticeDto notice)
        {
            yield return notice.Doctor;
            if (notice.Date == null)
            {
                yield break;
            }

            var day = Day(notice.Date.Value);
            if (notice.Kind == Nabda.Notifications.Notices.For(PatientMessage.FollowUpReminder))
            {
                yield return Format("NoticeBookBy", day);
            }
            else
            {
                yield return notice.Time == null ? day : day + " - " + Time(notice.Time.Value);
            }
        }
    }
}
