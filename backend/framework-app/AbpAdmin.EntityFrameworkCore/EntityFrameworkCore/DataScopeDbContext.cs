using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using AbpAdmin.DataScopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Volo.Abp.EntityFrameworkCore;

namespace AbpAdmin.EntityFrameworkCore;

public abstract class DataScopeDbContext<TDbContext> : AbpDbContext<TDbContext>
    where TDbContext : DataScopeDbContext<TDbContext>
{
    protected DataScopeDbContext(DbContextOptions<TDbContext> options)
        : base(options)
    {
    }

    protected ICurrentDataScopeState DataScopeState
        => LazyServiceProvider.LazyGetRequiredService<ICurrentDataScopeState>();

    protected virtual bool IsDataScopeFilterEnabled => DataFilter?.IsEnabled<IDataScopeEnabled>() ?? false;
    protected virtual bool IsDataScopeAll => DataScopeState.IsAll;
    protected virtual bool IsDataScopeSelfOnly => DataScopeState.SelfOnly;
    protected virtual IReadOnlyCollection<Guid> CurrentDataScopeOuIds => DataScopeState.OrganizationUnitIds;
    protected virtual Guid? CurrentDataScopeUserId => DataScopeState.UserId;

    protected override bool ShouldFilterEntity<TEntity>(IMutableEntityType entityType)
    {
        return typeof(IHasDataScope).IsAssignableFrom(typeof(TEntity))
            || base.ShouldFilterEntity<TEntity>(entityType);
    }

    protected override Expression<Func<TEntity, bool>>? CreateFilterExpression<TEntity>(
        ModelBuilder modelBuilder,
        EntityTypeBuilder<TEntity> entityTypeBuilder)
    {
        var expression = base.CreateFilterExpression<TEntity>(modelBuilder, entityTypeBuilder);

        if (typeof(IHasDataScope).IsAssignableFrom(typeof(TEntity)))
        {
            Expression<Func<TEntity, bool>> scopeFilter = e =>
                !IsDataScopeFilterEnabled
                || IsDataScopeAll
                || CurrentDataScopeOuIds.Contains(EF.Property<Guid>(e, nameof(IHasDataScope.OrganizationUnitId)))
                || (IsDataScopeSelfOnly && EF.Property<Guid?>(e, nameof(Volo.Abp.Auditing.IMayHaveCreator.CreatorId)) == CurrentDataScopeUserId);

            expression = expression == null
                ? scopeFilter
                : QueryFilterExpressionHelper.CombineExpressions(expression, scopeFilter);
        }

        return expression;
    }

    protected override void ApplyAbpConceptsForAddedEntity(EntityEntry entry)
    {
        base.ApplyAbpConceptsForAddedEntity(entry);

        if (entry.Entity is not IHasDataScope dataScopeEntity
            || dataScopeEntity.OrganizationUnitId != null
            || !IsDataScopeFilterEnabled)
        {
            return;
        }

        var ouIds = DataScopeState.OrganizationUnitIds;
        if (ouIds.Count > 0)
        {
            entry.Property(nameof(IHasDataScope.OrganizationUnitId)).CurrentValue = ouIds.First();
            return;
        }

        if (DataScopeState.IsAll || DataScopeState.SelfOnly)
        {
            return;
        }

        throw new Volo.Abp.BusinessException(AbpAdminDomainErrorCodes.DataScopes.CannotResolveOrganizationUnit)
            .WithData("EntityType", entry.Entity.GetType().Name);
    }
}
