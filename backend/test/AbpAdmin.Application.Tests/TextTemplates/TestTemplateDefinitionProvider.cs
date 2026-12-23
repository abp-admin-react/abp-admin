using Volo.Abp.TextTemplating;

namespace AbpAdmin.TextTemplates;

public class TestTemplateDefinitionProvider : TemplateDefinitionProvider
{
    public const string StoreOverride = "AbpAdmin.Test.StoreOverride";
    public const string CultureFallback = "AbpAdmin.Test.CultureFallback";
    public const string TenantIsolation = "AbpAdmin.Test.TenantIsolation";
    public const string RestoreDefault = "AbpAdmin.Test.RestoreDefault";
    public const string CacheInvalidation = "AbpAdmin.Test.CacheInvalidation";

    public override void Define(ITemplateDefinitionContext context)
    {
        context.Add(new TemplateDefinition(StoreOverride));
        context.Add(new TemplateDefinition(CultureFallback));
        context.Add(new TemplateDefinition(TenantIsolation));
        context.Add(new TemplateDefinition(RestoreDefault));
        context.Add(new TemplateDefinition(CacheInvalidation));
    }
}
