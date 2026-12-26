using SkiaSharp;
using SkiaSharp.HarfBuzz;
using SpearCAD.Core.Geometry;
using System.Globalization;

namespace SpearCAD.App.Rendering;

/// <summary>
/// A visually ordered directional run produced by <see cref="TextShapingService.SplitVisualRuns"/>.
/// </summary>
public readonly record struct VisualTextRun(string Text, bool IsRtl);

/// <summary>
/// Provides HarfBuzz-shaped multilingual text measurement and rendering (English, French, and Arabic ligatures)
/// with BiDi directional run segmentation using SkiaSharp 3.x non-obsolete <see cref="SKFont"/> and <see cref="SKShaper"/> APIs.
/// </summary>
public sealed class TextShapingService : IDisposable
{
    private const float ReferenceMeasureFontSize = 100f;

    private enum BidiType
    {
        L,
        R,
        EN,
        AN,
        NSM,
        CS,
        ES,
        ET,
        N
    }

    private readonly record struct LogicalRun(string Text, int Level, bool IsPureNeutral);

    private readonly SKTypeface _typeface;
    private readonly bool _ownsTypeface;
    private readonly SKShaper _shaper;
    private readonly SKFont _referenceMeasureFont;
    private readonly SKPaint _worldTextPaint;
    private readonly Dictionary<int, SKFont> _fontCache = new();

