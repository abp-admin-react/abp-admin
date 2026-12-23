namespace AbpAdmin.AuditLogs;

public static class AuditLogHandleConsts
{
    public const string HandledAtPropertyName = "HandledAt";

    public const string HandledByUserIdPropertyName = "HandledByUserId";

    public const string HandledByNamePropertyName = "HandledByName";

    public const string HandledNotePropertyName = "HandledNote";

    public const int MaxHandledByNameLength = 256;

    public const int MaxNoteLength = 512;
}
