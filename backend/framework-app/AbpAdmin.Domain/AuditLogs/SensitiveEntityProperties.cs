using System;
using System.Collections.Generic;

namespace AbpAdmin.AuditLogs;

public static class SensitiveEntityProperties
{
    public const string RedactedMarker = "[REDACTED]";

    public static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash", "Password", "SecurityStamp",
        "Payload", "ReferenceId", "ClientSecret",
        "MnemonicCipher", "RpcCipher", "KeyCipher", "WithdrawVaultKeyCipher", "AnkrPlatformAuthKeyCipher",
        "LegacyDepositRpcCipher", "PlatformAuthKeyCipher",
    };
}
