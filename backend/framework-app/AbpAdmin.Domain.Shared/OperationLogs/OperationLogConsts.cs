namespace AbpAdmin.OperationLogs;

public static class OperationLogConsts
{
    public const int MaxTypeLength = 64;
    public const int MaxSubTypeLength = 128;
    public const int MaxBizIdLength = 64;
    public const int MaxActionLength = 2048;
    public const int MaxExtraLength = 2048;
    public const int MaxErrorMessageLength = 1024;
    public const int MaxRequestMethodLength = 8;
    public const int MaxRequestUrlLength = 512;
    public const int MaxClientIpAddressLength = 64;
    public const int MaxUserAgentLength = 512;
    public const int MaxUserNameLength = 64;

    public const int MaxCorrelationIdLength = 64;
}
