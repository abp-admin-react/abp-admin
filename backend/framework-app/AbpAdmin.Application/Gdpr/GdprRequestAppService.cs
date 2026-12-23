using AbpAdmin.Grids;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AbpAdmin.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Auditing;
using Volo.Abp.Caching;
using Volo.Abp.Content;
using Volo.Abp.DistributedLocking;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace AbpAdmin.Gdpr;

/// <summary>用户只能请求和下载自己的个人数据。</summary>
[Authorize]
public class GdprRequestAppService : AbpAdminAppService, IGdprRequestAppService
{
    private readonly IRepository<GdprRequest, Guid> _gdprRequestRepository;
    private readonly IRepository<GdprInfo, Guid> _gdprInfoRepository;
    private readonly IDistributedEventBus _distributedEventBus;
    private readonly IDistributedCache<GdprDownloadTokenCacheItem, string> _downloadTokenCache;
    private readonly IdentityUserManager _userManager;
    private readonly AbpAdminGdprOptions _gdprOptions;
    private readonly IAbpDistributedLock _distributedLock;

    public GdprRequestAppService(
        IRepository<GdprRequest, Guid> gdprRequestRepository,
        IRepository<GdprInfo, Guid> gdprInfoRepository,
        IDistributedEventBus distributedEventBus,
        IDistributedCache<GdprDownloadTokenCacheItem, string> downloadTokenCache,
        IdentityUserManager userManager,
        IOptions<AbpAdminGdprOptions> gdprOptions,
        IAbpDistributedLock distributedLock)
    {
        _gdprRequestRepository = gdprRequestRepository;
        _gdprInfoRepository = gdprInfoRepository;
        _distributedEventBus = distributedEventBus;
        _downloadTokenCache = downloadTokenCache;
        _userManager = userManager;
        _gdprOptions = gdprOptions.Value;
        _distributedLock = distributedLock;
    }

