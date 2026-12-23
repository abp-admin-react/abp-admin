using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AbpAdmin.Permissions;
using AbpAdmin.Identity;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace AbpAdmin.Desensitization;

public static class MaskingJsonSetup
{
    public static void Configure(JsonSerializerOptions options, MaskingRuleRegistry registry, MaskingPermissionGate gate)
    {
        var inner = options.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver();
        options.TypeInfoResolver = inner.WithAddedModifier(info => Modify(info, registry, gate));
    }

    private static void Modify(JsonTypeInfo typeInfo, MaskingRuleRegistry registry, MaskingPermissionGate gate)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }

        foreach (var property in typeInfo.Properties)
        {
            if ((typeof(IdentityUserDto).IsAssignableFrom(typeInfo.Type) || typeof(UserData).IsAssignableFrom(typeInfo.Type)) &&
                property.AttributeProvider is PropertyInfo { Name: nameof(IdentityUserDto.EmailConfirmed)
                    or nameof(IdentityUserDto.PhoneNumberConfirmed) or nameof(IdentityUserDto.LockoutEnabled)
                    or nameof(IdentityUserDto.LockoutEnd) or nameof(IdentityUserDto.AccessFailedCount)
                    or nameof(IdentityUserDto.LastPasswordChangeTime) })
            {
                property.ShouldSerialize = (row, _) =>
                    row is IHasExtraProperties dto &&
                    dto.ExtraProperties.TryGetValue(nameof(IdentityUserGridRowDto.CanViewSecurity), out var flag) && flag is true &&
                    gate.IsPlaintextAllowed(AbpAdminPermissions.Identity.Users.ViewSecurity);
            }

            if (property.PropertyType != typeof(string))
            {
                continue;
            }

            var spec = property.AttributeProvider?
                           .GetCustomAttributes(typeof(MaskedAttribute), inherit: false)?
                           .OfType<MaskedAttribute>()
                           .FirstOrDefault()
                       ?? registry.Find(typeInfo.Type, property.Name);
            if (spec == null)
            {
                continue;
            }

            property.CustomConverter = new MaskedStringConverter(spec, gate);
        }
    }
}
