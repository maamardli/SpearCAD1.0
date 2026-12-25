using System.Globalization;
using SpearCAD.App.Tools;

namespace SpearCAD.App.Controls;

/// <summary>
/// Pure character-filtering and numeric parsing logic for the floating Dynamic Dimension Input overlay.
/// Extracted from <see cref="SpearCanvasControl"/> for direct unit testing.
/// </summary>
public static class DynamicInputParser
{
    public static bool IsCharacterAllowed(char ch, DynamicInputMode mode, string currentBuffer)
    {
        if (char.IsDigit(ch) || ch is '.' or ',')
        {
            return true;
        }

        if (ch == '-')
        {
            return mode == DynamicInputMode.Angle && currentBuffer.Length == 0;
        }

        if (ch is 'x' or 'X' or ';')
        {
            return mode == DynamicInputMode.WidthAndHeight;
        }

        if (ch == ' ')
        {
            return mode == DynamicInputMode.WidthAndHeight && currentBuffer.Length > 0;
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

        string trimmed = buffer?.Trim() ?? string.Empty;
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

    private static bool TryParsePositiveNumber(string text, out double value)
    {
        string normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
               double.IsFinite(value) &&
               value > 1e-6;
    }
}
