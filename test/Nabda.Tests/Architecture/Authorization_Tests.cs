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
/// or on each public action.
/// </summary>
public class Authorization_Tests
{
    // Their public methods are not actions of ours
    private static readonly Type[] FrameworkTypes =
    {
        typeof(object), typeof(AbpServiceBase), typeof(ApplicationService),
        typeof(ControllerBase), typeof(Controller), typeof(AbpController)
    };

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
}
