using System;
using System.Threading.Tasks;
using Volo.Abp.Uow;

namespace AbpAdmin.Identity;

internal static class IdentityUserUpdateTransaction
{
    internal static Task RunAsync(IUnitOfWorkManager units, Func<Task> save) =>
        RunAsync(units, async () =>
        {
            await save();
            return true;
        });

    internal static async Task<TResult> RunAsync<TResult>(IUnitOfWorkManager units, Func<Task<TResult>> save)
    {
        if (units.Current?.Options.IsTransactional == true)
        {
            return await save();
        }

        using var transaction = units.Begin(requiresNew: true, isTransactional: true);
        var result = await save();
        await transaction.CompleteAsync();
        return result;
    }
}
