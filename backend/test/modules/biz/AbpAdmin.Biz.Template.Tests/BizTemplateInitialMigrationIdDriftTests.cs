using System;
using System.Linq;
using System.Reflection;
using AbpAdmin.Biz.Template.Data;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;
using Xunit;

namespace AbpAdmin.Biz.Template;

public class BizTemplateInitialMigrationIdDriftTests
{
    [Fact]
    public void Initial_Migration_Id_Constant_Matches_Migrations_Assembly()
    {
        var migrationIds = typeof(BizTemplateDbSchemaMigrator).Assembly
            .GetTypes()
            .Select(t => t.GetCustomAttribute<MigrationAttribute>())
            .Where(m => m != null)
            .Select(m => m!.Id)
            .ToList();

        migrationIds.ShouldNotBeEmpty();
        migrationIds.Min().ShouldBe(BizTemplateConsts.InitialMigrationId);
    }
}
