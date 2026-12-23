using AbpAdmin.Notifications;
using AbpAdmin.Settings;
using Volo.Abp.Modularity;
using Xunit;

namespace AbpAdmin.EntityFrameworkCore.Applications.Notifications;

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreNotificationDispatcherTests : NotificationDispatcherTests<AbpAdminEntityFrameworkCoreTestModule>
{
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreMyNotificationAppServiceTests : MyNotificationAppServiceTests<AbpAdminEntityFrameworkCoreTestModule>
{
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreNotificationManagementAppServiceTests : NotificationManagementAppServiceTests<AbpAdminEntityFrameworkCoreTestModule>
{
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreSmsSenderResolverTests : SmsSenderResolverTests<AbpAdminEntityFrameworkCoreTestModule>
{
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreBroadcastNotificationJobTests : BroadcastNotificationJobTests<AbpAdminEntityFrameworkCoreTestModule>
{
}

[Collection(AbpAdminTestConsts.CollectionDefinitionName)]
public class EfCoreSettingUiMaskingTests : SettingUiMaskingTests<EfCoreSettingUiMaskingTestModule>
{
}

[DependsOn(typeof(AbpAdminEntityFrameworkCoreTestModule), typeof(AbpAdminSettingUiMaskingTestModule))]
public class EfCoreSettingUiMaskingTestModule : AbpModule
{
}
