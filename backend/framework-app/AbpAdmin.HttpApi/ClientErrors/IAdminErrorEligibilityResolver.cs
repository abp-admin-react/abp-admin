using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace AbpAdmin.ClientErrors;

public sealed class AdminErrorEligibilityResult
{
    public bool IsEligible { get; init; }

    public AdminEligibilityDegradeReason? DegradeReason { get; init; }

    public string? Details { get; init; }
}

public enum AdminEligibilityDegradeReason
{
    NotRegistered,

    NotDeclaredAdminCompatibility,

    Unauthenticated,

    SessionOrTenantNotReady,

    PermissionDenied,

    EligibilityQueryFailed,
}

public sealed class AdminErrorEligibilityContext
{
    public required HttpContext? HttpContext { get; init; }

    public AdminErrorEndpointRegistration? EndpointRegistration { get; init; }
}

public interface IAdminErrorEligibilityResolver
{
    Task<AdminErrorEligibilityResult> ResolveAsync(AdminErrorEligibilityContext context);
}
