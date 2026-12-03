using System.ComponentModel.DataAnnotations;
using Volo.Abp.Auditing;
using Volo.Abp.Identity;

namespace AbpAdmin.Identity;

public sealed class CreateUserWithNicknameDto
{
    public string? Nickname { get; set; }
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, DisableAuditing]
    public string Password { get; set; } = "";

    public string? Name { get; set; }
    public string? Surname { get; set; }
    public string? PhoneNumber { get; set; }
    public bool IsActive { get; set; } = true;
    public bool LockoutEnabled { get; set; } = true;
    public string[]? RoleNames { get; set; }

    public IdentityUserCreateDto ToIdentityInput()
    {
        var input = new IdentityUserCreateDto
        {
            UserName = UserNickname.NewLoginName(),
            Email = Email,
            Password = Password,
            Name = Name,
            Surname = Surname,
            PhoneNumber = PhoneNumber,
            IsActive = IsActive,
            LockoutEnabled = LockoutEnabled,
            RoleNames = RoleNames,
        };
        // An empty string distinguishes a missing required nickname on this endpoint from an old API request.
        input.ExtraProperties[UserNickname.PropertyName] = Nickname ?? "";
        return input;
    }
}
