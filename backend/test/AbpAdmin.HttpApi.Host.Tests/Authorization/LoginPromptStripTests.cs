using AbpAdmin.Pages.Account;
using Shouldly;
using Xunit;

namespace AbpAdmin.Authorization;

public class LoginPromptStripTests
{
    [Theory]
    [InlineData("https://host/connect/authorize?client_id=x&state=abc", "https://host/connect/authorize?client_id=x&state=abc")]
    [InlineData("https://host/connect/authorize", "https://host/connect/authorize")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Without_Prompt_Returns_Url_Unchanged(string? url, string expected)
    {
        AbpAdminLoginModel.StripPromptFromUrl(url).ShouldBe(expected);
    }

    [Fact]
    public void Strips_Trailing_Prompt()
    {
        var stripped = AbpAdminLoginModel.StripPromptFromUrl(
            "https://host/connect/authorize?client_id=x&state=abc&prompt=login");
        stripped.ShouldBe("https://host/connect/authorize?client_id=x&state=abc");
    }

    [Fact]
    public void Strips_Leading_Prompt()
    {
        var stripped = AbpAdminLoginModel.StripPromptFromUrl(
            "https://host/connect/authorize?prompt=login&client_id=x");
        stripped.ShouldBe("https://host/connect/authorize?client_id=x");
    }

    [Fact]
    public void Strips_Middle_Prompt_With_Separator_Collapse()
    {
        var stripped = AbpAdminLoginModel.StripPromptFromUrl(
            "https://host/connect/authorize?client_id=x&prompt=login&state=abc");
        stripped.ShouldBe("https://host/connect/authorize?client_id=x&state=abc");
    }

    [Fact]
    public void Strips_Prompt_As_Only_Parameter()
    {
        var stripped = AbpAdminLoginModel.StripPromptFromUrl("https://host/connect/authorize?prompt=login");
        stripped.ShouldBe("https://host/connect/authorize");
    }

    [Fact]
    public void Strips_All_Prompt_Values_Case_Insensitively()
    {
        var stripped = AbpAdminLoginModel.StripPromptFromUrl(
            "https://host/connect/authorize?Prompt=login&client_id=x&prompt=consent");
        stripped.ShouldBe("https://host/connect/authorize?client_id=x");
    }

    [Fact]
    public void Keeps_Encoded_Values_Intact_No_Decode_Reencode()
    {
        var stripped = AbpAdminLoginModel.StripPromptFromUrl(
            "https://host/connect/authorize?state=a%2Fb%2Bc%3Dd&prompt=login&scope=openid");
        stripped.ShouldBe("https://host/connect/authorize?state=a%2Fb%2Bc%3Dd&scope=openid");
    }
}
