using System;
using System.Collections.Generic;
using System.Linq;

namespace AbpAdmin.ClientErrors;

public sealed record AdminErrorEndpointRegistration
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

    public int? HttpStatusCode { get; init; }

    public IReadOnlyList<string> ApprovedDataFields { get; init; } = [];

    public string? AcceptanceTestId { get; init; }

    public int Version { get; init; } = 1;

    public string? Notes { get; init; }
}

public enum ClientErrorAudience
{
    Public,

    /// <summary>
    /// 明确共用的账户、配置及资源入口。
    /// 固定使用公开规则，管理员调用也不放宽。
    /// </summary>
    Shared,

    AdminCompatibility,
}

public enum ErrorProtocol
{
    AbpEnvelope,

    OAuth,

    Gateway,

    Sse,

    SignalR,

    FileStream,

    PlainText,

    CustomJson,
}

public static class AdminErrorEndpointRegistry
{
    private static readonly Dictionary<string, AdminErrorEndpointRegistration> Registrations = new();
    private static readonly object Lock = new();
    private static bool _isFrozen;

    public static bool IsFrozen => _isFrozen;

    public static void Freeze()
    {
        lock (Lock)
        {
            if (_isFrozen)
            {
                throw new InvalidOperationException("Registry is already frozen.");
            }
            _isFrozen = true;
        }
    }

    public static void ResetForTesting()
    {
        lock (Lock)
        {
            Registrations.Clear();
            _isFrozen = false;
        }
    }

    public static void Register(AdminErrorEndpointRegistration registration)
    {
        lock (Lock)
        {
            if (_isFrozen)
            {
                throw new InvalidOperationException("Cannot register: registry is frozen. Call ResetForTesting() first.");
            }

            if (string.IsNullOrEmpty(registration.ExitId))
            {
                throw new ArgumentException("ExitId is required.", nameof(registration));
            }

            if (Registrations.TryGetValue(registration.ExitId, out var existing))
            {
                throw new InvalidOperationException(
                    $"Duplicate endpoint registration: ExitId '{registration.ExitId}' " +
                    $"already registered by {existing.DeclaringType}.{existing.MethodName}.");
            }

            Registrations[registration.ExitId] = registration;
        }
    }

    public static IReadOnlyCollection<AdminErrorEndpointRegistration> GetAll()
    {
        lock (Lock)
        {
            return new List<AdminErrorEndpointRegistration>(Registrations.Values);
        }
    }

    public static AdminErrorEndpointRegistration? FindByExitId(string exitId)
    {
        lock (Lock)
        {
            return Registrations.TryGetValue(exitId, out var registration) ? registration : null;
        }
    }

    public static IEnumerable<AdminErrorEndpointRegistration> FindByAudience(ClientErrorAudience audience)
    {
        lock (Lock)
        {
            return Registrations.Values.Where(r => r.Audience == audience).ToList();
        }
    }

    public static void Clear()
    {
        lock (Lock)
        {
            if (_isFrozen)
            {
                throw new InvalidOperationException("Cannot clear: registry is frozen. Call ResetForTesting() first.");
            }
            Registrations.Clear();
        }
    }
}