    public TextShapingService()
    {
        (_typeface, _ownsTypeface) = ResolveArabicCapableTypeface();
        _shaper = new SKShaper(_typeface);
        _referenceMeasureFont = new SKFont(_typeface, ReferenceMeasureFontSize) { Subpixel = true };
        _worldTextPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };
    }

    public SKTypeface Typeface => _typeface;
    public SKShaper Shaper => _shaper;

    /// <summary>
    /// Splits <paramref name="text"/> into visually ordered left-to-right runs using UAX #9-aligned
    /// directional run segmentation so mixed Arabic RTL and digits/Latin LTR labels render accurately.
    /// </summary>
    public static IReadOnlyList<VisualTextRun> SplitVisualRuns(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<VisualTextRun>();
        }

        if (!ContainsRtlOrArabicIndic(text))
        {
            return [new VisualTextRun(text, IsRtl: false)];
        }

        int n = text.Length;
        var types = new BidiType[n];
        for (int i = 0; i < n; i++)
        {
            types[i] = ClassifyChar(text[i]);
        }

        // Determine paragraph base level from first strong directional character.
        int baseLevel = 0;
        for (int i = 0; i < n; i++)
        {
            if (types[i] == BidiType.R)
            {
                baseLevel = 1;
                break;
            }

            if (types[i] == BidiType.L)
            {
                baseLevel = 0;
                break;
            }
        }

        BidiType baseDir = baseLevel == 1 ? BidiType.R : BidiType.L;

        // Resolve NSM to the preceding resolved type (or base direction at index 0).
        for (int i = 0; i < n; i++)
        {
            if (types[i] == BidiType.NSM)
            {
                types[i] = i > 0 ? types[i - 1] : baseDir;
            }
        }

        // Resolve weak number separators and terminators (keeping 4.50, 1:50, 90°, -5 intact).
        for (int i = 0; i < n; i++)
        {
            if (types[i] == BidiType.CS)
            {
                if (i > 0 && i + 1 < n)
                {
                    if (types[i - 1] == BidiType.EN && types[i + 1] == BidiType.EN)
                    {
                        types[i] = BidiType.EN;
                        continue;
                    }

                    if (types[i - 1] == BidiType.AN && types[i + 1] == BidiType.AN)
                    {
                        types[i] = BidiType.AN;
                        continue;
                    }
                }

                types[i] = BidiType.N;
            }
            else if (types[i] == BidiType.ES)
            {
                bool betweenEn = i > 0 && i + 1 < n && types[i - 1] == BidiType.EN && types[i + 1] == BidiType.EN;
                bool leadingSignBeforeEn = i + 1 < n && types[i + 1] == BidiType.EN &&
                    (i == 0 || types[i - 1] is not (BidiType.L or BidiType.R or BidiType.EN or BidiType.AN));
                types[i] = (betweenEn || leadingSignBeforeEn) ? BidiType.EN : BidiType.N;
            }
        }

        for (int i = 0; i < n; i++)
        {
            if (types[i] == BidiType.ET)
            {
                bool adjEn = (i > 0 && types[i - 1] == BidiType.EN) ||
                             (i + 1 < n && types[i + 1] == BidiType.EN);
                types[i] = adjEn ? BidiType.EN : BidiType.N;
            }
        }

        for (int i = n - 1; i >= 0; i--)
        {
            if (types[i] == BidiType.ET)
            {
                types[i] = (i + 1 < n && types[i + 1] == BidiType.EN) ? BidiType.EN : BidiType.N;
            }
        }

        // Promote European numbers following a strong LTR character to L (e.g., "F2").
        BidiType lastStrong = baseDir;
        for (int i = 0; i < n; i++)
        {
            if (types[i] is BidiType.L or BidiType.R)
            {
                lastStrong = types[i];
            }
            else if (types[i] == BidiType.EN && lastStrong == BidiType.L)
            {
                types[i] = BidiType.L;
            }
        }

        // Resolve paired brackets (...) and [...] based on enclosed strong types.
        ResolveBrackets(text, types);

        // Resolve neutral runs against surrounding directional runs or paragraph base direction.
        for (int i = 0; i < n;)
        {
            if (types[i] != BidiType.N)
            {
                i++;
                continue;
            }

            int start = i;
            while (i < n && types[i] == BidiType.N)
            {
                i++;
            }

            BidiType prev = baseDir;
            for (int p = start - 1; p >= 0; p--)
            {
                if (types[p] != BidiType.N)
                {
                    prev = types[p] is BidiType.EN or BidiType.AN ? BidiType.R : types[p];
                    break;
                }
            }

            BidiType next = baseDir;
            for (int q = i; q < n; q++)
            {
                if (types[q] != BidiType.N)
                {
                    next = types[q] is BidiType.EN or BidiType.AN ? BidiType.R : types[q];
                    break;
                }
            }

            BidiType resolved = prev == next ? prev : baseDir;
            for (int k = start; k < i; k++)
            {
                types[k] = resolved;
            }
        }

        // Assign embedding levels (0, 1, 2).
        var levels = new int[n];
        for (int i = 0; i < n; i++)
        {
            levels[i] = baseLevel == 0
                ? types[i] switch
                {
                    BidiType.L => 0,
                    BidiType.R => 1,
                    _ => 2
                }
                : types[i] == BidiType.R ? 1 : 2;
        }

        // Group contiguous characters by level and split boundary neutrals on odd-level RTL runs.
        var logicalRuns = new List<LogicalRun>();
        for (int i = 0; i < n;)
        {
            int runStart = i;
            int runLevel = levels[i];
            while (i < n && levels[i] == runLevel)
            {
                i++;
            }

            if (runLevel % 2 == 1)
            {
                AddOddLevelSegments(text, runStart, i, runLevel, logicalRuns);
            }
            else
            {
                logicalRuns.Add(new LogicalRun(text[runStart..i], runLevel, IsPureNeutral: false));
            }
        }

        // UAX #9 Rule L2: reverse maximal contiguous slices from maxLevel down to minOddLevel.
        int maxLevel = 0;
        int minOddLevel = int.MaxValue;
        foreach (LogicalRun run in logicalRuns)
        {
            if (run.Level > maxLevel)
            {
                maxLevel = run.Level;
            }

            if (run.Level % 2 == 1 && run.Level < minOddLevel)
            {
                minOddLevel = run.Level;
            }
        }

        if (minOddLevel <= maxLevel)
        {
            for (int lvl = maxLevel; lvl >= minOddLevel; lvl--)
            {
                int idx = 0;
                while (idx < logicalRuns.Count)
                {
                    if (logicalRuns[idx].Level < lvl)
                    {
                        idx++;
                        continue;
                    }

                    int sliceStart = idx;
                    while (idx < logicalRuns.Count && logicalRuns[idx].Level >= lvl)
                    {
                        idx++;
                    }

                    logicalRuns.Reverse(sliceStart, idx - sliceStart);
                }
            }
        }

        var result = new List<VisualTextRun>(logicalRuns.Count);
        foreach (LogicalRun run in logicalRuns)
        {
            result.Add(new VisualTextRun(run.Text, IsRtl: run.Level % 2 == 1));
        }

        return result;
    }

    /// <summary>
    /// Computes the exact shaped advance width in screen/font pixels for <paramref name="text"/>
    /// using BiDi directional runs and <see cref="SKShaper"/>.
    /// </summary>
    public float MeasurePixelWidth(string text, SKFont font)
    {
        IReadOnlyList<VisualTextRun> runs = SplitVisualRuns(text);
        if (runs.Count == 0)
        {
            return 0f;
        }

        if (runs.Count == 1)
        {
            return _shaper.Shape(runs[0].Text, font).Width;
        }

        float total = 0f;
        foreach (VisualTextRun run in runs)
        {
            total += _shaper.Shape(run.Text, font).Width;
        }

        return total;
    }

    /// <summary>
    /// Draws BiDi-segmented, HarfBuzz-shaped text at (<paramref name="x"/>, <paramref name="y"/>).
    /// </summary>
    public void DrawShapedText(SKCanvas canvas, string text, float x, float y, SKFont font, SKPaint paint)
    {
        IReadOnlyList<VisualTextRun> runs = SplitVisualRuns(text);
        if (runs.Count == 0)
        {
            return;
        }

        if (runs.Count == 1)
        {
            canvas.DrawShapedText(_shaper, runs[0].Text, x, y, SKTextAlign.Left, font, paint);
            return;
        }

        float cursorX = x;
        foreach (VisualTextRun run in runs)
        {
            canvas.DrawShapedText(_shaper, run.Text, cursorX, y, SKTextAlign.Left, font, paint);
            cursorX += _shaper.Shape(run.Text, font).Width;
        }
    }

    /// <summary>
    /// Computes the exact shaped advance width in world meters for <paramref name="text"/>
    /// at <paramref name="textHeightWorld"/>.
    /// </summary>
    public double MeasureWorldWidth(string text, double textHeightWorld)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Math.Max(0.05, textHeightWorld) * 0.5;
        }

        float pixelWidth = MeasurePixelWidth(text, _referenceMeasureFont);
        double widthWorld = (pixelWidth / ReferenceMeasureFontSize) * textHeightWorld;
        return Math.Max(textHeightWorld * 0.4, widthWorld);
    }

    /// <summary>
    /// Renders shaped text at <paramref name="screenBaselineOrigin"/> rotated by <paramref name="screenRotationDegrees"/>.
    /// </summary>
    public void DrawShapedWorldText(
        SKCanvas canvas,
        string text,
        Point2D screenBaselineOrigin,
        float pixelFontSize,
        float screenRotationDegrees,
        SKColor color,
        bool centerHorizontally = false,
        bool centerVertically = false,
        bool rightAligned = false)
    {
        if (string.IsNullOrWhiteSpace(text) || pixelFontSize < 2.0f)
        {
            return;
        }

        IReadOnlyList<VisualTextRun> runs = SplitVisualRuns(text);
        if (runs.Count == 0)
        {
            return;
        }

        SKFont font = GetOrCreateFont(pixelFontSize);
        _worldTextPaint.Color = color;
        SKPaint paint = _worldTextPaint;

        float baselineY = 0f;
        if (centerVertically)
        {
            float capHeight = font.Metrics.CapHeight > 0.5f
                ? font.Metrics.CapHeight
                : pixelFontSize * 0.70f;
            baselineY = capHeight * 0.5f;
        }

        canvas.Save();
        canvas.Translate((float)screenBaselineOrigin.X, (float)screenBaselineOrigin.Y);
        if (Math.Abs(screenRotationDegrees) > 0.01f)
        {
            canvas.RotateDegrees(screenRotationDegrees);
        }

        if (runs.Count == 1)
        {
            SKTextAlign align = centerHorizontally
                ? SKTextAlign.Center
                : rightAligned
                    ? SKTextAlign.Right
                    : SKTextAlign.Left;
            canvas.DrawShapedText(_shaper, runs[0].Text, 0f, baselineY, align, font, paint);
        }
        else
        {
            float[] widths = new float[runs.Count];
            float totalWidth = 0f;
            for (int i = 0; i < runs.Count; i++)
            {
                float w = _shaper.Shape(runs[i].Text, font).Width;
                widths[i] = w;
                totalWidth += w;
            }

            float cursorX = centerHorizontally
                ? -totalWidth * 0.5f
                : rightAligned
                    ? -totalWidth
                    : 0f;
            for (int i = 0; i < runs.Count; i++)
            {
                canvas.DrawShapedText(_shaper, runs[i].Text, cursorX, baselineY, SKTextAlign.Left, font, paint);
                cursorX += widths[i];
            }
        }

        canvas.Restore();
    }

    private static bool ContainsRtlOrArabicIndic(string text)
    {
        foreach (char ch in text)
        {
            if (IsStrongRtlChar(ch) || IsArabicIndicDigit(ch))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsStrongRtlChar(char ch) =>
        ch is (>= '\u0590' and <= '\u05FF')
            or '\u061C'
            or '\u200F'
            or (>= '\u0600' and <= '\u06FF'
                and not '\u060C' // Arabic comma ،
                and not '\u061B' // Arabic semicolon ؛
                and not '\u061F' // Arabic question mark ؟
                and not '\u066A' // Arabic percent ٪
                and not '\u066B' // Arabic decimal separator ٫
                and not '\u066C' // Arabic thousands separator ٬
                and not (>= '\u0660' and <= '\u0669')
                and not (>= '\u06F0' and <= '\u06F9')
                and not (>= '\u064B' and <= '\u065F')
                and not '\u0670'
                and not (>= '\u06D6' and <= '\u06ED'))
            or (>= '\u0750' and <= '\u077F')
            or (>= '\u0870' and <= '\u08FF')
            or (>= '\uFB50' and <= '\uFDFF')
            or (>= '\uFE70' and <= '\uFEFF');

    private static bool IsArabicIndicDigit(char ch) =>
        ch is (>= '\u0660' and <= '\u0669') or (>= '\u06F0' and <= '\u06F9');

    private static bool IsNeutralForBoundarySplit(char ch) =>
        char.IsWhiteSpace(ch) || (!IsStrongRtlChar(ch) && !char.IsLetterOrDigit(ch));

    private static BidiType ClassifyChar(char ch)
    {
        if (IsArabicIndicDigit(ch))
        {
            return BidiType.AN;
        }

        if (ch is (>= '\u064B' and <= '\u065F') or '\u0670' or (>= '\u06D6' and <= '\u06ED') ||
            CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
        {
            return BidiType.NSM;
        }

        if (IsStrongRtlChar(ch))
        {
            return BidiType.R;
        }

        if (ch is (>= '0' and <= '9') or '¹' or '²' or '³')
        {
            return BidiType.EN;
        }

        if (ch is '.' or ',' or ':' or '/' or '\u066B' or '\u066C')
        {
            return BidiType.CS;
        }

        if (ch is '+' or '-')
        {
            return BidiType.ES;
        }

        if (ch is '%' or '°' or '±' or '$' or '€' or '\u066A')
        {
            return BidiType.ET;
        }

        if (ch == '\u200E' || char.IsLetter(ch))
        {
            return BidiType.L;
        }

        return BidiType.N;
    }

    private static void ResolveBrackets(string text, BidiType[] types)
    {
        var openStack = new Stack<int>();
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch is '(' or '[' or '{' or '<')
            {
                openStack.Push(i);
            }
            else if (ch is ')' or ']' or '}' or '>')
            {
                char expectedOpen = ch switch
                {
                    ')' => '(',
                    ']' => '[',
                    '}' => '{',
                    _ => '<'
                };
                int matchIndex = -1;
                var popped = new List<int>();
                while (openStack.Count > 0)
                {
                    int candidate = openStack.Pop();
                    if (text[candidate] == expectedOpen)
                    {
                        matchIndex = candidate;
                        break;
                    }

                    popped.Add(candidate);
                }

                if (matchIndex < 0)
                {
                    for (int k = popped.Count - 1; k >= 0; k--)
                    {
                        openStack.Push(popped[k]);
                    }
                    continue;
                }

                bool hasL = false;
                bool hasR = false;
                for (int k = matchIndex + 1; k < i; k++)
                {
                    if (types[k] == BidiType.L)
                    {
                        hasL = true;
                    }
                    else if (types[k] is BidiType.R or BidiType.AN)
                    {
                        hasR = true;
                    }
                }

                if (hasL && !hasR)
                {
                    types[matchIndex] = BidiType.L;
                    types[i] = BidiType.L;
                }
                else if (hasR && !hasL)
                {
                    types[matchIndex] = BidiType.R;
                    types[i] = BidiType.R;
                }
            }
        }
    }

    private static void AddOddLevelSegments(
        string text,
        int start,
        int end,
        int level,
        List<LogicalRun> output)
    {
        bool hasStrongRtl = false;
        for (int i = start; i < end; i++)
        {
            if (IsStrongRtlChar(text[i]))
            {
                hasStrongRtl = true;
                break;
            }
        }

        if (!hasStrongRtl)
        {
            output.Add(new LogicalRun(ReverseAndMirrorNeutralRtl(text[start..end]), level, IsPureNeutral: true));
            return;
        }

        int coreStart = start;
        while (coreStart < end && IsNeutralForBoundarySplit(text[coreStart]))
        {
            coreStart++;
        }

        int coreEnd = end;
        while (coreEnd > coreStart && IsNeutralForBoundarySplit(text[coreEnd - 1]))
        {
            coreEnd--;
        }

        if (coreStart > start)
        {
            string leading = text[start..coreStart];
            output.Add(new LogicalRun(ReverseAndMirrorNeutralRtl(leading), level, IsPureNeutral: true));
        }

        output.Add(new LogicalRun(text[coreStart..coreEnd], level, IsPureNeutral: false));

        if (coreEnd < end)
        {
            string trailing = text[coreEnd..end];
            output.Add(new LogicalRun(ReverseAndMirrorNeutralRtl(trailing), level, IsPureNeutral: true));
        }
    }

    private static string ReverseAndMirrorNeutralRtl(string slice)
    {
        if (slice.Length == 0)
        {
            return slice;
        }

        char[] chars = new char[slice.Length];
        for (int i = 0; i < slice.Length; i++)
        {
            char ch = slice[slice.Length - 1 - i];
            chars[i] = ch switch
            {
                '(' => ')',
                ')' => '(',
                '[' => ']',
                ']' => '[',
                '{' => '}',
                '}' => '{',
                '<' => '>',
                '>' => '<',
                _ => ch
            };
        }

        return new string(chars);
    }

    private SKFont GetOrCreateFont(float pixelFontSize)
    {
        int key = Math.Max(4, (int)Math.Round(pixelFontSize * 4f));
        if (_fontCache.TryGetValue(key, out SKFont? cached))
        {
            return cached;
        }

        if (_fontCache.Count >= 64)
        {
            foreach (SKFont existing in _fontCache.Values)
            {
                existing.Dispose();
            }
            _fontCache.Clear();
        }

        var font = new SKFont(_typeface, key * 0.25f) { Subpixel = true };
        _fontCache[key] = font;
        return font;
    }

    private static (SKTypeface Typeface, bool OwnsTypeface) ResolveArabicCapableTypeface()
    {
        string[] candidates = ["Segoe UI", "Tahoma", "Arial"];
        foreach (string family in candidates)
        {
            SKTypeface? candidate = SKTypeface.FromFamilyName(family);
            if (candidate is not null)
            {
                using var probeFont = new SKFont(candidate);
                if (probeFont.ContainsGlyph('غ'))
                {
                    return (candidate, true);
                }
            }

            candidate?.Dispose();
        }

        SKTypeface? matched = SKFontManager.Default.MatchCharacter('غ');
        if (matched is not null)
        {
            return (matched, !ReferenceEquals(matched, SKTypeface.Default));
        }

        SKTypeface? fallback = SKTypeface.FromFamilyName("Segoe UI");
        if (fallback is not null)
        {
            return (fallback, !ReferenceEquals(fallback, SKTypeface.Default));
        }

        return (SKTypeface.Default, false);
    }

    public void Dispose()
    {
        foreach (SKFont cached in _fontCache.Values)
        {
            cached.Dispose();
        }
        _fontCache.Clear();
        _referenceMeasureFont.Dispose();
        _worldTextPaint.Dispose();
        _shaper.Dispose();
        if (_ownsTypeface)
        {
            _typeface.Dispose();
        }
    }
}
