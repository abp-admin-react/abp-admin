using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Serilog.Core;
using Serilog.Events;

namespace AbpAdmin.SignalR;

public class SignalRQueryStringSanitizingEnricher : ILogEventEnricher
{
    private const string HubPathPrefix = "/signalr-hubs";

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (!logEvent.Properties.TryGetValue("Path", out var pathValue) ||
            pathValue is not ScalarValue { Value: string path } ||
            !path.StartsWith(HubPathPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!logEvent.Properties.TryGetValue("QueryString", out var queryValue) ||
            queryValue is not ScalarValue { Value: string queryString } ||
            !queryString.Contains("access_token", StringComparison.Ordinal))
        {
            return;
        }

        var query = QueryHelpers.ParseQuery(queryString);
        query.Remove("access_token");

        logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(
            "QueryString",
            QueryString.Create(
                    query.SelectMany(kv => kv.Value.Select(v => new KeyValuePair<string, string?>(kv.Key, v))))
                .Value));
    }
}
