using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AbpAdmin.Imaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.BlobStoring;
using Volo.Abp.Content;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Identity;
using Volo.Abp.Imaging;
using Volo.Abp.Users;

namespace AbpAdmin.Profile;

/// <summary>上传、读取和删除当前用户的头像。</summary>
[Authorize]
public class ProfileAvatarAppService : AbpAdminAppService, IProfileAvatarAppService
{
    private readonly IImageContentValidator _imageContentValidator;
    private readonly IImageResizer _imageResizer;
    private readonly IImageCompressor _imageCompressor;
    private readonly IBlobContainer<AvatarContainer> _avatarContainer;
    private readonly IIdentityUserRepository _identityUserRepository;
    private readonly IImageProcessingThrottle _throttle;
    private readonly AbpAdminImagingOptions _options;

    public ProfileAvatarAppService(
        IImageContentValidator imageContentValidator,
        IImageResizer imageResizer,
        IImageCompressor imageCompressor,
        IBlobContainer<AvatarContainer> avatarContainer,
        IIdentityUserRepository identityUserRepository,
        IOptions<AbpAdminImagingOptions> options,
        IImageProcessingThrottle throttle)
    {
        _imageContentValidator = imageContentValidator;
        _imageResizer = imageResizer;
        _imageCompressor = imageCompressor;
        _avatarContainer = avatarContainer;
        _identityUserRepository = identityUserRepository;
        _throttle = throttle;
        _options = options.Value;
    }

    [Consumes("multipart/form-data")]
    public virtual async Task UploadAsync(UploadAvatarInput input)
    {
        var userId = CurrentUser.GetId();
        var extension = Path.GetExtension(input.File.FileName ?? string.Empty).ToLowerInvariant();

        if (input.File.ContentLength is > 0 && input.File.ContentLength > _options.AvatarMaxByteSize)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Imaging.AvatarTooLarge)
                .WithData("MaxSize", _options.AvatarMaxByteSize);
        }

        await using var buffer = new MemoryStream();
        await input.File.GetStream().LimitedCopyToAsync(buffer, _options.AvatarMaxByteSize);
        buffer.Seek(0, SeekOrigin.Begin);

        await _imageContentValidator.ValidateAsync(buffer, extension, _options.AvatarAllowedExtensions);

        if (!SkiaImageHeaderReader.TryReadInfo(buffer, out var sourceWidth, out var sourceHeight, out _) ||
            (long)sourceWidth * sourceHeight > _options.MaxPixelCount)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Imaging.InvalidImageContent)
                .WithData("Reason", $"PixelCount {sourceWidth}x{sourceHeight}");
        }

        var mimeType = ImageMimeTypes.GetMimeType(extension);

        var processed = await _throttle.ExecuteAsync(async ct =>
        {
            var resized = await _imageResizer.ResizeAsync(
                buffer,
                new ImageResizeArgs(_options.AvatarSize, _options.AvatarSize, ImageResizeMode.Crop),
                mimeType,
                ct);

            EnsureProcessed(resized.State);
            await using (resized.Result)
            {
                var compressed = await _imageCompressor.CompressAsync(resized.Result, mimeType, ct);
                EnsureProcessed(compressed.State);
                return compressed.Result;
            }
        });

        await using (processed)
        {
            var blobExtension = SkiaImageHeaderReader.TryReadInfo(processed, out _, out _, out var actualExtension) &&
                                actualExtension is not null
                ? actualExtension
                : ImageMimeTypes.NormalizeImageExtension(extension);

            await _avatarContainer.SaveAsync(AvatarBlobNames.ForUser(userId, blobExtension), processed, overrideExisting: true);

            foreach (var staleExtension in AvatarBlobNames.CandidateExtensions(_options).Where(e => e != blobExtension))
            {
                await _avatarContainer.DeleteAsync(AvatarBlobNames.ForUser(userId, staleExtension));
            }

            await SaveAvatarMetadataAsync(userId, blobExtension);
        }
    }

    public virtual async Task DeleteAsync()
    {
        var userId = CurrentUser.GetId();

        foreach (var extension in AvatarBlobNames.CandidateExtensions(_options))
        {
            await _avatarContainer.DeleteAsync(AvatarBlobNames.ForUser(userId, extension));
        }

        var user = await _identityUserRepository.GetAsync(userId);
        user.RemoveProperty(AbpAdminConsts.AvatarVersionPropertyName);
        user.RemoveProperty(AbpAdminConsts.AvatarBlobExtensionPropertyName);
        await _identityUserRepository.UpdateAsync(user);
    }

    public virtual async Task<IRemoteStreamContent?> GetAsync(Guid id)
    {
        if (id != CurrentUser.GetId())
        {
            throw new EntityNotFoundException(typeof(IdentityUser), id);
        }

        var user = await _identityUserRepository.FindAsync(id);
        if (user is null)
        {
            return null;
        }

        var storedExtension = user.GetProperty<string?>(AbpAdminConsts.AvatarBlobExtensionPropertyName, null);
        var found = await AvatarBlobReader.FindFirstAsync(_avatarContainer, _options, id, storedExtension);
        if (found is not null)
        {
            var extension = found.Value.Extension;
            var bytes = found.Value.Bytes;

            LazyServiceProvider.LazyGetService<IAvatarCachePolicyApplier>()
                ?.Apply(user.GetProperty<string?>(AbpAdminConsts.AvatarVersionPropertyName, null));

            return new RemoteStreamContent(
                new MemoryStream(bytes),
                fileName: $"avatar{extension}",
                contentType: ImageMimeTypes.GetMimeType(extension) ?? "application/octet-stream",
                readOnlyLength: bytes.Length);
        }

        return null;
    }

    public virtual async Task<AvatarInfoDto> GetMyAvatarInfoAsync()
    {
        var userId = CurrentUser.GetId();
        var user = await _identityUserRepository.FindAsync(userId);
        var version = user?.GetProperty<string?>(AbpAdminConsts.AvatarVersionPropertyName, null);

        return new AvatarInfoDto
        {
            AvatarUrl = version.IsNullOrWhiteSpace()
                ? null
                : $"/api/app/profile-avatar/{userId}?v={version}"
        };
    }

    private void EnsureProcessed(ImageProcessState state)
    {
        if (state == ImageProcessState.Unsupported)
        {
            Logger.LogWarning("Image provider returned Unsupported for a magic-bytes-validated avatar");
            throw new BusinessException(AbpAdminDomainErrorCodes.Imaging.InvalidImageContent)
                .WithData("Reason", "ProviderUnsupported");
        }
    }

    private async Task SaveAvatarMetadataAsync(Guid userId, string blobExtension)
    {
        var user = await _identityUserRepository.GetAsync(userId);
        user.SetProperty(AbpAdminConsts.AvatarVersionPropertyName, Guid.NewGuid().ToString("N")[..8]);
        user.SetProperty(AbpAdminConsts.AvatarBlobExtensionPropertyName, blobExtension);
        await _identityUserRepository.UpdateAsync(user);
    }
}
