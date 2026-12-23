using System;
using System.Threading.Tasks;

namespace AbpAdmin.Notifications;

/// <summary>同一通知的所有重试共享一个事务锁，禁止不同工作人员重复入队。</summary>
public interface INotificationRetryLock
{
    Task AcquireAsync(Guid rootId);
}
