using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpearCAD.Core.Layers;

/// <summary>
/// UI-independent 32-bit ARGB color value used by CAD layers and entity overrides.
/// </summary>
[JsonConverter(typeof(CadColorJsonConverter))]
public readonly record struct CadColor(byte A, byte R, byte G, byte B)
{
    public static CadColor White => new(255, 255, 255, 255);
    public static CadColor Black => new(255, 0, 0, 0);
    public static CadColor CyanBlue => new(255, 56, 189, 248);
    public static CadColor Amber => new(255, 251, 191, 36);
    public static CadColor Green => new(255, 74, 222, 128);
    public static CadColor Magenta => new(255, 244, 114, 182);

    /// <summary>Packed 32-bit unsigned ARGB integer (0xAARRGGBB).</summary>
    public uint Argb => ((uint)A << 24) | ((uint)R << 16) | ((uint)G << 8) | B;

    public static CadColor FromArgb(uint argb) => new(
        (byte)((argb >> 24) & 0xFF),
        (byte)((argb >> 16) & 0xFF),
        (byte)((argb >> 8) & 0xFF),
        (byte)(argb & 0xFF));

    public static CadColor FromRgb(byte r, byte g, byte b) => new(255, r, g, b);

    /// <summary>Formats the color as #AARRGGBB.</summary>
    public string ToHex() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";

    /// <summary>Parses a #RRGGBB or #AARRGGBB hex string.</summary>
    public static CadColor ParseHex(string hex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hex);

        string span = hex.Trim();
        if (span.StartsWith('#'))
        {
            span = span[1..];
        }

        if (span.Length == 6 &&
            uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
        {
            return FromArgb(0xFF000000u | rgb);
        }

        if (span.Length == 8 &&
            uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb))
        {
            return FromArgb(argb);
        }

        throw new FormatException($"Invalid ARGB hex color string: '{hex}'.");
    }

    public override string ToString() => ToHex();
}

/// <summary>
/// Serializes <see cref="CadColor"/> cleanly as "#AARRGGBB" in .spearcad JSON files.
/// </summary>
public sealed class CadColorJsonConverter : JsonConverter<CadColor>
{
    public override CadColor Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            string? value = reader.GetString();
            if (string.IsNullOrWhiteSpace(value))
            {
                return CadColor.White;
            }

            try
            {
                return CadColor.ParseHex(value);
            }
            catch (FormatException ex)
            {
                throw new JsonException($"Invalid CadColor value '{value}'.", ex);
            }
        }

        if (reader.TokenType == JsonTokenType.Number && reader.TryGetUInt32(out uint argb))
        {
            return CadColor.FromArgb(argb);
        }

        throw new JsonException("Expected hex string or ARGB integer for CadColor.");
    }

    public override void Write(Utf8JsonWriter writer, CadColor value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToHex());
}
