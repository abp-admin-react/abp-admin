using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.TextTemplating;
using Volo.Abp.Uow;

namespace AbpAdmin.TextTemplates;

public class StaticTemplateSaveWorker : ITransientDependency
{
    private readonly ITemplateDefinitionManager _templateDefinitionManager;
    private readonly ITemplateContentProvider _templateContentProvider;
    private readonly IRepository<TextTemplateContent, Guid> _contentRepository;
    private readonly IOptions<AbpAdminTextTemplateOptions> _options;
    private readonly ILogger<StaticTemplateSaveWorker> _logger;

    public StaticTemplateSaveWorker(
        ITemplateDefinitionManager templateDefinitionManager,
        ITemplateContentProvider templateContentProvider,
        IRepository<TextTemplateContent, Guid> contentRepository,
        IOptions<AbpAdminTextTemplateOptions> options,
        ILogger<StaticTemplateSaveWorker> logger)
    {
        _templateDefinitionManager = templateDefinitionManager;
        _templateContentProvider = templateContentProvider;
        _contentRepository = contentRepository;
        _options = options;
        _logger = logger;
    }

    [UnitOfWork]
    public virtual async Task SaveStaticTemplatesToDatabaseAsync()
    {
        if (!_options.Value.SaveStaticTemplatesToDatabase)
        {
            _logger.LogDebug("SaveStaticTemplatesToDatabase is disabled, skipping static template save.");
            return;
        }

        _logger.LogInformation("Saving static template contents to database...");

        var definitions = await _templateDefinitionManager.GetAllAsync();
        var savedCount = 0;

        foreach (var definition in definitions)
        {
            if (definition.IsLayout)
            {
                continue;
            }

            var exists = await _contentRepository.AnyAsync(x =>
                x.TenantId == null &&
                x.Name == definition.Name &&
                x.CultureName == null);

            if (exists)
            {
                continue;
            }

            string? content;
            try
            {
                content = await _templateContentProvider.GetContentOrNullAsync(definition);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to get content for template {TemplateName}, skipping.", definition.Name);
                continue;
            }

            if (content == null)
            {
                _logger.LogDebug("Template {TemplateName} has no static content, skipping.", definition.Name);
                continue;
            }

            var entity = new TextTemplateContent(
                Guid.NewGuid(),
                tenantId: null,
                name: definition.Name,
                content: content,
                cultureName: null);

            await _contentRepository.InsertAsync(entity);
            savedCount++;
        }

        _logger.LogInformation("Saved {Count} static template contents to database.", savedCount);
    }
}
