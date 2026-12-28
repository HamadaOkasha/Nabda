using Nabda.PublicPages.Dto;
using System;

namespace Nabda.Web.Host.Pages
{
    /// <summary>For <c>_TimeButtons</c>.</summary>
    public class TimeButtonsView
    {
        public GuestPageModel Page { get; set; }

        public PublicTimesDto Times { get; set; }

        /// <summary>As in the address of the page.</summary>
        public DateOnly? From { get; set; }

        /// <summary>What else its links keep, such as "branch=5&amp;".</summary>
        public string Query { get; set; }
    }
}
