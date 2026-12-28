using Nabda.Validation;
using Shouldly;
using System.Globalization;
using Xunit;

namespace Nabda.Tests;

public class MoneyText_Tests
{
    [Theory]
    [InlineData("100", "100")]
    [InlineData(" 1,250.50 ", "1250.50")]
    [InlineData("\u0661\u066C\u0662\u0665\u0660\u066B\u0665", "1250.5")]
    [InlineData("12,5", null)] // Not 125
    [InlineData("12,50", null)]
    [InlineData("1250,500", null)]
    [InlineData("-5", null)]
    [InlineData("1.2.3", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void An_Amount_Should_Be_Read_As_It_Was_Meant(string text, string expected)
    {
        MoneyText.TryParse(text, out var amount).ShouldBe(expected != null);
        amount.ShouldBe(expected == null ? 0 : decimal.Parse(expected, CultureInfo.InvariantCulture));
    }
}
