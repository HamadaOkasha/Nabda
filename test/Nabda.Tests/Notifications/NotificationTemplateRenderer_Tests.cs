using Nabda.Notifications;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace Nabda.Tests.Notifications;

public class NotificationTemplateRenderer_Tests
{
    private static readonly Dictionary<string, string> Values = new()
    {
        ["Name"] = "{Time}",
        ["Time"] = "10:00",
        ["Empty"] = ""
    };

    [Fact]
    public void Should_Replace_Placeholders_Once()
    {
        // A value that looks like a placeholder stays as it is.
        NotificationTemplateRenderer.Render("\u0645\u0631\u062D\u0628\u0627 {Name} at {Time}, {Time}", Values)
            .ShouldBe("\u0645\u0631\u062D\u0628\u0627 {Time} at 10:00, 10:00");
    }

    [Theory]
    [InlineData("Hello {Unknown}")]
    [InlineData("Hello {time}")]
    [InlineData("Hello {Empty}")]
    [InlineData("Hello { Time }")]
    [InlineData("Hello {Time")]
    [InlineData("Hello Time}")]
    public void Should_Fail_Instead_Of_Leaving_A_Gap(string template)
    {
        Should.Throw<FormatException>(() => NotificationTemplateRenderer.Render(template, Values))
            .Message.ShouldNotContain("10:00");
    }
}
