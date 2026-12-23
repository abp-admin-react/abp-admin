using System;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Volo.Abp;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Account;

public class PasswordlessMagicLinkUrlBuilder : ITransientDependency
{
    private readonly IConfiguration _configuration;

    public PasswordlessMagicLinkUrlBuilder(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public virtual string BuildLoginUrl(string magicLinkToken, string email, string? tenantName)
    {
        var spaUrl = _configuration["App:SpaUrl"];
        if (spaUrl.IsNullOrWhiteSpace())
        {
            spaUrl = _configuration["App:SelfUrl"];
        }

        if (spaUrl.IsNullOrWhiteSpace())
        {
            throw new AbpException("App:SpaUrl / App:SelfUrl 均未配置，无法构造 Magic Link 登录地址");
        }

        return Format(spaUrl, magicLinkToken, email, tenantName);
    }

    public static string Format(string spaUrlTemplate, string magicLinkToken, string email, string? tenantName)
    {
        var baseUrl = tenantName.IsNullOrWhiteSpace()
            ? Regex.Replace(spaUrlTemplate, @"\{0\}\.?", string.Empty)
            : spaUrlTemplate.Replace("{0}", Uri.EscapeDataString(tenantName));

        return $"{baseUrl.TrimEnd('/')}/user/login" +
               $"?magicLinkToken={Uri.EscapeDataString(magicLinkToken)}" +
               $"&email={Uri.EscapeDataString(email)}" +
               (tenantName.IsNullOrWhiteSpace() ? string.Empty : $"&tenant={Uri.EscapeDataString(tenantName)}");
    }
}
