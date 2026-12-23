using Volo.Abp.DependencyInjection;
using Volo.Abp.Security.Encryption;

namespace AbpAdmin.Tenants;

public class TenantConnectionStringProtector : ITransientDependency
{
    public const string Mask = "********";

    private readonly IStringEncryptionService _encryptionService;

    public TenantConnectionStringProtector(IStringEncryptionService encryptionService)
    {
        _encryptionService = encryptionService;
    }

    public virtual string Encrypt(string connectionString)
    {
        return _encryptionService.Encrypt(connectionString)!;
    }

    public virtual string DecryptOrPlain(string storedValue)
    {
        try
        {
            return _encryptionService.Decrypt(storedValue) ?? storedValue;
        }
        catch
        {
            return storedValue;
        }
    }

    public static bool IsMaskOrEmpty(string? value)
    {
        return string.IsNullOrWhiteSpace(value) || value == Mask;
    }
}
