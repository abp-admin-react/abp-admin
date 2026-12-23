using System.Globalization;

namespace AbpAdmin.Biz.Template;

public abstract class BizTemplateTestBase : AbpAdminTestBase<BizTemplateTestModule>
{
    protected BizTemplateTestBase()
    {
        CultureInfo.CurrentCulture = new CultureInfo("en");
        CultureInfo.CurrentUICulture = new CultureInfo("en");
    }
}
