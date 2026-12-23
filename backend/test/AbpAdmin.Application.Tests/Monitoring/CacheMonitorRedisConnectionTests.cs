using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace AbpAdmin.Monitoring;

public class CacheMonitorRedisConnectionTests
{
    private static CacheMonitorRedisConnection ConnectionWith(string configuration) =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Redis:IsEnabled"] = "true",
                ["Redis:Configuration"] = configuration,
            }).Build());

    [Fact]
    public async Task Fails_Fast_Even_When_String_Opts_Out_Via_AbortConnectFalse()
    {
        var connection = ConnectionWith("127.0.0.1:1,abortConnect=false");

        await Should.ThrowAsync<Exception>(() => connection.GetMultiplexerAsync());
    }
}
