using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AbpAdmin.Profile;
using Volo.Abp.BlobStoring;

namespace AbpAdmin.Imaging;

public static class AvatarBlobReader
{
    public static async Task<(string Extension, byte[] Bytes)?> FindFirstAsync(
        IBlobContainer<AvatarContainer> container,
        AbpAdminImagingOptions options,
        Guid userId,
        string? storedExtension)
    {
        var candidates = new List<string>();
        if (!storedExtension.IsNullOrWhiteSpace())
        {
            candidates.Add(storedExtension);
        }

        foreach (var candidate in AvatarBlobNames.CandidateExtensions(options))
        {
            if (candidate != storedExtension)
            {
                candidates.Add(candidate);
            }
        }

        foreach (var extension in candidates)
        {
            var blobName = AvatarBlobNames.ForUser(userId, extension);
            if (!await container.ExistsAsync(blobName))
            {
                continue;
            }

            return (extension, await container.GetAllBytesAsync(blobName));
        }

        return null;
    }
}
