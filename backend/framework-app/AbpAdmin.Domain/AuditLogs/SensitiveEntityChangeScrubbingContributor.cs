using Volo.Abp.Auditing;

namespace AbpAdmin.AuditLogs;

public class SensitiveEntityChangeScrubbingContributor : AuditLogContributor
{
    public override void PostContribute(AuditLogContributionContext context)
    {
        foreach (var entityChange in context.AuditInfo.EntityChanges)
        {
            foreach (var propertyChange in entityChange.PropertyChanges)
            {
                if (SensitiveEntityProperties.Names.Contains(propertyChange.PropertyName))
                {
                    propertyChange.OriginalValue = SensitiveEntityProperties.RedactedMarker;
                    propertyChange.NewValue = SensitiveEntityProperties.RedactedMarker;
                }
            }
        }
    }
}
