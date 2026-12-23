using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Threading;
using Npgsql;
using Respawn;
using Respawn.Graph;
using Testcontainers.PostgreSql;

namespace AbpAdmin;

public static class AbpAdminTestPg
{
    private const string DefaultImage = "postgres:16";

    private static readonly string? DedicatedTestServer = Environment.GetEnvironmentVariable("ABPADMIN_TEST_PG_ADMIN_CONNECTION");
    private static readonly string DatabasePrefix = string.IsNullOrWhiteSpace(DedicatedTestServer)
        ? "abpadmin_"
        : "abpadmin_" + Guid.NewGuid().ToString("N")[..16] + "_";

    static AbpAdminTestPg()
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    }

    private static readonly Lazy<PostgreSqlContainer> Container =
        new(StartContainer, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private static readonly ConcurrentDictionary<string, TestPgDatabase> Databases = new(StringComparer.Ordinal);

    private static readonly ConcurrentDictionary<string, string> DatabaseOwners = new(StringComparer.Ordinal);

    public static string ContainerConnectionString => string.IsNullOrWhiteSpace(DedicatedTestServer)
        ? Container.Value.GetConnectionString()
        : DedicatedTestServer;

    public static string? LastContainerStartError { get; private set; }

    public static void TrySetHostOverrideEnvVar()
    {
        var existing = Environment.GetEnvironmentVariable(RequiresHostDatabaseFactAttribute.OverrideEnvVar);
        if (!string.IsNullOrWhiteSpace(existing))
        {
            return;
        }

        try
        {
            Environment.SetEnvironmentVariable(
                RequiresHostDatabaseFactAttribute.OverrideEnvVar, ContainerConnectionString);
        }
        catch (Exception ex)
        {
            LastContainerStartError = ex.Message;
            Console.Error.WriteLine(
                "[AbpAdminTestPg] 宿主覆盖环境变量设置失败（真库用例将被跳过）：" + ex.Message);
        }
    }

    public static TestPgDatabase GetDatabase(Assembly forAssembly)
    {
        var name = DatabaseName(forAssembly);
        var database = Databases.GetOrAdd(name, _ =>
        {
            Gate.Wait();
            try
            {
                CreateDatabase(name);
                return new TestPgDatabase(name, ConnectionStringTo(name));
            }
            finally
            {
                Gate.Release();
            }
        });

        var owner = DatabaseOwners.GetOrAdd(name, _ => forAssembly.FullName ?? forAssembly.GetName().Name ?? "?");
        if (!string.Equals(owner, forAssembly.FullName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"测试库名冲突：程序集 {forAssembly.FullName} 与 {owner} 的净化名截断后同为 \"{name}\"。" +
                "共享库会让两个程序集的 Respawn 清表互相干扰——请缩短程序集名后重试。");
        }

        return database;
    }

    public static void Reset(Assembly forAssembly)
    {
        if (!Databases.TryGetValue(DatabaseName(forAssembly), out var database))
        {
            return;
        }

        database.Reset();
    }

    private static string DatabaseName(Assembly assembly)
    {
        var sanitized = (assembly.GetName().Name ?? "tests").ToLowerInvariant();
        sanitized = new string(sanitized.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        var name = DatabasePrefix + sanitized;
        return name[..Math.Min(63, name.Length)];
    }

    private static string ConnectionStringTo(string database)
    {
        var builder = new NpgsqlConnectionStringBuilder(ContainerConnectionString)
        {
            Database = database,
        };
        return builder.ConnectionString;
    }

    private static void CreateDatabase(string database)
    {
        using var connection = new NpgsqlConnection(ContainerConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE \"{database}\"";
        try
        {
            command.ExecuteNonQuery();
        }
        catch (PostgresException e) when (string.IsNullOrWhiteSpace(DedicatedTestServer) && e.SqlState == PostgresErrorCodes.DuplicateDatabase)
        {
        }
    }

    private static PostgreSqlContainer StartContainer()
    {
        var image = Environment.GetEnvironmentVariable("ABPADMIN_TEST_PG_IMAGE");
        var container = new PostgreSqlBuilder(string.IsNullOrWhiteSpace(image) ? DefaultImage : image!)
            .Build();
        try
        {
            container.StartAsync().GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
            throw new InvalidOperationException(
                "启动测试用 PostgreSQL 容器失败——本仓后端测试依赖 Docker（Testcontainers）。" +
                "请确认 Docker 已安装且守护进程在运行；镜像默认 postgres:16，可用环境变量 " +
                "ABPADMIN_TEST_PG_IMAGE 覆盖。", e);
        }

        return container;
    }
}

public sealed class TestPgDatabase
{
    private readonly ConcurrentDictionary<string, byte?> _migrated = new(StringComparer.Ordinal);
    private readonly object _migrateGate = new();
    private Lazy<Respawner> _respawner;

    internal TestPgDatabase(string name, string connectionString)
    {
        Name = name;
        ConnectionString = connectionString;
        _respawner = NewRespawnerLazy(connectionString);
    }

    public string Name { get; }

    public string ConnectionString { get; }

    public void MigrateOnce(string key, Action migrate)
    {
        if (_migrated.ContainsKey(key))
        {
            return;
        }

        lock (_migrateGate)
        {
            if (_migrated.ContainsKey(key))
            {
                return;
            }

            migrate();
            _migrated[key] = default;
            _respawner = NewRespawnerLazy(ConnectionString);
        }
    }

    public void Reset()
    {
        using var connection = new NpgsqlConnection(ConnectionString);
        connection.Open();
        _respawner.Value.ResetAsync(connection).GetAwaiter().GetResult();
    }

    private static Lazy<Respawner> NewRespawnerLazy(string connectionString) =>
        new(() =>
        {
            using var connection = new NpgsqlConnection(connectionString);
            connection.Open();
            return Respawner.CreateAsync(connection, new RespawnerOptions
            {
                TablesToIgnore = LoadHistoryTables(connection),
            }).GetAwaiter().GetResult();
        });

    private static Table[] LoadHistoryTables(NpgsqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema NOT IN ('pg_catalog', 'information_schema')
              AND table_name LIKE '%EFMigrationsHistory'
            ORDER BY table_name
            """;
        var names = new System.Collections.Generic.List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names.Count == 0
            ? new Table[] { "__EFMigrationsHistory" }
            : names.Select(n => new Table(n)).ToArray();
    }
}
