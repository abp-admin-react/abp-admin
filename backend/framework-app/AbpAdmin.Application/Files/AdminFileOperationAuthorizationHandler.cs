using System.Threading.Tasks;
using EasyAbp.FileManagement.Containers;
using EasyAbp.FileManagement.Files;
using EasyAbp.FileManagement.Options.Containers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Files;

[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(BasicFileOperationAuthorizationHandler))]
public class AdminFileOperationAuthorizationHandler : BasicFileOperationAuthorizationHandler
{
    private readonly FileStorageQuotaChecker _quotaChecker;

    public AdminFileOperationAuthorizationHandler(
        IFileContainerConfigurationProvider configurationProvider,
        IPermissionChecker permissionChecker,
        FileStorageQuotaChecker quotaChecker)
        : base(configurationProvider, permissionChecker)
    {
        _quotaChecker = quotaChecker;
    }

    protected override async Task HandleCreateAsync(
        AuthorizationHandlerContext context,
        OperationAuthorizationRequirement requirement,
        FileCreationOperationInfoModel resource)
    {
        await base.HandleCreateAsync(context, requirement, resource);
        if (!context.HasFailed)
        {
            await _quotaChecker.CheckAsync(resource.ByteSize ?? 0);
        }
    }

    protected override Task SetFailIfUserIsNotPersonalContainerOwnerAsync(
        IFileContainerConfiguration configuration,
        AuthorizationHandlerContext context,
        IFileOperationInfoModel resource)
    {
        return Task.CompletedTask;
    }
}
