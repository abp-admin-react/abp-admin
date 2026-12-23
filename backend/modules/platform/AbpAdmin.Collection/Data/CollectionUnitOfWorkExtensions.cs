using System;
using System.Threading.Tasks;
using Volo.Abp.Uow;

namespace AbpAdmin.Collection.Data;

internal static class CollectionUnitOfWorkExtensions
{
    internal static async Task<T> ReadAsync<T>(this IUnitOfWorkManager units, Func<Task<T>> read)
    {
        if (units.Current != null)
        {
            return await read();
        }

        using var uow = units.Begin();
        var result = await read();
        await uow.CompleteAsync();
        return result;
    }
}
