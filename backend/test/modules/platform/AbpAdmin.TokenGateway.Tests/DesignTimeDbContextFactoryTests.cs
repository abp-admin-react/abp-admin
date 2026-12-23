using AbpAdmin.TokenGateway.Data;
using Shouldly;
using Xunit;

namespace AbpAdmin.TokenGateway;

public class DesignTimeDbContextFactoryTests
{
    [Fact]
    public void TokenGateway_Factory_Resolves_Configuration_Without_Path_Rot()
    {
        Should.NotThrow(() => new TokenGatewayDbContextFactory().CreateDbContext(Array.Empty<string>()));
    }
}
