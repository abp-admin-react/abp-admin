using System.Linq;

namespace AbpAdmin.Elasticsearch;

public class AbpAdminElasticsearchOptions
{
    public const string SectionName = "Elasticsearch";

    public const string DefaultLogDataStream = "logs-abpadmin-default";

    public bool IsEnabled { get; set; }

    public string Url { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string LogDataStream { get; set; } = DefaultLogDataStream;

    public bool IsUsable => IsEnabled && !string.IsNullOrWhiteSpace(Url);

    public static (string Type, string DataSet, string Namespace)? ParseLogDataStream(string? logDataStream)
    {
        if (string.IsNullOrWhiteSpace(logDataStream))
        {
            return null;
        }

        var parts = logDataStream.Split('-');
        if (parts.Length < 3 || parts.Any(string.IsNullOrEmpty))
        {
            return null;
        }

        return (parts[0], string.Join('-', parts[1..^1]), parts[^1]);
    }
}
