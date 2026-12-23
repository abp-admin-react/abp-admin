using System;
using System.Threading.Tasks;
using AbpAdmin.Imaging;
using AbpAdmin.Profile;
using Microsoft.Extensions.Options;
using Volo.Abp.BlobStoring;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Identity;
using Volo.Abp.Json;
using Volo.Abp.Uow;

namespace AbpAdmin.Gdpr.Providers;

public class ProfileAvatarGdprDataProvider(
    IBlobContainer<AvatarContainer> avatarContainer,
    IIdentityUserRepository userRepository,
    IDistributedEventBus distributedEventBus,
    IJsonSerializer jsonSerializer,
    IOptions<AbpAdminImagingOptions> options) :
    IDistributedEventHandler<GdprUserDataRequestedEto>,
    ITransientDependency
{
    public const string ProviderName = "ProfileAvatar";

    private readonly AbpAdminImagingOptions _options = options.Value;

    [UnitOfWork]
    public virtual async Task HandleEventAsync(GdprUserDataRequestedEto eventData)
    {
        var user = await userRepository.FindAsync(eventData.UserId);
        if (user == null)
        {
            return;
        }

        var storedExtension = user.GetProperty<string?>(AbpAdminConsts.AvatarBlobExtensionPropertyName, null);
        var found = await AvatarBlobReader.FindFirstAsync(avatarContainer, _options, eventData.UserId, storedExtension);

        var payload = new
        {
            HasAvatar = found is not null,
            ContentType = found == null
                ? null
                : ImageMimeTypes.GetMimeType(found.Value.Extension),
            Base64 = found == null ? null : Convert.ToBase64String(found.Value.Bytes)
        };

        await distributedEventBus.PublishAsync(eventData.Prepared(ProviderName, jsonSerializer.Serialize(payload)));
    }
}

