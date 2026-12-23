using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EasyAbp.NotificationService.Notifications;
using EasyAbp.NotificationService.Provider.Mailing;
using EasyAbp.NotificationService.Provider.Sms;
using Volo.Abp;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Json;
using Volo.Abp.Linq;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace AbpAdmin.Notifications;

public class NotificationDispatcher : INotificationDispatcher, ITransientDependency
{
    private readonly IDistributedEventBus _distributedEventBus;
    private readonly IJsonSerializer _jsonSerializer;
    private readonly ICurrentTenant _currentTenant;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IRepository<NotificationBroadcast, Guid> _broadcastRepository;
    private readonly IRepository<IdentityUser, Guid> _userRepository;
    private readonly IBackgroundJobManager _backgroundJobManager;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public NotificationDispatcher(
        IDistributedEventBus distributedEventBus,
        IJsonSerializer jsonSerializer,
        ICurrentTenant currentTenant,
        IGuidGenerator guidGenerator,
        IRepository<NotificationBroadcast, Guid> broadcastRepository,
        IRepository<IdentityUser, Guid> userRepository,
        IBackgroundJobManager backgroundJobManager,
        IAsyncQueryableExecuter asyncExecuter,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _distributedEventBus = distributedEventBus;
        _jsonSerializer = jsonSerializer;
        _currentTenant = currentTenant;
        _guidGenerator = guidGenerator;
        _broadcastRepository = broadcastRepository;
        _userRepository = userRepository;
        _backgroundJobManager = backgroundJobManager;
        _asyncExecuter = asyncExecuter;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public virtual async Task SendEmailAsync(SendEmailNotificationInput input)
    {
        Check.NotNull(input, nameof(input));
        CheckUserIds(input.UserIds);

        await _distributedEventBus.PublishAsync(
            new CreateEmailNotificationEto(_currentTenant.Id, await FilterInTenantUserIdsAsync(input.UserIds), input.Subject, input.Body));
    }

    public virtual async Task SendSmsAsync(SendSmsNotificationInput input)
    {
        Check.NotNull(input, nameof(input));
        CheckUserIds(input.UserIds);

        await _distributedEventBus.PublishAsync(
            new CreateSmsNotificationEto(
                _currentTenant.Id,
                await FilterInTenantUserIdsAsync(input.UserIds),
                input.Text,
                input.Properties ?? new Dictionary<string, object>(),
                _jsonSerializer));
    }

    public virtual async Task SendInAppAsync(SendInAppNotificationInput input)
    {
        Check.NotNull(input, nameof(input));
        CheckUserIds(input.UserIds);

        await _distributedEventBus.PublishAsync(
            new CreateInAppNotificationEto(_currentTenant.Id, await FilterInTenantUserIdsAsync(input.UserIds), input.Title, input.Body));
    }

    private static void CheckUserIds(List<Guid> userIds)
    {
        if (userIds.Count == 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.EmptyUserIds)
                .WithData("ParamName", "UserIds");
        }
    }

    // 外部约束：EasyAbp 会为未知用户创建通知且不验证收件人租户。修改风险：漏验收件人可能跨租户推送。
    private async Task<List<Guid>> FilterInTenantUserIdsAsync(List<Guid> userIds)
    {
        var distinct = userIds.Distinct().ToList();
        var queryable = await _userRepository.GetQueryableAsync();
        var valid = (await _asyncExecuter.ToListAsync(
                         queryable.Where(u => distinct.Contains(u.Id)).Select(u => u.Id)))
            .ToHashSet();
        var filtered = distinct.Where(valid.Contains).ToList();
        if (filtered.Count == 0)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.EmptyUserIds)
                .WithData("ParamName", "UserIds");
        }

        return filtered;
    }

    public virtual async Task<Guid> BroadcastAsync(BroadcastNotificationInput input)
    {
        Check.NotNull(input, nameof(input));
        ValidateMethods(input.NotificationMethods);

        using var uow = _unitOfWorkManager.Begin(requiresNew: false, isTransactional: true);

        var totalCount = await CountTargetUsersAsync(input);

        var broadcast = new NotificationBroadcast(
            _guidGenerator.Create(),
            _currentTenant.Id,
            input.TargetType,
            input.TargetId,
            string.Join(',', input.NotificationMethods),
            input.Title,
            input.Body,
            input.SmsText,
            input.SmsProperties == null ? null : _jsonSerializer.Serialize(input.SmsProperties),
            totalCount);

        await _broadcastRepository.InsertAsync(broadcast, true);

        await _backgroundJobManager.EnqueueAsync(
            new BroadcastNotificationJobArgs(_currentTenant.Id, broadcast.Id));

        await uow.CompleteAsync();

        return broadcast.Id;
    }

    public virtual async Task SendEmailBatchAsync(Guid? tenantId, List<NotificationUserInfoModel> users, string subject, string body)
    {
        await _distributedEventBus.PublishAsync(new CreateEmailNotificationEto(tenantId, users, subject, body));
    }

    public virtual async Task SendSmsBatchAsync(Guid? tenantId, List<NotificationUserInfoModel> users, string text, IDictionary<string, object> properties)
    {
        await _distributedEventBus.PublishAsync(new CreateSmsNotificationEto(tenantId, users, text, properties, _jsonSerializer));
    }

    public virtual async Task SendInAppBatchAsync(Guid? tenantId, List<NotificationUserInfoModel> users, string title, string body)
    {
        await _distributedEventBus.PublishAsync(new CreateInAppNotificationEto(tenantId, users, title, body));
    }

    internal static void ValidateMethods(IReadOnlyCollection<string>? methods)
    {
        if (methods is not { Count: > 0 } ||
            methods.Any(m => m is not (NotificationMethodConsts.Mailing or NotificationMethodConsts.Sms or NotificationMethodConsts.InApp)) ||
            methods.Distinct(StringComparer.Ordinal).Count() != methods.Count)
        {
            throw new BusinessException(AbpAdminDomainErrorCodes.Notifications.InvalidBroadcastMethods);
        }
    }

    protected virtual async Task<int> CountTargetUsersAsync(BroadcastNotificationInput input)
    {
        var queryable = await _userRepository.GetQueryableAsync();

        queryable = queryable.ApplyBroadcastTarget(input.TargetType, input.TargetId);

        return await _asyncExecuter.CountAsync(queryable);
    }
}
