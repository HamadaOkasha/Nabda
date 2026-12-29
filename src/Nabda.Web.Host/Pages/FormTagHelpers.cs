using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Nabda.Web.Host.Pages
{
    /// <summary>
    /// Stops the messages of the browser, which are in its own language and not in that of the page. The server checks
    /// every form, and says beside the field what is wrong.
    /// </summary>
    [HtmlTargetElement("form")]
    public class FormMessagesTagHelper : TagHelper
    {
        public override void Process(TagHelperContext context, TagHelperOutput output)
        {
            output.Attributes.SetAttribute(new TagHelperAttribute("novalidate"));
        }
    }

    /// <summary>
    /// Takes the visitor to the first field that is wrong: a page starts at its top after a form is sent, and the field can
    /// be far below. The site runs no script.
    /// </summary>
    [HtmlTargetElement("input", Attributes = InvalidAttribute)]
    [HtmlTargetElement("select", Attributes = InvalidAttribute)]
    [HtmlTargetElement("textarea", Attributes = InvalidAttribute)]
    public class FirstWrongFieldTagHelper : TagHelper
    {
        private const string InvalidAttribute = "aria-invalid";

        [HtmlAttributeName(InvalidAttribute)]
        public string Invalid { get; set; }

        [HtmlAttributeNotBound]
        [ViewContext]
        public ViewContext ViewContext { get; set; }

        public override void Process(TagHelperContext context, TagHelperOutput output)
        {
            output.Attributes.SetAttribute(InvalidAttribute, Invalid);
            var items = ViewContext.HttpContext.Items;
            if (Invalid == "true" && !items.ContainsKey(typeof(FirstWrongFieldTagHelper)))
            {
                items[typeof(FirstWrongFieldTagHelper)] = true;
                output.Attributes.SetAttribute(new TagHelperAttribute("autofocus"));
            }
        }
    }
}
