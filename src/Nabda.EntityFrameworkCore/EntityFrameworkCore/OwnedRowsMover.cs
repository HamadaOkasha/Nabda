using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nabda.Data;
using Nabda.Subscriptions;
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace Nabda.EntityFrameworkCore;

public class OwnedRowsMover : IOwnedRowsMover, ITransientDependency
{
    private static readonly MethodInfo MoveMethod =
        typeof(OwnedRowsMover).GetMethod(nameof(MoveAsync), BindingFlags.NonPublic | BindingFlags.Static);

    private readonly IDbContextProvider<NabdaDbContext> _contextProvider;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public OwnedRowsMover(IDbContextProvider<NabdaDbContext> contextProvider, IUnitOfWorkManager unitOfWorkManager)
    {
        _contextProvider = contextProvider;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task MoveToCurrentTenantAsync(int doctorId)
    {
        var unitOfWork = _unitOfWorkManager.Current;
        var tenantId = unitOfWork.GetTenantId() ?? throw new InvalidOperationException("Rows move to a clinic only.");
        var context = await _contextProvider.GetDbContextAsync();

        using (unitOfWork.EnableFilter(NabdaDataFilters.AssignOwnerToClinic))
        {
            // From the model, so that a new table cannot be forgotten
            foreach (var type in context.Model.GetEntityTypes().Select(t => t.ClrType)
                         .Where(t => typeof(IHasOwnerDoctor).IsAssignableFrom(t)))
            {
                await (Task)MoveMethod.MakeGenericMethod(type).Invoke(null, new object[] { context, doctorId, tenantId });
            }

            await unitOfWork.SaveChangesAsync();
        }
    }

    private static async Task MoveAsync<TEntity>(NabdaDbContext context, int doctorId, int tenantId)
        where TEntity : class, IHasOwnerDoctor
    {
        var rows = await context.Set<TEntity>().IgnoreQueryFilters()
            .Where(r => r.OwnerDoctorId == doctorId && r.TenantId == null)
            .ToListAsync();
        rows.ForEach(r => r.TenantId = tenantId);
    }
}
