using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace AbpAdmin.Identity;

public static class UserNickname
{
    public const string PropertyName = "Nickname";
    public const int MaxLength = 64;
    private static readonly EmailAddressAttribute EmailAddress = new();

    public static bool IsValid(string? value)
    {
        var nickname = value?.Trim();
        return !string.IsNullOrEmpty(nickname) && nickname.Length <= MaxLength
            && !value!.Any(char.IsControl) && !IsEmailAddress(nickname);
    }

    public static bool IsEmailAddress(string value) => EmailAddress.IsValid(value);

    public static bool IsMismatchedEmailLogin(string? login, string? email) =>
        login != null && IsEmailAddress(login) && !string.Equals(login, email, StringComparison.OrdinalIgnoreCase);

    public static string NewLoginName() => $"user-{Guid.NewGuid():N}";

    public static string? SafeLoginName(string? login, string? phoneNumber) =>
        login == phoneNumber ? null : SafeLoginName(login);

    public static string? SafeLoginName(string? login) =>
        login == null || EmailAddress.IsValid(login) ? null : login;
}

[AttributeUsage(AttributeTargets.Property)]
public sealed class OptionalNicknameAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) => value == null || value is string name && UserNickname.IsValid(name);
}
