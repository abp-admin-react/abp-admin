namespace AbpAdmin.Files;

public class AbpAdminFileManagementOptions
{
    public const string SectionName = "FileManagement";

    public long MaxByteSizeForEachFile { get; set; } = 100L * 1024 * 1024;

    public long MaxByteSizeForEachUpload { get; set; } = 200L * 1024 * 1024;

    public int MaxFileQuantityForEachUpload { get; set; } = 20;

    public bool AllowOnlyConfiguredFileExtensions { get; set; } = true;

    public int GetDownloadInfoTimesLimitEachUserPerMinute { get; set; } = 60;

    public string[] AllowedFileExtensions { get; set; } =
    {
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".pdf",
        ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
        ".txt", ".md", ".csv", ".zip"
    };
}
