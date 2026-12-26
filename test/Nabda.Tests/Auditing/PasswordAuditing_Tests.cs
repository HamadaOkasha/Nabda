using Abp.Auditing;
using Nabda.Users;
using Nabda.Users.Dto;
using Shouldly;
using System;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Nabda.Tests.Auditing;

public class PasswordAuditing_Tests : NabdaTestBase
{
    [Fact]
    public void Every_Password_Property_Should_Be_Excluded_From_Auditing()
    {
        var properties = typeof(NabdaApplicationModule).Assembly.GetTypes()
            .SelectMany(type => type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(property => property.Name.Contains("Password", StringComparison.OrdinalIgnoreCase))
            .ToList();

        properties.ShouldNotBeEmpty();
        properties
            .Where(property => !property.IsDefined(typeof(DisableAuditingAttribute)))
            .Select(property => property.DeclaringType.Name + "." + property.Name)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Audit_Info_Of_ChangePassword_Should_Not_Contain_Passwords()
    {
        var auditingHelper = Resolve<IAuditingHelper>();

        var auditInfo = auditingHelper.CreateAuditInfo(
            typeof(ProfileAppService),
            typeof(ProfileAppService).GetMethod(nameof(ProfileAppService.ChangePassword)),
            new object[] { new ChangePasswordDto { CurrentPassword = "current-secret-value", NewPassword = "new-secret-value" } });

        auditInfo.Parameters.ShouldContain("input");
        auditInfo.Parameters.ShouldNotContain("current-secret-value");
        auditInfo.Parameters.ShouldNotContain("new-secret-value");
    }
}
