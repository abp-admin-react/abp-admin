using System.Linq;

namespace AbpAdmin.DataDictionaries;

public static class DataDictionaryTagTypes
{
    public const string Success = "success";
    public const string Processing = "processing";
    public const string Error = "error";
    public const string Warning = "warning";
    public const string Default = "default";

    public const string Red = "red";
    public const string Orange = "orange";
    public const string Gold = "gold";
    public const string Green = "green";
    public const string Cyan = "cyan";
    public const string Blue = "blue";
    public const string Purple = "purple";

    public static readonly string[] All =
    [
        Success, Processing, Error, Warning, Default,
        Red, Orange, Gold, Green, Cyan, Blue, Purple
    ];

    public static bool IsValid(string? tagType)
    {
        return tagType == null || All.Contains(tagType);
    }
}
