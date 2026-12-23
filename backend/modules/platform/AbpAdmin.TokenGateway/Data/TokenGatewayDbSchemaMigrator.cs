using AbpAdmin.Data;
using Microsoft.EntityFrameworkCore;

namespace AbpAdmin.TokenGateway.Data;

public class TokenGatewayDbSchemaMigrator(IDbContextFactory<TokenGatewayDbContext> factory) : IAbpAdminDbSchemaMigrator
{
    public async Task MigrateAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.MigrateAsync();
    }

    public async Task<bool> HasPendingAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return (await db.Database.GetPendingMigrationsAsync()).Any();
    }
}
