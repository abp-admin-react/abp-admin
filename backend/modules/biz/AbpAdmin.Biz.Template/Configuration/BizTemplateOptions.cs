namespace AbpAdmin.Biz.Template.Configuration;

public class BizTemplateOptions
{
    public const string SectionName = "BizTemplate";

    public int MaxPageSize { get; set; } = 100;

    /// <summary>空库默认会插入样例。生产部署需设置 BizTemplate__SeedSampleData=false，否则迁移会写入演示数据。</summary>
    public bool SeedSampleData { get; set; } = true;

    public bool EnableClientErrorSample { get; set; }
}

