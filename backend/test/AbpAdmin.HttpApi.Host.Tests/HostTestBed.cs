using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;

namespace AbpAdmin;

internal static class HostTestBed
{
    private static readonly Lazy<Task<WebApplication>> LazyHost = new(CreateInitializedHostAsync);

    public static Task<WebApplication> HostTask => LazyHost.Value;

    private static async Task<WebApplication> CreateInitializedHostAsync()
    {
        var baseConn = RequiresHostDatabaseFactAttribute.TryResolveOverride()
                       ?? throw new InvalidOperationException(
                           "完整宿主测试需要 PostgreSQL 连接串（宿主已 PG-only）。" +
                           "请在 framework-app/AbpAdmin.HttpApi.Host/appsettings.secrets.json 配置 ConnectionStrings:Default（含凭据）。");
        var connString = await HostUnderTest.CreateSchemaConnectionAsync(baseConn, "abp_admin_hosttest");

        var builder = await HostUnderTest.CreateBuilderAsync(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connString,
            },
            useAutofac: true);
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        return app;
    }
}
