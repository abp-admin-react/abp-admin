using AbpAdmin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AbpAdmin.Webhooks.EntityFrameworkCore;

public class WebhooksDbContextFactory : IDesignTimeDbContextFactory<WebhooksDbContext>
{
    public WebhooksDbContext CreateDbContext(string[] args)
    {
        var options = DesignTimeDbContextOptions.CreateWithHistorySchema<WebhooksDbContext>(AbpAdminWebhooksConsts.SchemaHistoryTable);
        return new WebhooksDbContext(options);
    }
}
