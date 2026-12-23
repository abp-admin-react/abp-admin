using System.Collections.Generic;
using AbpAdmin.ClientErrors;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AbpAdmin.HttpApi.ClientErrors;

public sealed class ClientErrorEndpointMetadata : IFilterMetadata
{
    public required string ExitId { get; init; }

    public required string DeclaringType { get; init; }

    public required string MethodName { get; init; }

    public required string ParameterSignature { get; init; }

    public string? HttpMethod { get; init; }

    public string? RouteTemplate { get; init; }

    public required ClientErrorAudience Audience { get; init; }

    public required ErrorProtocol Protocol { get; init; }

    public IReadOnlyList<string> RequiredPermissions { get; init; } = [];

    public AdminErrorEndpointRegistration ToRegistration()
    {
        return new AdminErrorEndpointRegistration
        {
            ExitId = ExitId,
            DeclaringType = DeclaringType,
            MethodName = MethodName,
            ParameterSignature = ParameterSignature,
            HttpMethod = HttpMethod,
            RouteTemplate = RouteTemplate,
            Audience = Audience,
            Protocol = Protocol,
            RequiredPermissions = RequiredPermissions,
        };
    }
}
