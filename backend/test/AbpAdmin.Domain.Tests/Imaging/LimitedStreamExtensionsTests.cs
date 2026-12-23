using System.IO;
using System.Threading.Tasks;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace AbpAdmin.Imaging;

public class LimitedStreamExtensionsTests
{
    [Fact]
    public async Task Should_Copy_Fully_When_Under_Limit()
    {
        var source = new MemoryStream(new byte[1000]);
        var destination = new MemoryStream();

        await source.LimitedCopyToAsync(destination, 2000);

        destination.Length.ShouldBe(1000);
    }

    [Fact]
    public async Task Should_Copy_Fully_When_Exactly_At_Limit()
    {
        var source = new MemoryStream(new byte[2000]);
        var destination = new MemoryStream();

        await source.LimitedCopyToAsync(destination, 2000);

        destination.Length.ShouldBe(2000);
    }

    [Fact]
    public async Task Should_Throw_Early_When_Over_Limit_Without_Reading_Whole_Stream()
    {
        var source = new MemoryStream(new byte[6 * 1024 * 1024]);
        var destination = new MemoryStream();
        var maxBytes = 5L * 1024 * 1024;

        var exception = await Should.ThrowAsync<BusinessException>(
            source.LimitedCopyToAsync(destination, maxBytes));

        exception.Code.ShouldBe(AbpAdminDomainErrorCodes.Imaging.AvatarTooLarge);
        destination.Length.ShouldBeLessThanOrEqualTo(maxBytes);
        source.Position.ShouldBeLessThan(source.Length);
    }
}
