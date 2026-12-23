using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace AbpAdmin.TokenGateway.Data;

public class TokenGatewayDbContextFactory : IDesignTimeDbContextFactory<TokenGatewayDbContext>
{
    public TokenGatewayDbContext CreateDbContext(string[] args)
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        var cs = ResolveConnectionString();
        var b = new DbContextOptionsBuilder<TokenGatewayDbContext>();
        TokenGatewayDbContext.ConfigureNpgsql(b, cs);
        return new TokenGatewayDbContext(b.Options);
    }

    private static string ResolveConnectionString()
    {
        var fromEnv = Environment.GetEnvironmentVariable("ConnectionStrings__Default");
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            return fromEnv;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AbpAdmin.slnx")))
        {
            dir = dir.Parent;
        }

        if (dir == null)
        {
            return "Host=localhost;Database=design_time_only";
        }

        var hostDir = Path.Combine(dir.FullName, "framework-app", "AbpAdmin.HttpApi.Host");
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(hostDir, "appsettings.json"), optional: true, reloadOnChange: false)
            .AddJsonFile(Path.Combine(hostDir, "Configuration", "Database.json"), optional: true, reloadOnChange: false)
            .AddJsonFile(Path.Combine(dir.FullName, "framework-app", "AbpAdmin.DbMigrator", "appsettings.json"), optional: true, reloadOnChange: false)
            .Build();
        return configuration.GetConnectionString("Default") ?? "Host=localhost;Database=design_time_only";
    }
}
