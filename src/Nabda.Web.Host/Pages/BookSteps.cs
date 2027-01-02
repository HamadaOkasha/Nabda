namespace Nabda.Web.Host.Pages
{
    /// <summary>Where a visitor is in a booking, for _BookSteps.</summary>
    public class BookSteps
    {
        public PublicPageModel Page { get; set; }

        /// <summary>From 1: the time, the details, the code, the deposit.</summary>
        public int Current { get; set; }

        public bool HasDeposit { get; set; }
    }
}
