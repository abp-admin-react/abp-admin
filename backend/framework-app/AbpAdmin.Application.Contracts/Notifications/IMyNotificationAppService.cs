using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace AbpAdmin.Notifications;

/// <summary>当前登录用户的个人通知，无需全局通知管理权限。</summary>
public interface IMyNotificationAppService : IApplicationService
{
    Task<PagedResultDto<MyNotificationDto>> GetListAsync(GetMyNotificationsInput input);

    Task<UnreadCountDto> GetUnreadCountAsync();

    /// <summary>将当前时间及之前的通知全部标记为已读，不支持逐条标记。</summary>
    Task MarkAllAsReadAsync();
}

public class GetMyNotificationsInput : PagedResultRequestDto
{
}

[Serializable]
public class MyNotificationDto
{
    public Guid Id { get; set; }

    public string? Title { get; set; }

    public string? Body { get; set; }

    public DateTime CreationTime { get; set; }

    /// <summary>CreationTime &lt;= 上次"全部已读"时间戳。</summary>
    public bool IsRead { get; set; }
}

[Serializable]
public class UnreadCountDto
{
    public int Count { get; set; }
}
