using Abp;
using Abp.Application.Services;
using Abp.AspNetCore.Mvc.Authorization;
using Abp.AspNetCore.Mvc.Controllers;
using Abp.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace Nabda.Tests.Architecture;

/// <summary>
/// Application services are anonymous unless marked, so every one says who may call it: with an attribute on the class,
/// or on each public action. "Any signed-in user", without a permission, is said on purpose and listed here.
/// </summary>
public class Authorization_Tests
{
    // Their public methods are not actions of ours
    private static readonly Type[] FrameworkTypes =
    {
        typeof(object), typeof(AbpServiceBase), typeof(ApplicationService),
        typeof(ControllerBase), typeof(Controller), typeof(AbpController)
    };

    // Any signed-in user may call these
    private static readonly (string Member, string Reason)[] AllowedWithoutPermission =
    {
        ("ConfigurationAppService", "Changes the caller's own theme"),
        ("ProfileAppService", "Changes the caller's own language and password"),
        ("NoticeAppService", "Each caller reads and marks only their own notices"),
        ("OfflineDeviceAppService", "Each browser speaks for itself with its key; what is for the doctor asks for Clinic.Devices"),
        ("OfflineSyncAppService", "The package has what the user may see, and each operation is checked by itself"),
        ("FilesController", "The file's category policy decides who may read it"),
        ("DoctorApplicationAppService", "Each caller reaches only the application of their own account; others get 404"),
        ("DoctorPaymentAppService", "Each caller reads only the payments of their own account; others get 404"),
        ("DoctorUploadController", "Each caller uploads only to the application of their own account; others get 404"),
        ("BranchAppService", "DoctorAccess checks the permission, because a doctor who has not paid yet has none"),
        ("DoctorPageAppService", "DoctorAccess checks the permission, because a doctor who has not paid yet has none"),
        ("ServiceAppService", "DoctorAccess checks the permission, because a doctor who has not paid yet has none"),
        ("FollowUpAppService", "DoctorAccess checks the permission, because a doctor who has not paid yet has none"),
        ("AvailabilityAppService", "DoctorAccess checks the permission, because a doctor who has not paid yet has none"),
        ("ScheduleSessionAppService", "DoctorAccess checks the permission, because a doctor who has not paid yet has none"),
        ("ScheduleExceptionAppService", "DoctorAccess checks the permission, because a doctor who has not paid yet has none")
    };

    [Fact]
    public void Authorization_Without_A_Permission_Should_Be_Used_Only_Where_Allowed()
    {
        Problems(NabdaCode.Classes, AllowedWithoutPermission).ShouldBeEmpty();
    }

    [Fact]
    public void Should_Report_Authorization_Without_A_Permission()
    {
        var samples = new[] { typeof(MarkedAppService), typeof(PlainAuthorizeController), typeof(ActionLevelAppService) };

        Problems(samples, ("Gone", "reason")).ShouldBe(new[]
        {
            "MarkedAppService requires no permission",
            "PlainAuthorizeController requires no permission",
            "ActionLevelAppService.Mvc requires no permission",
            "ActionLevelAppService.Abp requires no permission",
            "Gone is allowed but not used"
        });
    }

    [Fact]
    public void Every_Service_And_Controller_Should_Declare_Who_May_Call_It()
    {
        var types = NabdaCode.Classes.Where(IsCallable).ToList();

        types.ShouldNotBeEmpty();
        Undeclared(types).ShouldBeEmpty();
    }

    [Fact]
    public void Should_Report_Services_And_Controllers_Without_An_Attribute()
    {
        var samples = new[] { typeof(UnmarkedAppService), typeof(HalfMarkedController), typeof(MarkedAppService) };

        samples.ShouldAllBe(t => IsCallable(t));
        Undeclared(samples).ShouldBe(new[] { "UnmarkedAppService.Get", "HalfMarkedController.Open" });
    }

    private static bool IsCallable(Type type)
    {
        return typeof(IApplicationService).IsAssignableFrom(type) || typeof(ControllerBase).IsAssignableFrom(type);
    }

    private static List<string> Undeclared(IEnumerable<Type> types)
    {
        return types
            .Where(type => !IsDeclared(type))
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => !m.IsSpecialName && !FrameworkTypes.Contains(m.GetBaseDefinition().DeclaringType))
                .Where(m => !m.IsDefined(typeof(NonActionAttribute)) && !IsDeclared(m))
                .Select(m => $"{type.Name}.{m.Name}"))
            .ToList();
    }

    private static bool IsDeclared(MemberInfo member)
    {
        return member.GetCustomAttributes(inherit: true).Any(a =>
            a is AbpAuthorizeAttribute or AbpMvcAuthorizeAttribute or AbpAllowAnonymousAttribute or AllowAnonymousAttribute);
    }

    private static List<string> Problems(IEnumerable<Type> types, params (string Member, string Reason)[] allowed)
    {
        var used = types.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(m => !FrameworkTypes.Contains(m.GetBaseDefinition().DeclaringType))
                .Where(m => LacksPermission(m))
                .Select(m => $"{type.Name}.{m.Name}")
                .Prepend(LacksPermission(type) ? type.Name : null))
            .Where(member => member != null)
            .ToList();

        return used
            .Where(member => allowed.All(a => a.Member != member))
            .Select(member => $"{member} requires no permission")
            .Concat(allowed.Where(a => !used.Contains(a.Member)).Select(a => $"{a.Member} is allowed but not used"))
            .ToList();
    }

    private static bool LacksPermission(MemberInfo member)
    {
        return member.GetCustomAttributes(inherit: true).Any(a =>
            a is IAbpAuthorizeAttribute or IAuthorizeData
            && !(a is IAbpAuthorizeAttribute { Permissions.Length: > 0 }));
    }

    private class UnmarkedAppService : ApplicationService
    {
        public Task Get() => Task.CompletedTask;
    }

    private class HalfMarkedController : ControllerBase
    {
        [AllowAnonymous]
        public void Closed()
        {
        }

        public void Open()
        {
        }
    }

    [AbpAuthorize]
    private class MarkedAppService : ApplicationService
    {
        public Task Get() => Task.CompletedTask;
    }

    [Authorize]
    private class PlainAuthorizeController : ControllerBase
    {
    }

    [AbpAuthorize("A.Permission")]
    private class ActionLevelAppService : ApplicationService
    {
        [AbpMvcAuthorize]
        public void Mvc()
        {
        }

        [AbpAuthorize]
        public void Abp()
        {
        }

        [AbpAuthorize("Another.Permission")]
        public void Fine()
        {
        }
    }
}
