using System.Globalization;
using System.Runtime.CompilerServices;

namespace Nabda;

/// <summary>
/// Every test starts without a language, as on the CI server, and not with that of the developer's computer. The app then
/// uses Arabic, its default. A test that expects English text must set the culture.
/// </summary>
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
    }
}
