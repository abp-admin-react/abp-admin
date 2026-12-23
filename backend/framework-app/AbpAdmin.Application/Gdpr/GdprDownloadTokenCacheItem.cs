using System;

namespace AbpAdmin.Gdpr;

[Serializable]
public class GdprDownloadTokenCacheItem
{
    public Guid RequestId { get; set; }

    public Guid UserId { get; set; }

    public GdprDownloadTokenCacheItem()
    {
    }

    public GdprDownloadTokenCacheItem(Guid requestId, Guid userId)
    {
        RequestId = requestId;
        UserId = userId;
    }
}
