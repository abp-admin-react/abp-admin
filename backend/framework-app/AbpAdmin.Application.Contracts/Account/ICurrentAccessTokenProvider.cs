namespace AbpAdmin.Account;

public interface ICurrentAccessTokenProvider
{
    string? GetAccessToken();
}

public class NullCurrentAccessTokenProvider : ICurrentAccessTokenProvider
{
    public string? GetAccessToken() => null;
}
