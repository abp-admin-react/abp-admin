using System.Collections.Generic;
using AbpAdmin.Collection.Chain;
using Microsoft.AspNetCore.WebUtilities;
using Shouldly;
using Xunit;

namespace AbpAdmin.Collection;

public class EtherscanUrlShapeTests
{
    [Theory]
    [MemberData(nameof(Cases))]
    public void Url_Always_Has_Transfer_Query_And_Preserves_Explicit_Fields(string endpoint, string expectedPrefix)
    {
        var url = AnkrBscChainGateway.BuildEtherscanUrl(endpoint, "&contractaddress=0xc&page=1");
        url.ShouldStartWith(expectedPrefix);
        var query = QueryHelpers.ParseQuery(new System.Uri(url).Query);
        query["chainid"].ToString().ShouldBe("56");
        query["module"].ToString().ShouldBe("account");
        query["action"].ToString().ShouldBe("tokentx");
        url.ShouldEndWith("&contractaddress=0xc&page=1");
        url.ShouldNotContain("api&");
    }

    public static IEnumerable<object[]> Cases()
    {
        yield return new object[]
        {
            "https://api.etherscan.io/v2/api",
            "https://api.etherscan.io/v2/api?chainid=56",
        };
        yield return new object[]
        {
            "https://api.etherscan.io/v2/api?apikey=ABC123",
            "https://api.etherscan.io/v2/api?apikey=ABC123&chainid=56",
        };
        yield return new object[]
        {
            "https://api.etherscan.io/v2/api?chainid=56",
            "https://api.etherscan.io/v2/api?chainid=56&module=account&action=tokentx&contractaddress=",
        };
        yield return new object[]
        {
            "https://api.etherscan.io/v2/api?foo=1",
            "https://api.etherscan.io/v2/api?foo=1&chainid=56&module=account&action=tokentx&contractaddress=",
        };
        yield return new object[]
        {
            "https://api.etherscan.io/v2/api?CHAINID=56&ACTION=tokentx&module=account&apikey=ABC123",
            "https://api.etherscan.io/v2/api?CHAINID=56&ACTION=tokentx&module=account&apikey=ABC123&contractaddress=",
        };
    }
}
