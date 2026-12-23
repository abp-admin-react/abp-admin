using System.Threading.Tasks;
using AbpAdmin.ScheduledJobs;
using Volo.Abp.DependencyInjection;

namespace AbpAdmin.Localization;

[ExposeServices(typeof(IScheduledJobHandler))]
public class LanguageSyncJobHandler : IScheduledJobHandler, ITransientDependency
{
    public const string JobTypeName = "AbpAdmin.LanguageSync";

    public string JobType => JobTypeName;

    public string DisplayNameKey => "ScheduledJobType:LanguageSync";

    private readonly LanguageManager _languageManager;

    public LanguageSyncJobHandler(LanguageManager languageManager)
    {
        _languageManager = languageManager;
    }

    public virtual async Task ExecuteAsync(ScheduledJobContext context)
    {
        if (context.TenantId.HasValue)
        {
            return;
        }

        await _languageManager.SyncMissingFromStaticAsync(markDefaultIfNone: false);
    }
}
