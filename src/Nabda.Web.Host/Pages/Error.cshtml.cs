using Abp.Localization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Nabda.PublicPages;

namespace Nabda.Web.Host.Pages
{
    /// <summary>
    /// Shown for a failed request. It says nothing about the failure.
    /// </summary>
    [IgnoreAntiforgeryToken] // A failed POST is rendered here as a POST
    public class ErrorModel : PublicPageModel
    {
        private string _textName;

        public ErrorModel(ILocalizationManager localizationManager, PublicSiteAddress address)
            : base(localizationManager, address)
        {
        }

        public override string Title => L(_textName + "Title");

        public override string Description => L(_textName + "Text");

        public override bool IsIndexable => false;

        /// <summary>The page that failed may not be there in another language either.</summary>
        public override string PathIn(string language)
        {
            return "/" + language;
        }

        // Not a handler for one verb, so that a failed request of any method is rendered
        public override void OnPageHandlerExecuting(PageHandlerExecutingContext context)
        {
            var failed = HttpContext.Features.Get<IStatusCodeReExecuteFeature>() != null
                         || HttpContext.Features.Get<IExceptionHandlerFeature>() != null;

            // Opened by its own address, there is no failure to report
            if (!failed)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
            }

            switch (Response.StatusCode)
            {
                case StatusCodes.Status404NotFound:
                    _textName = "PublicNotFound";
                    break;
                case StatusCodes.Status429TooManyRequests:
                    _textName = "PublicTooManyRequests";
                    break;
                default:
                    _textName = "PublicError";
                    break;
            }
        }
    }
}
