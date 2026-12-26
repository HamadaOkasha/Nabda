using Abp.Dependency;
using Castle.MicroKernel.Registration;
using Nabda.Geography;
using Nabda.Specialties;

namespace Nabda;

/// <summary>
/// Registers every usage check under its interface, whatever the class is called. ABP's own convention would only
/// do so for a class whose name ends like the interface's, and a check that is missed lets data in use be deleted.
/// </summary>
public class UsageRegistrar : IConventionalDependencyRegistrar
{
    public void RegisterAssembly(IConventionalRegistrationContext context)
    {
        Register<ISpecialtyUsage>(context);
        Register<IGeoUnitUsage>(context);
    }

    private static void Register<TUsage>(IConventionalRegistrationContext context)
    {
        context.IocManager.IocContainer.Register(
            Classes.FromAssembly(context.Assembly)
                .IncludeNonPublicTypes()
                .BasedOn<TUsage>()
                .WithService.Base()
                .LifestyleTransient());
    }
}
