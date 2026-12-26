using Nabda.Text;
using Shouldly;
using Xunit;

namespace Nabda.Tests.Text;

public class ArabicText_Tests
{
    [Theory]
    [InlineData("أإآٱا", "ااااا")]
    [InlineData("فاطمة", "فاطمه")]
    [InlineData("مصطفى", "مصطفي")]
    [InlineData("مُحَمَّدٌ", "محمد")]
    [InlineData("محمـــد", "محمد")]
    [InlineData("  أبو   تشت ", "ابو تشت")]
    [InlineData("\u0627\u0654حمد", "احمد")] // alef followed by a combining hamza
    [InlineData("Qena", "qena")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Should_Normalize(string text, string expected)
    {
        ArabicText.Normalize(text).ShouldBe(expected);
    }
}
