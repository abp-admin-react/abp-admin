using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace AbpAdmin;

internal static class HostUnderTest
{
    internal static async Task<string> CreateSchemaConnectionAsync(string connectionString, string schemaName)
    {
        var settings = new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = null };
        await using var connection = new NpgsqlConnection(settings.ConnectionString);
        await connection.OpenAsync();
        using var builder = new NpgsqlCommandBuilder();
        var schema = builder.QuoteIdentifier(schemaName);
        await using var command = new NpgsqlCommand($"CREATE SCHEMA IF NOT EXISTS {schema}", connection);
        await command.ExecuteNonQueryAsync();
        return $"{settings.ConnectionString};SearchPath={schemaName}";
    }

    internal static async Task<IServiceCollection> CreateServiceCollectionAsync(
        IEnumerable<KeyValuePair<string, string?>>? configurationOverrides = null)
    {
        var builder = await CreateBuilderAsync(configurationOverrides);

        return builder.Services;
    }

    internal static async Task<WebApplicationBuilder> CreateBuilderAsync(
        IEnumerable<KeyValuePair<string, string?>>? configurationOverrides = null,
        bool useAutofac = false,
        Action<WebApplicationBuilder>? beforeAddApplication = null,
        string? environmentName = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(AbpAdminHttpApiHostModule).Assembly.GetName().Name,
            ContentRootPath = ResolveHostContentRootPath(),
            EnvironmentName = string.IsNullOrWhiteSpace(environmentName)
                ? Environments.Development
                : environmentName
        });

        Program.AddHostConfigurationDirectory(builder.Configuration, builder.Environment);
        builder.Configuration.AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: false);

        if (useAutofac)
        {
            builder.Host.UseAutofac();
        }

        if (configurationOverrides != null)
        {
            builder.Configuration.AddInMemoryCollection(configurationOverrides);
        }

        beforeAddApplication?.Invoke(builder);

        await builder.AddApplicationAsync<AbpAdminHttpApiHostModule>();

        return builder;
    }

    private static string ResolveHostContentRootPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "AbpAdmin.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory == null)
        {
            throw new DirectoryNotFoundException(
                $"Could not find AbpAdmin.slnx in any directory above '{AppContext.BaseDirectory}', " +
                "so the host content root cannot be located.");
        }

        return Path.Combine(directory.FullName, "framework-app", "AbpAdmin.HttpApi.Host");
    }
}
