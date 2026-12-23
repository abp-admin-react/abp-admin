namespace AbpAdmin.Biz.Template;

/// <summary>模块与框架共用 Default 库。表前缀和迁移历史表必须独立，否则复制模块后会互相覆盖。</summary>
public class BizTemplateConsts
{
    public const string ConnectionStringName = "Default";

    public const string DbTablePrefix = "Biz";

    public const string? DbSchema = null;

    public const int MaxNameLength = 128;

    public const int MaxDescriptionLength = 2048;

    public const string SchemaHistoryTable = "__BizTemplate_EFMigrationsHistory";

    /// <summary>存量库靠此标识跳过已建表的首次迁移。它必须与 Migrations 中的 Initial 一致，否则会重复建表。</summary>
    public const string InitialMigrationId = "20261007125818_Initial";
}
