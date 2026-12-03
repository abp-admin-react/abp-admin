using System;
using System.Threading.Tasks;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

internal static class PairedEmailLoginUpdate
{
    internal static async Task<TResult> RunAsync<TResult>(
        IUnitOfWorkManager units, string? login, string? email, Func<Task<TResult>> save)
    {
        if (units.Current?.Options.IsTransactional == true ||
            string.IsNullOrWhiteSpace(email) ||
            !string.Equals(login, email, StringComparison.OrdinalIgnoreCase))
        {
            return await save();
        }

        // Identity 的属性更新会立即保存；邮箱与登录名一同修改时，后续校验失败也要回滚前面的写入。
        using var transaction = units.Begin(requiresNew: true, isTransactional: true);
        var result = await save();
        await transaction.CompleteAsync();
        return result;
    }
}
