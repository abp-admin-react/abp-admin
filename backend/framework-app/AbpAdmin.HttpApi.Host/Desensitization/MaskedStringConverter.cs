using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AbpAdmin.Desensitization;

public sealed class MaskedStringConverter(MaskedAttribute spec, MaskingPermissionGate gate) : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.Null ? null : reader.GetString();
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value == null)
        {
            writer.WriteNullValue();
            return;
        }

        if (!gate.IsPlaintextAllowed(spec.PlaintextPermission))
        {
            value = StringMasker.Mask(value, spec);
        }

        writer.WriteStringValue(value);
    }
}
