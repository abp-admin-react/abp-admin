using AbpAdmin.Elasticsearch;
using Xunit;

namespace AbpAdmin.Storage.Tests.Elasticsearch;

public class AbpAdminElasticsearchOptionsTests
{
    [Theory]
    [InlineData("logs-abpadmin-default", "logs", "abpadmin", "default")]
    [InlineData("logs-my-app-prod", "logs", "my-app", "prod")]
    public void ParseLogDataStream_Should_Parse_Three_Segment_Names(
        string input, string expectedType, string expectedDataSet, string expectedNamespace)
    {
        var parsed = AbpAdminElasticsearchOptions.ParseLogDataStream(input);

        Assert.NotNull(parsed);
        Assert.Equal((expectedType, expectedDataSet, expectedNamespace), parsed!.Value);
    }

    [Theory]
    [InlineData("logs-default")]
    [InlineData("logs")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("logs--default")]
    public void ParseLogDataStream_Should_Reject_Invalid_Names(string input)
    {
        Assert.Null(AbpAdminElasticsearchOptions.ParseLogDataStream(input));
    }

    [Fact]
    public void ParseLogDataStream_Should_Accept_Null_As_Invalid()
    {
        Assert.Null(AbpAdminElasticsearchOptions.ParseLogDataStream(null));
    }

    [Fact]
    public void IsUsable_Should_Require_Enabled_And_Url()
    {
        Assert.False(new AbpAdminElasticsearchOptions { IsEnabled = true }.IsUsable);
        Assert.False(new AbpAdminElasticsearchOptions { Url = "http://es:9200" }.IsUsable);
        Assert.True(new AbpAdminElasticsearchOptions { IsEnabled = true, Url = "http://es:9200" }.IsUsable);
    }
}
