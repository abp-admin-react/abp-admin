using Shouldly;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Domains;

public class PostgresStartupPreflightPlaceholderTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Null_Or_Whitespace_Is_Unconfigured(string? connectionString)
    {
        PostgresStartupPreflight.IsUnconfiguredPlaceholder(connectionString).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Host=localhost;Port=5432;Database=abpadmin;Username=postgres;Password=CHANGE_ME")]
    [InlineData("Host=localhost;Password=change_me")]
    [InlineData("CHANGE_ME")]
    [InlineData("Host=db.local;Username=app;Password=x" + "CHANGE_ME" + "y")]
    public void Placeholder_Marker_Anywhere_Is_Unconfigured(string connectionString)
    {
        PostgresStartupPreflight.IsUnconfiguredPlaceholder(connectionString).ShouldBeTrue();
    }

    [Fact]
    public void Real_Connection_String_Is_Configured()
    {
        PostgresStartupPreflight.IsUnconfiguredPlaceholder(
                "Host=192.168.10.250;Port=5432;Database=abp_test2;Username=abp_test2;Password=s3cret")
            .ShouldBeFalse();
    }

    [Fact]
    public void Real_Password_Containing_Lookalike_But_Not_Marker_Is_Configured()
    {
        PostgresStartupPreflight.IsUnconfiguredPlaceholder(
                "Host=db;Password=My changeme pass")
            .ShouldBeFalse();
    }
}
