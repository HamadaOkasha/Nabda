using Abp.Runtime.Session;
using Nabda.Authorization.Login;
using Nabda.Data;
using NSubstitute;
using Shouldly;
using System.Security.Claims;
using Xunit;

namespace Nabda.Tests.Authorization;

public class CurrentDoctor_Tests : NabdaTestBase
{
    [Theory]
    [InlineData("Doctor", "7", 7)]
    [InlineData("Applicant", "7", 7)]
    [InlineData("Receptionist", "7", null)]
    [InlineData("Patient", "7", null)]
    [InlineData("PlatformStaff", "7", null)]
    [InlineData(null, "7", null)]
    [InlineData("Doctor", null, null)]
    [InlineData("Doctor", "x", null)]
    public void Should_Come_From_The_Token_Of_A_Doctor_Or_Applicant(string userType, string claim, int? expected)
    {
        var identity = new ClaimsIdentity("test");
        if (userType != null)
        {
            identity.AddClaim(new Claim(NabdaClaimTypes.UserType, userType));
        }

        if (claim != null)
        {
            identity.AddClaim(new Claim(NabdaClaimTypes.DoctorId, claim));
        }

        var accessor = Substitute.For<IPrincipalAccessor>();
        accessor.Principal.Returns(new ClaimsPrincipal(identity));

        new ClaimsCurrentDoctor(accessor).DoctorId.ShouldBe(expected);
    }

    [Fact]
    public void Should_Be_Null_Without_A_Token()
    {
        // As in a background job
        var doctor = Resolve<ICurrentDoctor>();

        doctor.ShouldBeOfType<ClaimsCurrentDoctor>();
        doctor.DoctorId.ShouldBeNull();

        // And the data filters use this one, not their design-time stand-in
        UsingDbContext(context => context.CurrentDoctor.ShouldBeOfType<ClaimsCurrentDoctor>());
    }
}
