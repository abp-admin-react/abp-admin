using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Shouldly;
using Volo.Abp.BlobStoring;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.Blobs;

public abstract class BlobProviderSwitchTests<TStartupModule> : AbpAdminApplicationTestBase<TStartupModule>
    where TStartupModule : IAbpModule
{
    private readonly IBlobContainer _blobContainer;

    protected BlobProviderSwitchTests()
    {
        _blobContainer = GetRequiredService<IBlobContainer>();
    }

    [Fact]
    public async Task Should_Save_And_Get_Blob_With_Default_Database_Provider()
    {
        var blobName = "test-blob-" + System.Guid.NewGuid().ToString("N");
        var content = "hello blob"u8.ToArray();

        await _blobContainer.SaveAsync(blobName, content, overrideExisting: true);

        var retrieved = await _blobContainer.GetAllBytesAsync(blobName);
        retrieved.ShouldBe(content);

        (await _blobContainer.ExistsAsync(blobName)).ShouldBeTrue();

        await _blobContainer.DeleteAsync(blobName);
        (await _blobContainer.ExistsAsync(blobName)).ShouldBeFalse();
    }

    [Fact]
    public void Blob_Options_Should_Bind_Default_Provider()
    {
        var options = GetRequiredService<IOptions<AbpAdminBlobStorageOptions>>().Value;

        options.Provider.ShouldBe("Database");
    }
}
