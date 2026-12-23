using System.Threading.Tasks;

namespace AbpAdmin.OpenIddict;

public interface IOpenIddictTokenExchanger
{
    Task<GenerateAccessTokenResultDto> ExchangeAsync(string clientId, string clientSecret, string[] scopes);
}
