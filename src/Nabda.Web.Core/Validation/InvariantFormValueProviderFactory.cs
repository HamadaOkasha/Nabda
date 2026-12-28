using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.Validation
{
    /// <summary>
    /// Reads numbers and dates in forms as browsers send them, which is the same in every language. The framework reads
    /// them in the language of the user, and in Arabic that refuses "300.5".
    /// </summary>
    public class InvariantFormValueProviderFactory : IValueProviderFactory
    {
        private readonly FormValueProviderFactory _factory = new FormValueProviderFactory();

        public static void Use(IList<IValueProviderFactory> factories)
        {
            factories[factories.IndexOf(factories.OfType<FormValueProviderFactory>().Single())] =
                new InvariantFormValueProviderFactory();
        }

        public async Task CreateValueProviderAsync(ValueProviderFactoryContext context)
        {
            var count = context.ValueProviders.Count;
            await _factory.CreateValueProviderAsync(context); // Also explains a form that cannot be read
            if (context.ValueProviders.Count > count)
            {
                context.ValueProviders[count] = new FormValueProvider(
                    BindingSource.Form, context.ActionContext.HttpContext.Request.Form, CultureInfo.InvariantCulture);
            }
        }
    }
}
