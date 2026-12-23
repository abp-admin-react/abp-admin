using System;
using System.Threading.Tasks;

namespace AbpAdmin.Account;

public static class AccountAntiEnumeration
{
    public static Task DelayAsync()
    {
        return Task.Delay(Random.Shared.Next(
            AbpAdminAccountConsts.AntiEnumerationDelayMinMs,
            AbpAdminAccountConsts.AntiEnumerationDelayMaxMs));
    }
}
