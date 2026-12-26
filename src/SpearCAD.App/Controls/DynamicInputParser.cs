using SpearCAD.App.Tools;
using System.Globalization;

namespace SpearCAD.App.Controls;

/// <summary>
/// Pure character-filtering and numeric parsing logic for the floating Dynamic Dimension Input overlay.
/// Extracted from <see cref="SpearCanvasControl"/> for direct unit testing.
/// </summary>
public static class DynamicInputParser
{
    public static bool IsCharacterAllowed(char ch, DynamicInputMode mode, string currentBuffer)
    {
        if (char.IsDigit(ch) || ch is '.' or ',' or '\u066B')
        {
            return true;
        }

        if (ch == '-')
        {
            return mode == DynamicInputMode.Angle && currentBuffer.Length == 0;
        }

        if (ch is 'x' or 'X' or ';')
        {
            return mode is DynamicInputMode.WidthAndHeight or DynamicInputMode.ChamferDistance;
        }

        if (ch == ' ')
        {
            return mode is DynamicInputMode.WidthAndHeight or DynamicInputMode.ChamferDistance && currentBuffer.Length > 0;
        }

        return false;
    }

    public static bool TryParse(
        string? buffer,
        DynamicInputMode mode,
        out double primary,
        out double? secondary)
    {
        primary = 0.0;
        secondary = null;

        string trimmed = NormalizeDigitsAndSeparators(buffer?.Trim() ?? string.Empty);
        if (trimmed.Length == 0)
        {
            return false;
        }

        if (mode == DynamicInputMode.Angle)
        {
            string normalized = trimmed.Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double degrees) &&
                double.IsFinite(degrees))
            {
                primary = degrees;
                return true;
            }

            return false;
        }

        if (mode is DynamicInputMode.FilletRadius or DynamicInputMode.ChamferDistance)
        {
            if (mode == DynamicInputMode.ChamferDistance)
            {
                string[] parts = SplitWidthAndHeightParts(trimmed);
                if (parts.Length == 2 &&
                    TryParseNonNegativeNumber(parts[0], out double d1) &&
                    TryParseNonNegativeNumber(parts[1], out double d2))
                {
                    primary = d1;
                    secondary = d2;
                    return true;
                }
            }

            if (TryParseNonNegativeNumber(trimmed, out double nonNeg))
            {
                primary = nonNeg;
                return true;
            }

            return false;
        }

        if (mode == DynamicInputMode.WidthAndHeight)
        {
            string[] parts = SplitWidthAndHeightParts(trimmed);
            if (parts.Length == 2 &&
                TryParsePositiveNumber(parts[0], out double width) &&
                TryParsePositiveNumber(parts[1], out double height))
            {
                primary = width;
                secondary = height;
                return true;
            }
        }

        if (TryParsePositiveNumber(trimmed, out double single))
        {
            primary = single;
            return true;
        }

        return false;
    }

    private static string[] SplitWidthAndHeightParts(string input)
    {
        if (input.IndexOfAny(['x', 'X', ';']) >= 0)
        {
            return input.Split(['x', 'X', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        if (input.Contains(' '))
        {
            string[] spaceParts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (spaceParts.Length == 2)
            {
                return [spaceParts[0].TrimEnd(','), spaceParts[1].TrimStart(',')];
            }
        }

        int commaCount = input.Count(c => c == ',');
        if (commaCount == 1)
        {
            // In WidthAndHeight mode, a single comma separates width and height ("4,3" or "4.2,3.5").
            return input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        if (commaCount == 3)
        {
            // Two comma-decimal numbers separated by a comma: "4,20,3,50".
            int first = input.IndexOf(',');
            int second = input.IndexOf(',', first + 1);
            if (second > 0)
            {
                return [input[..second].Trim(), input[(second + 1)..].Trim()];
            }
        }

        if (commaCount == 2)
        {
            int first = input.IndexOf(',');
            int second = input.IndexOf(',', first + 1);
            if (first > 0 && second > first)
            {
                return [input[..second].Trim(), input[(second + 1)..].Trim()];
            }
        }

        return [input];
    }

    private static string NormalizeDigitsAndSeparators(string input)
    {
        if (input.Length == 0)
        {
            return input;
        }

        char[]? chars = null;
        for (int i = 0; i < input.Length; i++)
        {
            char ch = input[i];
            char mapped = ch switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (ch - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (ch - '\u06F0')),
                '\u066B' => '.',
                _ => ch
            };

            if (mapped != ch)
            {
                chars ??= input.ToCharArray();
                chars[i] = mapped;
            }
        }

        return chars is null ? input : new string(chars);
    }

    private static bool TryParseNonNegativeNumber(string text, out double value)
    {
        string normalized = text.Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
               double.IsFinite(value) &&
               value >= 0.0;
    }

    private static bool TryParsePositiveNumber(string text, out double value)
    {
        string normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
               double.IsFinite(value) &&
               value > 1e-6;
    }
}
