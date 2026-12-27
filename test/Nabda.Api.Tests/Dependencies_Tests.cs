using Abp.Dependency;
using Castle.MicroKernel;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System;
using System.Linq;
using Xunit;

namespace Nabda.Api.Tests;

[Collection(ApiCollection.Name)]
public class Dependencies_Tests : ApiTestBase
{
    public Dependencies_Tests(ApiFixture api)
        : base(api)
    {
    }

    /// <summary>
    /// ABP registers a class for an interface only if the class name contains the interface name. Nothing says so when
    /// it does not, until the first request fails. A stand-in of these tests does not count.
    /// </summary>
    [Fact]
    public void Every_Class_Should_Find_What_Its_Constructor_Needs()
    {
        var kernel = Api.Services.GetRequiredService<IIocManager>().IocContainer.Kernel;
        var needs = kernel.GetAssignableHandlers(typeof(object))
            .Select(h => h.ComponentModel)
            .Where(c => IsOurs(c.Implementation))
            .SelectMany(c => c.Constructors.SelectMany(constructor => constructor.Dependencies)
                .Where(d => d.TargetItemType != null && !d.HasDefaultValue && IsOurs(d.TargetItemType))
                .Select(d => (Class: c.Implementation, Needs: d.TargetItemType)))
            .Distinct()
            .ToList();

        needs.Count.ShouldBeGreaterThan(100);
        needs.Where(n => !kernel.GetHandlers(n.Needs).Any(h => !IsFromTests(h.ComponentModel.Implementation)))
            .Select(n => $"{n.Class.FullName} needs {n.Needs.FullName}")
            .ShouldBeEmpty();
    }

    private static bool IsOurs(Type type)
    {
        return type.Assembly.GetName().Name.StartsWith("Nabda.") && !IsFromTests(type);
    }

    private static bool IsFromTests(Type type) => type.Assembly.GetName().Name.EndsWith("Tests");
}
