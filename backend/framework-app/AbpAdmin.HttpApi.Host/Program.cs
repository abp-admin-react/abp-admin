using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using AbpAdmin.Elasticsearch;
using Elastic.Ingest.Elasticsearch;
using Elastic.Serilog.Sinks;
using Elastic.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace AbpAdmin;

public class Program
{
    public async static Task<int> Main(string[] args)
    {
        Log.Logger = new LoggerConfiguration()
            .WriteTo.Async(c => c.File("Logs/logs.txt"))
            .WriteTo.Async(c => c.Console())
            .CreateBootstrapLogger();

        try
        {
            Log.Information("Starting AbpAdmin.HttpApi.Host.");
            var builder = WebApplication.CreateBuilder(args);
            AddHostConfigurationDirectory(builder.Configuration, builder.Environment);
            builder.Configuration.AddJsonFile(
                $"appsettings.{builder.Environment.EnvironmentName}.json",
                optional: true,
                reloadOnChange: true);
            builder.Configuration.AddJsonFile("appsettings.secrets.json", optional: true, reloadOnChange: false);
            builder.Configuration.AddEnvironmentVariables();
            builder.Configuration.AddCommandLine(args);

            builder.Host
                .UseAutofac()
                .UseSerilog((context, services, loggerConfiguration) =>
                {
                    loggerConfiguration
                        .ReadFrom.Configuration(context.Configuration)
                        .ReadFrom.Services(services)
                        .Enrich.With<SignalR.SignalRQueryStringSanitizingEnricher>()
                        .Enrich.With<Logging.LogUniqueIdEnricher>()
                        .WriteTo.Async(c => c.AbpStudio(services));

                    var elasticsearch = context.Configuration
                        .GetSection(AbpAdminElasticsearchOptions.SectionName)
                        .Get<AbpAdminElasticsearchOptions>() ?? new AbpAdminElasticsearchOptions();
                    if (elasticsearch.IsUsable)
                    {
                        var dataStream = AbpAdminElasticsearchOptions.ParseLogDataStream(elasticsearch.LogDataStream);
                        if (dataStream is null)
                        {
                            Log.Warning(
                                "Elasticsearch:LogDataStream 配置非法（{Value}，需 type-dataset-namespace 三段式），回退默认 {Default}",
                                elasticsearch.LogDataStream, AbpAdminElasticsearchOptions.DefaultLogDataStream);
                        }

                        var (dataStreamType, dataStreamDataSet, dataStreamNamespace) =
                            dataStream ?? AbpAdminElasticsearchOptions.ParseLogDataStream(
                                AbpAdminElasticsearchOptions.DefaultLogDataStream)!.Value;
                        loggerConfiguration.WriteTo.Elasticsearch(
                            new[] { new Uri(elasticsearch.Url) },
                            options =>
                            {
                                options.DataStream = new Elastic.Ingest.Elasticsearch.DataStreams.DataStreamName(
                                    dataStreamType, dataStreamDataSet, dataStreamNamespace);
                                options.BootstrapMethod = BootstrapMethod.Silent;
                                options.ConfigureChannel = channelOptions =>
                                {
                                    channelOptions.BufferOptions.InboundBufferMaxSize = 20_000;
                                };
                            },
                            transport => transport.Authentication(
                                new BasicAuthentication(elasticsearch.Username, elasticsearch.Password)));
                        Log.Information("Elasticsearch 日志 sink 已启用: {Url} -> {DataStream}",
                            elasticsearch.Url, $"{dataStreamType}-{dataStreamDataSet}-{dataStreamNamespace}");
                    }
                });
            await builder.AddApplicationAsync<AbpAdminHttpApiHostModule>();
            var app = builder.Build();
            await app.InitializeApplicationAsync();
            await app.RunAsync();
            return 0;
        }
        catch (Exception ex)
        {
            if (ex is HostAbortedException)
            {
                throw;
            }

            Log.Fatal(ex, "Host terminated unexpectedly!");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    internal static void AddHostConfigurationDirectory(
        ConfigurationManager configuration,
        IHostEnvironment environment)
    {
        var dir = Path.Combine(environment.ContentRootPath, "Configuration");
        if (!Directory.Exists(dir))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(dir, "*.json")
                     .Where(f => !Path.GetFileName(f).Contains(".example", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
        {
            var relative = Path.GetRelativePath(environment.ContentRootPath, file);
            configuration.AddJsonFile(relative, optional: false, reloadOnChange: true);
        }
    }
}
