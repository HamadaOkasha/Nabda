using Nabda.Notifications;
using Nabda.Validation;
using Shouldly;
using Xunit;

namespace Nabda.Tests.Notifications;

public class PhoneNumbers_Tests
{
    [Theory]
    [InlineData("01012345678")]
    [InlineData("+201012345678")]
    [InlineData("00201012345678")]
    [InlineData(" 010 1234 5678 ")]
    [InlineData("+20 10 1234 5678")]
    [InlineData("\u0660\u0661\u0660\u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0668")]
    [InlineData("\u06F0\u06F1\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8")]
    public void Should_Normalize_Egyptian_Mobile_Numbers(string input)
    {
        PhoneNumbers.TryNormalize(input, out var normalized).ShouldBeTrue();

        normalized.ShouldBe("+201012345678");
    }

    [Theory]
    [InlineData("01112345678")]
    [InlineData("01212345678")]
    [InlineData("01512345678")]
    public void Should_Accept_Every_Mobile_Operator(string input)
    {
        PhoneNumbers.TryNormalize(input, out _).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0101234567")]
    [InlineData("010123456789")]
    [InlineData("02012345678")]
    [InlineData("01312345678")]
    [InlineData("01412345678")]
    [InlineData("01612345678")]
    [InlineData("01912345678")]
    [InlineData("1012345678")]
    [InlineData("201012345678")]
    [InlineData("+2001012345678")]
    [InlineData("+966501234567")]
    [InlineData("010-1234-5678")]
    [InlineData("0101234567a")]
    [InlineData("01\u0967123456789")]
    public void Should_Reject_Other_Input(string input)
    {
        PhoneNumbers.TryNormalize(input, out var normalized).ShouldBeFalse();

        normalized.ShouldBeNull();
    }

    [Theory]
    [InlineData("01012345678", "+201******678")]
    [InlineData("+966501234567", "***")]
    [InlineData(null, "***")]
    public void Should_Mask_Phone_Numbers(string input, string expected)
    {
        PhoneNumbers.Mask(input).ShouldBe(expected);
    }

    [Theory]
    [InlineData("mona.ali@example.com", "m***@example.com")]
    [InlineData("@example.com", "***")]
    [InlineData("not an address", "***")]
    [InlineData(null, "***")]
    public void Should_Mask_Email_Addresses(string input, string expected)
    {
        EmailAddresses.Mask(input).ShouldBe(expected);
    }
}