    public virtual async Task<GdprRequestDto> CreateAsync()
    {
        if (!await IsNewRequestAllowedAsync())
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Gdpr.RequestIntervalNotElapsed)
                .WithData("RequestTimeInterval", _gdprOptions.RequestTimeInterval);
        }

        var request = new GdprRequest(
            GuidGenerator.Create(),
            CurrentTenant.Id,
            CurrentUser.GetId(),
            Clock.Now,
            _gdprOptions.MinutesForDataPreparation);

        await _gdprRequestRepository.InsertAsync(request, autoSave: true);

        await _distributedEventBus.PublishAsync(new GdprUserDataRequestedEto
        {
            TenantId = CurrentTenant.Id,
            RequestId = request.Id,
            UserId = CurrentUser.GetId()
        });

        return new GdprRequestDto
        {
            Id = request.Id,
            CreationTime = request.CreationTime,
            ReadyTime = request.ReadyTime
        };
    }

    public virtual async Task<bool> IsNewRequestAllowedAsync()
    {
        var queryable = await _gdprRequestRepository.GetQueryableAsync();
        var lastRequest = queryable
            .Where(x => x.UserId == CurrentUser.GetId())
            .OrderByDescending(x => x.CreationTime)
            .FirstOrDefault();

        if (lastRequest == null)
        {
            return true;
        }

        return lastRequest.CreationTime.Add(_gdprOptions.RequestTimeInterval) <= Clock.Now;
    }

    public virtual async Task<PagedResultDto<GdprRequestDto>> QueryAsync(GridQueryInput input)
    {
        var userId = CurrentUser.GetId();
        var now = Clock.Now;
        var rows = (await _gdprRequestRepository.GetQueryableAsync()).Where(x => x.UserId == userId);
        var grid = new GridQueryDefinition<GdprRequest>()
            .SearchableField("id", x => x.Id)
            .Field("creationTime", x => x.CreationTime)
            .Field("readyTime", x => x.ReadyTime)
            .Field("ready", x => x.ReadyTime <= now);
        var page = await grid.ReadPageAsync(rows, input, AsyncExecuter, "creationTime", true, x => x.Id,
            x => new GdprRequestDto { Id = x.Id, CreationTime = x.CreationTime, ReadyTime = x.ReadyTime });
        return new PagedResultDto<GdprRequestDto>(page.TotalCount, page.Items);
    }

    public virtual async Task<PagedResultDto<GdprRequestDto>> GetListAsync(PagedAndSortedResultRequestDto input)
    {
        var queryable = await _gdprRequestRepository.GetQueryableAsync();
        var query = queryable.Where(x => x.UserId == CurrentUser.GetId());

        var totalCount = await AsyncExecuter.CountAsync(query);
        var items = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime)
                 .Skip(input.SkipCount)
                 .Take(input.MaxResultCount));

        return new PagedResultDto<GdprRequestDto>(
            totalCount,
            items.Select(x => new GdprRequestDto
            {
                Id = x.Id,
                CreationTime = x.CreationTime,
                ReadyTime = x.ReadyTime
            }).ToList());
    }

    public virtual async Task<string> GetDownloadTokenAsync(Guid requestId)
    {
        var request = await _gdprRequestRepository.GetAsync(requestId);

        if (request.UserId != CurrentUser.GetId())
        {
            throw new EntityNotFoundException(typeof(GdprRequest), requestId);
        }

        var token = CreateDownloadToken();

        await _downloadTokenCache.SetAsync(
            token,
            new GdprDownloadTokenCacheItem(requestId, CurrentUser.GetId()),
            new Microsoft.Extensions.Caching.Distributed.DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = _gdprOptions.DownloadTokenExpiration
            });

        return token;
    }

    protected static string CreateDownloadToken()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    }

    [RemoteService(false)]
    [AllowAnonymous]
    [DisableAuditing]
    [OperationRateLimiting(OperationRateLimitingPolicyNames.GdprDownload)]
    public virtual async Task<IRemoteStreamContent> DownloadAsync(Guid requestId, [RateLimitingParameter] string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxDownloadTokenLength || token.Length < 64)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Gdpr.InvalidDownloadToken);
        }

        var peeked = await _downloadTokenCache.GetAsync(token);
        if (peeked == null || peeked.RequestId != requestId)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Gdpr.InvalidDownloadToken);
        }

        var request = await _gdprRequestRepository.FindAsync(requestId);
        if (request == null || request.ReadyTime > Clock.Now)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Gdpr.DataNotReady);
        }

        var queryable = await _gdprInfoRepository.GetQueryableAsync();
        var infos = await AsyncExecuter.ToListAsync(
            queryable.Where(x => x.RequestId == requestId));

        if (infos.Count == 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Gdpr.DataNotReady);
        }

        var cacheItem = await ConsumeDownloadTokenAsync(requestId, token);

        Logger.LogInformation("GDPR 个人数据下载：userId={UserId}, requestId={RequestId}", cacheItem.UserId, requestId);

        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var info in infos)
            {
                var entry = archive.CreateEntry($"{info.Provider}.json");
                await using var entryStream = entry.Open();
                await using var writer = new StreamWriter(entryStream);
                await writer.WriteAsync(info.Data);
            }
        }

        stream.Seek(0, SeekOrigin.Begin);
        return new RemoteStreamContent(
            stream,
            $"personal-data-{requestId:N}.zip",
            "application/zip",
            stream.Length);
    }

    protected const int MaxDownloadTokenLength = 128;

    protected virtual async Task<GdprDownloadTokenCacheItem> ConsumeDownloadTokenAsync(Guid requestId, string token)
    {
        await using var handle = await _distributedLock.TryAcquireAsync(
            $"gdpr:download-token:{token}",
            TimeSpan.FromSeconds(10));

        if (handle == null)
        {
            throw new AbpException($"获取 GDPR 下载 token 消费锁超时：{token.AsSpan(0, 8).ToString()}…");
        }

        var cacheItem = await _downloadTokenCache.GetAsync(token);
        if (cacheItem == null)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Gdpr.InvalidDownloadToken);
        }

        if (cacheItem.RequestId != requestId)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Gdpr.InvalidDownloadToken);
        }

        await _downloadTokenCache.RemoveAsync(token);

        return cacheItem;
    }

    // 外部约束：ABP 动态接口可能无法绑定 DELETE 请求体。修改风险：移除显式控制器会使服务收不到确认密码。
    [RemoteService(false)]
    [Volo.Abp.Uow.UnitOfWork(isTransactional: true)]
    public virtual Task DeleteCurrentUserAccountAsync(DeleteAccountInput input) =>
        Identity.IdentityUserUpdateTransaction.RunAsync(UnitOfWorkManager, () => DeleteEmployeeAsync(input));

    private async Task DeleteEmployeeAsync(DeleteAccountInput input)
    {
        var id = Identity.EmployeeSessionGuard.RequireDirectSignIn(CurrentUser);
        if (await LazyServiceProvider.LazyGetRequiredService<Identity.EmployeeRegistry>().IsBuiltInAsync(id))
            throw new BusinessException(ClientErrors.ClientErrorCodes.Forbidden);
        var user = await _userManager.GetByIdAsync(id);

        if (!await _userManager.CheckPasswordAsync(user, input.Password))
        {
            throw new UserFriendlyException(L["AbpAdmin:Gdpr:IncorrectPassword"], code: AbpAdminDomainErrorCodes.Gdpr.IncorrectPassword);
        }

        Logger.LogWarning("GDPR 账户删除请求：userId={UserId}, userName={UserName}", user.Id, user.UserName);

        await _distributedEventBus.PublishAsync(new GdprUserDataDeletionRequestedEto
        {
            TenantId = CurrentTenant.Id,
            UserId = CurrentUser.GetId()
        });
    }
}
