using Abp;
using Microsoft.Extensions.Configuration;
using Nabda.Configuration;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace Nabda.Tests.Configuration;

public class RequiredConfigurationExtensions_Tests
{
    private const string Key = "Section:Secret";

    private static IConfiguration Build(string value)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { { Key, value } })
            .Build();
    }

    [Fact]
    public void Should_Throw_When_Missing()
    {
        var configuration = new ConfigurationBuilder().Build();

        Should.Throw<AbpInitializationException>(() => configuration.GetRequired(Key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Should_Throw_When_Blank(string value)
    {
        Should.Throw<AbpInitializationException>(() => Build(value).GetRequired(Key));
    }

    [Fact]
    public void Should_Throw_When_Too_Short()
    {
        Should.Throw<AbpInitializationException>(() => Build("abc").GetRequired(Key, 4));
    }

    [Fact]
    public void Should_Return_Valid_Value()
    {
        Build("abcd").GetRequired(Key, 4).ShouldBe("abcd");
    }

    [Fact]
    public void Message_Should_Name_Key_And_Variable_But_Not_Value()
    {
        var exception = Should.Throw<AbpInitializationException>(() => Build("do-not-show").GetRequired(Key, 32));

        exception.Message.ShouldContain("'Section:Secret'");
        exception.Message.ShouldContain("'Section__Secret'");
        exception.Message.ShouldNotContain("do-not-show");
    }
}
