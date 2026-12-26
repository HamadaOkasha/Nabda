using Nabda.Doctors;
using Shouldly;
using Xunit;

namespace Nabda.Tests.Doctors;

public class LicenseNumbers_Tests
{
    [Theory]
    [InlineData("12345", "12345")]
    [InlineData(" 12 345 ", "12345")]
    [InlineData("12-345", "12345")]
    [InlineData("12/345.", "12345")]
    [InlineData("12\\345_", "12345")]
    [InlineData("١٢٣٤٥", "12345")]
    [InlineData("۱۲۳۴۵", "12345")]
    [InlineData("\u200F١٢\u00A0–\u00A0٣٤٥", "12345")]
    [InlineData("ab-١٢", "AB12")]
    [InlineData("أ / ١٢", "ا12")]
    [InlineData(" - / ", null)]
    [InlineData(null, null)]
    public void Should_Normalize(string typed, string expected)
    {
        LicenseNumbers.Normalize(typed).ShouldBe(expected);
        new Doctor { LicenseNumber = typed }.LicenseNumber.ShouldBe(expected);
        new DoctorProfileChange { NewLicenseNumber = typed }.NewLicenseNumber.ShouldBe(expected);
    }
}
