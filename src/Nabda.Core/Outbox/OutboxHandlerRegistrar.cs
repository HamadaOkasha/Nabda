using Abp.Dependency;
using Castle.MicroKernel.Registration;

namespace Nabda.Outbox;

/// <summary>
/// ABP's own convention registers a class for an interface only if their names match.
/// </summary>
public class OutboxHandlerRegistrar : IConventionalDependencyRegistrar
{
    public void RegisterAssembly(IConventionalRegistrationContext context)
    {
        context.IocManager.IocContainer.Register(
            Classes.FromAssembly(context.Assembly)
                .IncludeNonPublicTypes()
                .BasedOn<IOutboxHandler>()
                .WithService.Base()
                .WithService.Self()
                .LifestyleTransient());
    }
}
