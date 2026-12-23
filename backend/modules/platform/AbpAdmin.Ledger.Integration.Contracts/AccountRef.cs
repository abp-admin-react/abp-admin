namespace AbpAdmin.Ledger.Integration.Contracts;

public sealed record AccountRef(
    string AccountCode,
    FinOwnerType? OwnerType = null,
    string? OwnerId = null,
    string? Bucket = null);
