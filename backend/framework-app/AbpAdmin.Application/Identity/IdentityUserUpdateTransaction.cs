using System;
using System.Threading.Tasks;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

internal static class IdentityUserUpdateTransaction
{
    internal static async Task<TResult> RunAsync<TResult>(IUnitOfWorkManager units, Func<Task<TResult>> save)
    {
        if (units.Current?.Options.IsTransactional == true)
        {
            return await save();
        }

        // Identity 会逐项保存登录名和邮箱。后续资料校验或保存失败时，整个更新一起回滚。
        using var transaction = units.Begin(requiresNew: true, isTransactional: true);
        var result = await save();
        await transaction.CompleteAsync();
        return result;
    }
}
