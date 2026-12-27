using Castle.MicroKernel;
using Shouldly;
using System.Linq;
using Xunit;

namespace Nabda.Tests.DependencyInjection;

public class MissingDependencies_Tests : NabdaTestBase
{
    /// <summary>
    /// ABP registers a class for an interface only if the class name ends like the interface name, and nothing says so
    /// when it does not: the first request that needs it fails.
    /// </summary>
    [Fact]
    public void Every_Class_Should_Find_What_Its_Constructor_Needs()
    {
        var waiting = LocalIocManager.IocContainer.Kernel.GetAssignableHandlers(typeof(object))
            .Where(h => h.CurrentState == HandlerState.WaitingDependency)
            .Select(h => h.ComponentModel.Implementation.FullName)
            .Where(name => name.StartsWith("Nabda."))
            .Distinct()
            .OrderBy(name => name);

        waiting.ShouldBeEmpty();
    }
}
