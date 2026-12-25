using System.Globalization;
using System.Text;

namespace SpearCAD.App.Commands;

public enum ParsedCommandKind
{
    SelectTool,
    ZoomExtents,
    ZoomIn,
    ZoomOut,
    Undo,
    Redo,
    Delete,
    Group,
    Ungroup,
    Explode,
    Join,
    ShowMetre,
    ShowHelp
}

/// <summary>
/// Structured result produced by <see cref="CommandParser.TryParse"/>.
/// </summary>
public sealed record ParsedCommand(
    ParsedCommandKind Kind,
    string? ToolId,
    string CanonicalName);

/// <summary>
/// Lightweight trilingual command-line parser supporting English, French (accented &amp; unaccented),
/// and Arabic command names and short aliases for the SpearCAD Command Bar (سطر الأوامر).
/// </summary>
public static class CommandParser
{
    private static readonly Dictionary<string, ParsedCommand> Aliases = BuildAliasDictionary();

    public static bool TryParse(string? input, out ParsedCommand? command)
    {
        command = null;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string normalized = Normalize(input);
        if (normalized.Length == 0)
        {
            return false;
        }

        return Aliases.TryGetValue(normalized, out command);
    }

    private static string Normalize(string raw)
    {
        // Collapse consecutive whitespace and trim ends.
        var collapsed = new StringBuilder(raw.Length);
        bool prevSpace = false;
        foreach (char ch in raw.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace)
                {
                    collapsed.Append(' ');
                    prevSpace = true;
                }
            }
            else
            {
                collapsed.Append(ch);
                prevSpace = false;
            }
        }

        // Strip combining marks from decomposed Latin characters (e.g., DÉPLACER -> DEPLACER),
        // normalize Arabic letters (Alef variants, Ta Marbuta, Alef Maksura), and strip harakat/tatweel.
        var result = new StringBuilder(collapsed.Length);
        foreach (char ch in collapsed.ToString())
        {
            if (ch is (>= '\u064B' and <= '\u065F') or '\u0670' or '\u0640')
            {
                continue;
            }

            if (ch is 'أ' or 'إ' or 'آ' or 'ٱ')
            {
                result.Append('ا');
                continue;
            }

            if (ch == 'ة')
            {
                result.Append('ه');
                continue;
            }

            if (ch == 'ى')
            {
                result.Append('ي');
                continue;
            }

            if (ch <= '\u024F')
            {
                string decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
                foreach (char d in decomposed)
                {
                    if (CharUnicodeInfo.GetUnicodeCategory(d) != UnicodeCategory.NonSpacingMark)
                    {
                        result.Append(d);
                    }
                }
            }
            else
            {
                result.Append(ch);
            }
        }

        return result.ToString().ToUpperInvariant();
    }

    private static Dictionary<string, ParsedCommand> BuildAliasDictionary()
    {
        var map = new Dictionary<string, ParsedCommand>(StringComparer.OrdinalIgnoreCase);

        void RegisterTool(string toolId, params string[] names)
        {
            var cmd = new ParsedCommand(ParsedCommandKind.SelectTool, toolId, toolId);
            foreach (string name in names)
            {
                map[Normalize(name)] = cmd;
            }
        }

        void RegisterAction(ParsedCommandKind kind, string canonicalName, params string[] names)
        {
            var cmd = new ParsedCommand(kind, ToolId: null, canonicalName);
            foreach (string name in names)
            {
                map[Normalize(name)] = cmd;
            }
        }

        // Draw tools
        RegisterTool("Line", "L", "LINE", "LIGNE", "خط");
        RegisterTool("Rectangle", "REC", "RECT", "RECTANGLE", "مستطيل");
        RegisterTool("Polyline", "PL", "POLY", "POLYLINE", "POLYLIGNE", "خط متعدد");
        RegisterTool("Circle", "C", "CIRCLE", "CERCLE", "دائرة");
        RegisterTool("Arc", "A", "ARC", "قوس");
        RegisterTool("Hatch", "H", "BH", "HATCH", "HACHURE", "HACHURES", "تهشير");
        RegisterTool("Text", "T", "DT", "TEXT", "TEXTE", "نص");
        RegisterTool("Dimension", "D", "DIM", "DIMENSION", "COT", "COTATION", "أبعاد", "ابعاد", "ترقيم");

        // Modify tools
        RegisterTool("Move", "M", "MOVE", "DEPLACER", "تحريك");
        RegisterTool("Copy", "CO", "CP", "COPY", "COPIER", "نسخ");
        RegisterTool("Rotate", "RO", "ROTATE", "ROTATION", "تدوير");
        RegisterTool("Mirror", "MI", "MIRROR", "MIROIR", "انعكاس", "تناظر");
        RegisterTool("Offset", "O", "OFFSET", "DECALER", "إزاحة", "ازاحة");
        RegisterTool("Trim", "TR", "TRIM", "AJUSTER", "تقليص", "قص");
        RegisterTool("Extend", "EX", "EXTEND", "PROLONGER", "تمديد");
        RegisterTool("Fillet", "F", "FILLET", "RACCORD", "توصيل", "ركن");
        RegisterTool("Chamfer", "CHA", "CHAMFER", "CHANFREIN", "شطف");
        RegisterTool("Scale", "SC", "SCALE", "ECHELLE", "مقياس", "تحجيم");
        RegisterTool("Stretch", "ST", "STRETCH", "ETIRER", "مط");
        RegisterTool("Array", "AR", "ARRAY", "RESEAU", "مصفوفة", "تكرار");
        RegisterAction(ParsedCommandKind.Explode, "Explode", "EXP", "EXPLODE", "DECOMPOSER", "تفكيك");
        RegisterAction(ParsedCommandKind.Join, "Join", "J", "JOIN", "JOINDRE", "دمج", "ربط");
        RegisterAction(ParsedCommandKind.Delete, "Delete", "E", "DEL", "ERASE", "DELETE", "EFFACER", "مسح", "حذف");

        // Selection, Pan & View
        RegisterTool("Select", "S", "SEL", "SELECT", "SELECTION", "تحديد");
        RegisterTool("Pan", "P", "PAN", "MAIN", "يد", "تحريك العرض");
        RegisterAction(ParsedCommandKind.ZoomExtents, "ZoomExtents", "Z", "ZE", "ZOOM", "ZOOMEXTENTS", "احتواء");
        RegisterAction(ParsedCommandKind.ZoomIn, "ZoomIn", "ZI", "ZOOMIN", "+");
        RegisterAction(ParsedCommandKind.ZoomOut, "ZoomOut", "ZO", "ZOOMOUT", "-");

        // History & Grouping
        RegisterAction(ParsedCommandKind.Undo, "Undo", "U", "UNDO", "ANNULER", "تراجع");
        RegisterAction(ParsedCommandKind.Redo, "Redo", "REDO", "RETABLIR", "إعادة", "اعادة");
        RegisterAction(ParsedCommandKind.Group, "Group", "G", "GROUP", "GROUPER", "تجميع");
        RegisterAction(ParsedCommandKind.Ungroup, "Ungroup", "UG", "UNGROUP", "DISSOCIER", "فك التجميع");
        RegisterAction(ParsedCommandKind.ShowMetre, "Metre", "METRE", "QTY", "BOQ", "متري", "كشف", "حساب الكميات");
        RegisterAction(ParsedCommandKind.ShowHelp, "Help", "HELP", "AIDE", "?", "مساعدة", "اختصارات");

        return map;
    }
}
