using Volo.Abp.Application.Dtos;
using AbpAdmin.Grids;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.TextTemplating;

namespace AbpAdmin.TextTemplates;

[Authorize(AbpAdminPermissions.TextTemplates.Default)]
public class TextTemplateAppService : AbpAdminAppService, ITextTemplateAppService
{
    private readonly ITemplateDefinitionManager _templateDefinitionManager;
    private readonly ITemplateContentProvider _templateContentProvider;
    private readonly IRepository<TextTemplateContent, Guid> _contentRepository;
    private readonly TemplateContentCacheCleaner _cacheCleaner;

    public TextTemplateAppService(
        ITemplateDefinitionManager templateDefinitionManager,
        ITemplateContentProvider templateContentProvider,
        IRepository<TextTemplateContent, Guid> contentRepository,
        TemplateContentCacheCleaner cacheCleaner)
    {
        _templateDefinitionManager = templateDefinitionManager;
        _templateContentProvider = templateContentProvider;
        _contentRepository = contentRepository;
        _cacheCleaner = cacheCleaner;
    }

    public virtual async Task<PagedResultDto<TextTemplateDto>> QueryAsync(GridQueryInput input)
    {
        var grid = new GridQueryDefinition<TextTemplateDto>()
            .SearchableField("name", x => x.Name)
            .SearchableField("displayName", x => x.DisplayName)
            .Field("isLayout", x => x.IsLayout)
            .Field("isSandboxed", x => x.IsSandboxed);
        return grid.ReadSnapshot((await GetListAsync()), input, "name", x => x.Name);
    }

    public virtual async Task<List<TextTemplateDto>> GetListAsync(string? filter = null)
    {
        var definitions = await _templateDefinitionManager.GetAllAsync();
        var result = new List<TextTemplateDto>();
        foreach (var definition in definitions)
        {
            result.Add(new TextTemplateDto
            {
                Name = definition.Name,
                DisplayName = definition.DisplayName?.Localize(StringLocalizerFactory)?.Value,
                IsLayout = definition.IsLayout,
                Layout = definition.Layout,
                IsSandboxed = IsSandboxedEngine(definition.RenderEngine)
            });
        }

        var query = result.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(filter))
        {
            query = query.Where(x =>
                x.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                (x.DisplayName?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return query.OrderBy(x => x.Name).ToList();
    }

    public virtual async Task<TextTemplateDto> GetContentAsync(string name, string? cultureName = null)
    {
        var definition = await GetRequiredDefinitionAsync(name);

        var content = await _templateContentProvider.GetContentOrNullAsync(definition, cultureName);

        return new TextTemplateDto
        {
            Name = definition.Name,
            DisplayName = definition.DisplayName?.Localize(StringLocalizerFactory) ?? definition.Name,
            IsLayout = definition.IsLayout,
            Layout = definition.Layout,
            CultureName = cultureName,
            Content = content,
            IsSandboxed = IsSandboxedEngine(definition.RenderEngine)
        };
    }

    [Authorize(AbpAdminPermissions.TextTemplates.Update)]
    public virtual async Task UpdateAsync(UpdateTextTemplateDto input)
    {
        var definition = await GetRequiredDefinitionAsync(input.Name);

        if (!IsSandboxedEngine(definition.RenderEngine))
        {
            if (!await AuthorizationService.IsGrantedAsync(AbpAdminPermissions.TextTemplates.EditNonSandboxedContents))
            {
                Logger.LogWarning("[UpdateAsync] User does not have EditNonSandboxedContents permission for non-sandboxed template: {Name}", input.Name);
                throw new AbpAuthorizationException($"Template '{input.Name}' uses a non-sandboxed rendering engine. You need the '{AbpAdminPermissions.TextTemplates.EditNonSandboxedContents}' permission to edit it.");
            }
        }

        var query = await _contentRepository.GetQueryableAsync();
        var stored = await _contentRepository.AsyncExecuter.FirstOrDefaultAsync(
            query.Where(x => x.TenantId == CurrentTenant.Id && x.Name == input.Name && x.CultureName == input.CultureName));

        if (stored == null)
        {
            stored = new TextTemplateContent(
                GuidGenerator.Create(),
                CurrentTenant.Id,
                input.Name,
                input.Content,
                input.CultureName);
            await _contentRepository.InsertAsync(stored);
        }
        else
        {
            stored.SetContent(input.Content);
            await _contentRepository.UpdateAsync(stored);
        }

        InvalidateCacheOnCompleted(input.Name);
    }

    [Authorize(AbpAdminPermissions.TextTemplates.Update)]
    public virtual async Task RestoreToDefaultAsync(RestoreTextTemplateToDefaultInput input)
    {
        var query = await _contentRepository.GetQueryableAsync();

        if (input.CultureName == null)
        {
            var allOverrides = await _contentRepository.AsyncExecuter.ToListAsync(
                query.Where(x => x.TenantId == CurrentTenant.Id && x.Name == input.Name));

            if (allOverrides.Count == 0)
            {
                Logger.LogWarning("[RestoreToDefaultAsync] No override record found for template: {Name}", input.Name);
            }

            await _contentRepository.DeleteManyAsync(allOverrides);
        }
        else
        {
            var stored = await _contentRepository.AsyncExecuter.FirstOrDefaultAsync(
                query.Where(x => x.TenantId == CurrentTenant.Id && x.Name == input.Name && x.CultureName == input.CultureName));

            if (stored != null)
            {
                await _contentRepository.DeleteAsync(stored);
            }
            else
            {
                Logger.LogWarning("[RestoreToDefaultAsync] No override record found for template: {Name}, culture: {Culture}",
                    input.Name, input.CultureName ?? "null");
            }
        }

        InvalidateCacheOnCompleted(input.Name);
    }

    private void InvalidateCacheOnCompleted(string templateName)
    {
        UnitOfWorkManager.Current!.OnCompleted(async () =>
        {
            try
            {
                await _cacheCleaner.ClearCacheAsync(templateName);
            }
            catch (Exception e)
            {
                Logger.LogWarning(e, "文本模板缓存失效失败，Name={Name}", templateName);
            }
        });
    }

    private async Task<TemplateDefinition> GetRequiredDefinitionAsync(string name)
    {
        return await _templateDefinitionManager.GetOrNullAsync(name)
            ?? throw new BusinessException(AbpAdminDomainErrorCodes.TextTemplates.TemplateNotFound)
                .WithData("Name", name);
    }

    private static bool IsSandboxedEngine(string? renderEngine)
    {
        if (string.IsNullOrEmpty(renderEngine))
        {
            return true;
        }

        var sandboxedEngines = new[] { "Scriban" };

        return sandboxedEngines.Contains(renderEngine, StringComparer.OrdinalIgnoreCase);
    }
}
