using System;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Grids;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using OpenIddict.Abstractions;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.OpenIddict.Scopes;
using Volo.Abp;

namespace AbpAdmin.OpenIddict;

[Authorize(AbpAdminPermissions.OpenIddict.Scopes.Default)]
public class OpenIddictScopeAppService : AbpAdminAppService, IOpenIddictScopeAppService
{
    private static readonly string[] BuiltInScopeNames =
    {
        OpenIddictConstants.Scopes.Address,
        OpenIddictConstants.Scopes.Email,
        OpenIddictConstants.Scopes.Phone,
        OpenIddictConstants.Scopes.Profile,
        OpenIddictConstants.Scopes.Roles
    };

    private readonly IOpenIddictScopeRepository _scopeRepository;
    private readonly IOpenIddictScopeManager _scopeManager;

    public OpenIddictScopeAppService(
        IOpenIddictScopeRepository scopeRepository,
        IOpenIddictScopeManager scopeManager)
    {
        _scopeRepository = scopeRepository;
        _scopeManager = scopeManager;
    }

    public virtual async Task<PagedResultDto<OpenIddictScopeDto>> QueryAsync(GridQueryInput input)
    {
        var query = await LazyServiceProvider.LazyGetRequiredService<IReadOnlyRepository<OpenIddictScope, Guid>>().GetQueryableAsync();
        var grid = new GridQueryDefinition<OpenIddictScope>()
            .SearchableField("name", x => x.Name)
            .SearchableField("displayName", x => x.DisplayName)
            .SearchableField("description", x => x.Description);
        var page = await grid.ReadPageAsync(query, input, AsyncExecuter, "name", false, x => x.Id, Map);
        return new(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<OpenIddictScopeDto>> GetListAsync(PagedAndSortedResultRequestDto input)
    {
        var count = await _scopeRepository.GetCountAsync();
        var items = await _scopeRepository.GetListAsync(input.Sorting, input.SkipCount, input.MaxResultCount);
        return new PagedResultDto<OpenIddictScopeDto>(count, items.Select(Map).ToList());
    }

    /// <summary>列出数据库中的授权范围和内置范围，内置范围不可编辑。</summary>
    public virtual async Task<ListResultDto<OpenIddictScopeLookupDto>> GetAllAsync()
    {
        var items = await _scopeRepository.GetListAsync(
            sorting: nameof(OpenIddictScope.Name),
            skipCount: 0,
            maxResultCount: int.MaxValue);

        var result = items
            .Select(x => new OpenIddictScopeLookupDto
            {
                Name = x.Name!,
                DisplayName = x.DisplayName,
                IsBuiltIn = false
            })
            .ToList();

        foreach (var name in BuiltInScopeNames)
        {
            if (result.All(x => !string.Equals(x.Name, name, StringComparison.Ordinal)))
            {
                result.Add(new OpenIddictScopeLookupDto { Name = name, DisplayName = name, IsBuiltIn = true });
            }
        }

        return new ListResultDto<OpenIddictScopeLookupDto>(result);
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Scopes.Create)]
    public virtual async Task<OpenIddictScopeDto> CreateAsync(CreateOpenIddictScopeDto input)
    {
        RejectBuiltInName(input.Name);

        var descriptor = new OpenIddictScopeDescriptor
        {
            Name = input.Name,
            DisplayName = input.DisplayName,
            Description = input.Description
        };
        foreach (var resource in OpenIddictTextUtils.SplitList(input.Resources))
        {
            descriptor.Resources.Add(resource);
        }

        await _scopeManager.CreateAsync(descriptor);
        var entity = await _scopeRepository.FindByNameAsync(input.Name)
            ?? throw new EntityNotFoundException(typeof(OpenIddictScope), input.Name);
        return Map(entity);
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Scopes.Update)]
    public virtual async Task<OpenIddictScopeDto> UpdateAsync(Guid id, UpdateOpenIddictScopeDto input)
    {
        var entity = await _scopeRepository.GetAsync(id);

        if (!string.Equals(entity.Name, input.Name, StringComparison.Ordinal))
        {
            RejectBuiltInName(input.Name);
        }

        var scope = await FindScopeModelAsync(id);
        var descriptor = new OpenIddictScopeDescriptor();
        await _scopeManager.PopulateAsync(descriptor, scope);
        descriptor.Name = input.Name;
        descriptor.DisplayName = input.DisplayName;
        descriptor.Description = input.Description;
        descriptor.Resources.Clear();
        foreach (var resource in OpenIddictTextUtils.SplitList(input.Resources))
        {
            descriptor.Resources.Add(resource);
        }

        await _scopeManager.UpdateAsync(scope, descriptor);
        return Map(await _scopeRepository.GetAsync(id));
    }

    [Authorize(AbpAdminPermissions.OpenIddict.Scopes.Delete)]
    public virtual async Task DeleteAsync(Guid id)
    {
        var scope = await FindScopeModelAsync(id);
        await _scopeManager.DeleteAsync(scope);
    }

    private async Task<object> FindScopeModelAsync(Guid id)
    {
        var scope = await _scopeManager.FindByIdAsync(id.ToString());
        if (scope is null)
        {
            throw new EntityNotFoundException(typeof(OpenIddictScope), id);
        }

        return scope;
    }

    private static void RejectBuiltInName(string name)
    {
        if (BuiltInScopeNames.Contains(name, StringComparer.Ordinal))
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.OpenIddict.BuiltInScopeName)
                .WithData("name", name);
        }
    }

    private static OpenIddictScopeDto Map(OpenIddictScope item)
    {
        return new OpenIddictScopeDto
        {
            Id = item.Id,
            Name = item.Name,
            DisplayName = item.DisplayName,
            Description = item.Description,
            Resources = item.Resources
        };
    }
}
