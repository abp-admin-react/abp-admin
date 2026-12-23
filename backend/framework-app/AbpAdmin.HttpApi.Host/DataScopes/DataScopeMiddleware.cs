using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace AbpAdmin.DataScopes;

public class DataScopeMiddleware : IMiddleware, ITransientDependency
{
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentDataScopeProvider _dataScopeProvider;
    private readonly ICurrentDataScopeState _dataScopeState;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public DataScopeMiddleware(
        ICurrentUser currentUser,
        ICurrentDataScopeProvider dataScopeProvider,
        ICurrentDataScopeState dataScopeState,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _currentUser = currentUser;
        _dataScopeProvider = dataScopeProvider;
        _dataScopeState = dataScopeState;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        DataScopeSnapshot? snapshot = null;

        if (_currentUser.IsAuthenticated)
        {
            using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);
            snapshot = await _dataScopeProvider.GetAsync();
            await uow.CompleteAsync();
        }

        using (_dataScopeState.Change(snapshot))
        {
            await next(context);
        }
    }
}
