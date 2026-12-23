using System;
using Elastic.Clients.Elasticsearch;
using Elastic.Transport;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Modularity;

namespace AbpAdmin.Elasticsearch;

public class AbpAdminElasticsearchModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();
        var options = configuration.GetSection(AbpAdminElasticsearchOptions.SectionName)
                      .Get<AbpAdminElasticsearchOptions>() ?? new AbpAdminElasticsearchOptions();
        context.Services.AddSingleton(options);

        if (!options.IsUsable)
        {
            return;
        }

        context.Services.AddSingleton(_ => new ElasticsearchClient(new ElasticsearchClientSettings(new Uri(options.Url))
            .Authentication(new BasicAuthentication(options.Username, options.Password))));
    }
}
