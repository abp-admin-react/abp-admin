namespace AbpAdmin.Sms;

public static class AbpAdminSmsLogMasker
{
    public static string MaskPhoneNumber(string? phoneNumber)
    {
        if (string.IsNullOrEmpty(phoneNumber))
        {
            return "***";
        }

        return phoneNumber.Length <= 7
            ? phoneNumber[..1] + "****"
            : phoneNumber[..3] + "****" + phoneNumber[^4..];
    }
}
