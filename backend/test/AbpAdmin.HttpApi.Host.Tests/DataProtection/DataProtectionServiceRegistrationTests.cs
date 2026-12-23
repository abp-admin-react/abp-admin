using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Reflection;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AbpAdmin.DataProtection;

public class DataProtectionServiceRegistrationTests
{
    private static readonly KeyValuePair<string, string?>[] RedisEnabledConfiguration =
    [
        new("Redis:IsEnabled", "true"),
        new("Redis:Configuration", "127.0.0.1:1")
    ];

    [Fact]
    public void Key_Name_Isolates_Environments()
    {
        AbpAdminHttpApiHostModule.BuildDataProtectionKeyName("Development", null)
            .ShouldBe("AbpAdmin:DataProtection-Keys:Development");
        AbpAdminHttpApiHostModule.BuildDataProtectionKeyName("Production", null)
            .ShouldBe("AbpAdmin:DataProtection-Keys:Production");
    }

    [Fact]
    public void Key_Name_Appends_The_Instance_Discriminator_When_Configured()
    {
        AbpAdminHttpApiHostModule.BuildDataProtectionKeyName("Production", "shop-a")
            .ShouldBe("AbpAdmin:DataProtection-Keys:Production:shop-a");
        AbpAdminHttpApiHostModule.BuildDataProtectionKeyName("Production", "  ")
            .ShouldBe("AbpAdmin:DataProtection-Keys:Production");
    }

    [Fact]
    public void Instance_Discriminator_Is_Trimmed_And_Optional()
    {
        AbpAdminHttpApiHostModule.GetInstanceDiscriminator(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["App:InstanceDiscriminator"] = " shop-a " })!
                .Build())
            .ShouldBe("shop-a");
        AbpAdminHttpApiHostModule.GetInstanceDiscriminator(new ConfigurationBuilder().Build())
            .ShouldBeNull();
    }

    [Fact]
    public async Task Redis_Enabled_Switches_Key_Repository_To_Redis()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync(RedisEnabledConfiguration);
        await using var provider = services.BuildServiceProvider();

        var repository = provider.GetRequiredService<IOptions<KeyManagementOptions>>()
            .Value.XmlRepository;

        repository.ShouldNotBeNull();
        repository.GetType().Name.ShouldBe("RedisXmlRepository");

        var keyField = repository.GetType().GetField("_key", BindingFlags.NonPublic | BindingFlags.Instance);
        keyField.ShouldNotBeNull();
        keyField.GetValue(repository)!.ToString().ShouldBe(
            AbpAdminHttpApiHostModule.BuildDataProtectionKeyName("Development", null));

        provider.GetRequiredService<IOptions<DataProtectionOptions>>()
            .Value.ApplicationDiscriminator.ShouldBe("AbpAdmin");
    }

    [Fact]
    public async Task Configured_Certificate_Switches_On_At_Rest_Encryption()
    {
        using var rsa = RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest(
            new System.Security.Cryptography.X509Certificates.X500DistinguishedName("CN=AbpAdmin-DP-Test"),
            rsa,
            HashAlgorithmName.SHA256,
            System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(10));
        var pfxPath = Path.Combine(Path.GetTempPath(), $"abpadmin-dp-test-{Guid.NewGuid():N}.pfx");
        File.WriteAllBytes(pfxPath, certificate.Export(
            System.Security.Cryptography.X509Certificates.X509ContentType.Pfx, "test-password"));
        try
        {
            var services = await HostUnderTest.CreateServiceCollectionAsync(
            [
                .. RedisEnabledConfiguration,
                new KeyValuePair<string, string?>("DataProtection:CertificatePath", pfxPath),
                new KeyValuePair<string, string?>("DataProtection:CertificatePassword", "test-password"),
            ]);
            await using var provider = services.BuildServiceProvider();

            var options = provider.GetRequiredService<IOptions<KeyManagementOptions>>().Value;
            options.XmlRepository.ShouldNotBeNull();
            options.XmlRepository.GetType().Name.ShouldBe("RedisXmlRepository");
            options.XmlEncryptor.ShouldNotBeNull();
            options.XmlEncryptor.GetType().Name.ShouldContain("CertificateXmlEncryptor");
        }
        finally
        {
            File.Delete(pfxPath);
        }
    }

    [Fact]
    public async Task Redis_Disabled_As_Shipped_Keeps_Repository_Off_Redis()
    {
        var services = await HostUnderTest.CreateServiceCollectionAsync();
        await using var provider = services.BuildServiceProvider();

        var repository = provider.GetRequiredService<IOptions<KeyManagementOptions>>()
            .Value.XmlRepository;

        repository?.GetType().Name.ShouldNotBe("RedisXmlRepository");
    }
}
