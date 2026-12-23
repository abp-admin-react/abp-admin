using System;
using System.Collections.Generic;
using System.Threading;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.DataScopes;

public class CurrentDataScopeState : ICurrentDataScopeState, ISingletonDependency
{
    private static readonly AsyncLocal<DataScopeSnapshot?> Current = new();

    public bool IsAll => Current.Value?.IsAll ?? false;

    public bool SelfOnly => Current.Value?.SelfOnly ?? false;

    public Guid? UserId => Current.Value?.UserId;

    public IReadOnlyCollection<Guid> OrganizationUnitIds =>
        Current.Value?.OrganizationUnitIds ?? Array.Empty<Guid>();

    public IDisposable Change(DataScopeSnapshot? snapshot)
    {
        var parent = Current.Value;
        Current.Value = snapshot;
        return new DisposeAction(() => Current.Value = parent);
    }

    private sealed class DisposeAction : IDisposable
    {
        private readonly Action _action;
        private bool _disposed;

        public DisposeAction(Action action) => _action = action;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _action();
        }
    }
}
