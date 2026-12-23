namespace AbpAdmin.RateLimiting;

public enum OperationRateLimitingPartitionType
{
    Parameter,

    CurrentUser,

    CurrentTenant,

    ClientIp,

    Email,

    PhoneNumber,

    Custom
}
