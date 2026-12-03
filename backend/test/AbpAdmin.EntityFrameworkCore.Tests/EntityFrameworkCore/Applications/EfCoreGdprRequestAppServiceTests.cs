using System;
using System.Threading.Tasks;
using AbpAdmin.Gdpr;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Volo.Abp.EntityFrameworkCore;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreGdprRequestAppServiceTests : GdprRequestAppServiceTests<AbpAdminEntityFrameworkCoreTestModule>
{
    protected override async Task AssertPersistedNicknameAsync(Guid userId, string? expected)
    {
        var nickname = await WithUnitOfWorkAsync(async () =>
        {
            var db = await GetRequiredService<IDbContextProvider<AbpAdminDbContext>>().GetDbContextAsync();
            return await db.Database.SqlQuery<string?>(
                $"""SELECT "Nickname" AS "Value" FROM "AbpUsers" WHERE "Id" = {userId}""")
                .SingleAsync();
        });
        nickname.ShouldBe(expected);
    }
}
