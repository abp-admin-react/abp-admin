using System;
using Serilog.Core;
using Serilog.Events;

namespace AbpAdmin.Logging;

public class LogUniqueIdEnricher : ILogEventEnricher
{
    public const string PropertyName = "LogUniqueId";

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(
            PropertyName, Guid.NewGuid().ToString("N")[..12]));
    }
}
