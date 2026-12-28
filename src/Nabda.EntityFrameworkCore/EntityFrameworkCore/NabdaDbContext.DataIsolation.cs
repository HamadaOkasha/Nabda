using Abp;
using Abp.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Nabda.Data;
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.EntityFrameworkCore;

/// <summary>
/// Who sees and writes which rows (docs/Database_Design.md, section 1), and which rows are append only. Raw SQL, ExecuteUpdate and ExecuteDelete are not
/// covered by the write guard.
/// </summary>
public partial class NabdaDbContext
{
    public ICurrentDoctor CurrentDoctor { get; set; } = new NullCurrentDoctor();

    public int? CurrentOwnerDoctorId => CurrentDoctor.DoctorId;

    public bool IsOwnerDoctorFilterEnabled =>
        CurrentUnitOfWorkProvider?.Current?.IsFilterEnabled(NabdaDataFilters.OwnerDoctor) != false;

    public bool IsClinicDataFilterEnabled =>
        CurrentUnitOfWorkProvider?.Current?.IsFilterEnabled(NabdaDataFilters.ClinicData) != false;

    private bool IsOwnerAssignmentAllowed =>
        CurrentUnitOfWorkProvider?.Current?.IsFilterEnabled(NabdaDataFilters.AssignOwnerToClinic) == true;

    // ABP writes the state of its own filters into the SQL and into the key of the compiled query (UseAbpQueryCompiler).
    // The two filters below stay parameters. To write their state into the SQL too, add it to GetCompiledQueryCacheKey,
    // or a query compiled with the filter off would answer with the rows of other clinics.
    protected override Expression<Func<TEntity, bool>> CreateFilterExpression<TEntity>(ModelBuilder modelBuilder)
    {
        var expression = base.CreateFilterExpression<TEntity>(modelBuilder);

        if (typeof(IHasOwnerDoctor).IsAssignableFrom(typeof(TEntity)))
        {
            // Paid rows are checked here too: ABP's MayHaveTenant filter can be turned off
            Expression<Func<TEntity, bool>> ownerFilter = e =>
                !IsOwnerDoctorFilterEnabled
                || (((IHasOwnerDoctor)e).TenantId != null && ((IHasOwnerDoctor)e).TenantId == CurrentTenantId)
                || (((IHasOwnerDoctor)e).TenantId == null && ((IHasOwnerDoctor)e).OwnerDoctorId == CurrentOwnerDoctorId);

            expression = expression == null ? ownerFilter : CombineExpressions(expression, ownerFilter);
        }

        if (typeof(IClinicData).IsAssignableFrom(typeof(TEntity)))
        {
            Expression<Func<TEntity, bool>> clinicFilter = e =>
                !IsClinicDataFilterEnabled || ((IClinicData)e).TenantId == CurrentTenantId;

            expression = expression == null ? clinicFilter : CombineExpressions(expression, clinicFilter);
        }

        return expression;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        GuardWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // As concurrency tokens they are part of the WHERE of every UPDATE and DELETE, so an entity attached with a made-up
    // tenant or owner, which the write guard cannot see through, changes no row.
    private static void ConfigureDataIsolation(ModelBuilder modelBuilder)
    {
        foreach (var type in modelBuilder.Model.GetEntityTypes().Select(t => t.ClrType).ToList())
        {
            if (typeof(IClinicData).IsAssignableFrom(type))
            {
                modelBuilder.Entity(type).Property(nameof(IClinicData.TenantId)).IsConcurrencyToken();
            }
            else if (typeof(IHasOwnerDoctor).IsAssignableFrom(type))
            {
                modelBuilder.Entity(type).Property(nameof(IHasOwnerDoctor.TenantId)).IsConcurrencyToken();
                modelBuilder.Entity(type).Property(nameof(IHasOwnerDoctor.OwnerDoctorId)).IsConcurrencyToken();
            }
        }
    }

    private void GuardWrites()
    {
        // EF would otherwise cascade a delete to tracked rows inside SaveChanges, after they have been checked
        ChangeTracker.CascadeChanges();

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            if (entry.Entity is IAppendOnly && entry.State != EntityState.Added)
            {
                throw new InvalidOperationException($"{entry.Metadata.ClrType.Name} rows cannot be updated or deleted.");
            }

            if (entry.Entity is IClinicData)
            {
                GuardClinicRow(entry);
            }
            else if (entry.Entity is IHasOwnerDoctor)
            {
                GuardOwnerRow(entry);
            }
        }
    }

    private void GuardClinicRow(EntityEntry entry)
    {
        var tenantId = entry.Property(nameof(IClinicData.TenantId));

        if (!Equals(tenantId.OriginalValue, tenantId.CurrentValue))
        {
            throw WriteRefused(entry, "its TenantId cannot change");
        }

        if (((IClinicData)entry.Entity).TenantId != CurrentTenantId)
        {
            throw WriteRefused(entry, "it does not belong to the current tenant");
        }
    }

    private void GuardOwnerRow(EntityEntry entry)
    {
        var row = (IHasOwnerDoctor)entry.Entity;
        var originalTenantId = (int?)entry.Property(nameof(IHasOwnerDoctor.TenantId)).OriginalValue;

        if (!Equals(entry.Property(nameof(IHasOwnerDoctor.OwnerDoctorId)).OriginalValue, row.OwnerDoctorId))
        {
            throw WriteRefused(entry, "its owner cannot change");
        }

        if (originalTenantId != row.TenantId)
        {
            // Provisioning works inside the new tenant, so a row can move only there
            if (originalTenantId == null && row.TenantId == CurrentTenantId && IsOwnerAssignmentAllowed)
            {
                return;
            }

            throw WriteRefused(entry, "its TenantId cannot change");
        }

        if (row.TenantId != CurrentTenantId)
        {
            throw WriteRefused(entry, "it does not belong to the current tenant");
        }

        if (row.TenantId == null && row.OwnerDoctorId != CurrentOwnerDoctorId)
        {
            throw WriteRefused(entry, "it does not belong to the current doctor");
        }
    }

    private static AbpException WriteRefused(EntityEntry entry, string reason)
    {
        return new AbpException($"Cannot save {entry.Metadata.ClrType.Name}: {reason}.");
    }
}
