using System;

namespace AbpAdmin.EntityFrameworkCore;

public static class MigrationHistorySchemaResolver
{
    public const string DefaultSchema = "public";

    public static (string Schema, string BaseConnectionString) Resolve(string connectionString)
    {
        var schema = DefaultSchema;
        var baseConn = connectionString ?? string.Empty;

        var keyIndex = baseConn.IndexOf("SearchPath=", StringComparison.OrdinalIgnoreCase);
        if (keyIndex >= 0)
        {
            var valueStart = keyIndex + "SearchPath=".Length;
            var end = baseConn.IndexOf(';', valueStart);
            var raw = end < 0 ? baseConn[valueStart..] : baseConn[valueStart..end];
            if (!string.IsNullOrWhiteSpace(raw))
            {
                schema = raw.Split(',')[0].Trim();
            }

            baseConn = (baseConn[..keyIndex] + (end < 0 ? string.Empty : baseConn[end..])).TrimEnd(';');
        }

        return (schema, baseConn);
    }
}
