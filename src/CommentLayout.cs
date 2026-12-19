using Dalamud.Interface.GameFonts;

namespace PartyFinderScheduleCN;

// CN LfgCondition.uld: input 22, component 1011, Axis 12. The text node
// leaves 10 units on either side of a 428-unit field, before UI scaling.
internal sealed class CommentLayout(FdtReader? font)
{
    private const int LineWidth = 428 - 2 * 10;
    public const int MaxLines = 2;
    private readonly Dictionary<string, Measurement> cache = new(StringComparer.Ordinal);

    internal readonly record struct Measurement(int Bytes, int Lines, int OverflowIndex, int SecondLineIndex = -1)
    {
        public bool Exceeded => Bytes > PlainComment.MaxBytes || Lines > MaxLines;
        public string Counter => Bytes > PlainComment.MaxBytes
            ? $"{Bytes}/{PlainComment.MaxBytes} 字节"
            : $"{Lines}/{MaxLines} 行 · {Bytes}/{PlainComment.MaxBytes} 字节";

        public string? Error => Bytes > PlainComment.MaxBytes
            ? $"留言使用了 {Bytes} 字节，游戏上限为 {PlainComment.MaxBytes} 字节。"
            : Lines > MaxLines ? $"游戏留言最多 2 行，从第 {OverflowIndex + 1} 个字符起排到第 3 行。" : null;
    }

    public string? Validate(string? text) =>
        text.AsSpan().ContainsAny("\r\n\u0085\u2028\u2029") ? "请删除手动换行，由游戏自动折行。" : Measure(text).Error;

    public Measurement Measure(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return new(0, 0, -1);
        if (cache.TryGetValue(text, out var known))
            return known;
        var bytes = PlainComment.ByteCount(text);
        if (bytes > PlainComment.MaxBytes)
            return new(bytes, 0, -1);

        // Native drafts can contain supplementary glyphs. The SDK lays out UTF-16
        // units individually, so give a surrogate pair one full-width cell.
        var display = text;
        if (text.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF') >= 0)
        {
            var normalized = new System.Text.StringBuilder(text.Length);
            foreach (var rune in text.EnumerateRunes())
                normalized.Append(rune.IsBmp ? (char)rune.Value : '口');
            display = normalized.ToString();
        }
        var result = font is null ? Estimate(display, bytes) : Layout(display, bytes, font);
        if (display.Length != text.Length)
        {
            int SourceIndex(int position)
            {
                if (position < 0)
                    return -1;
                var i = 0;
                while (position-- > 0)
                    i += char.IsSurrogatePair(text, i) ? 2 : 1;
                return i;
            }
            result = result with { OverflowIndex = SourceIndex(result.OverflowIndex), SecondLineIndex = SourceIndex(result.SecondLineIndex) };
        }
        // Retain only the counts, never the per-glyph layout or an unbounded edit history.
        if (cache.Count >= 128)
            cache.Clear();
        cache[text] = result;
        return result;
    }

    private static Measurement Layout(string text, int bytes, FdtReader font)
    {
        var plan = new GameFontLayoutPlan.Builder(default, font, text).WithMaxWidth(LineWidth).Build();
        var lines = 0;
        var second = -1;
        var overflow = -1;
        var index = 0;
        float? lastY = null;
        foreach (var glyph in plan.Elements)
        {
            if (lastY != glyph.Y)
            {
                lastY = glyph.Y;
                if (++lines == 2)
                    second = index;
                if (lines == MaxLines + 1)
                    overflow = index;
            }
            index++;
        }
        return new(bytes, lines, overflow, second);
    }

    // Conservative widths for installations where the CN font table could not be loaded.
    private static Measurement Estimate(string text, int bytes)
    {
        var width = 0;
        var lines = 1;
        var second = -1;
        var overflow = -1;
        for (var i = 0; i < text.Length; i++)
        {
            var advance = text[i] switch
            {
                '\n' => 0,
                ' ' or ':' or '.' or 'i' or 'l' => 4,
                >= '0' and <= '9' => 8,
                >= '\uE000' and <= '\uF8FF' => 24,
                _ => 12
            };
            if (advance == 0 || width + advance > LineWidth)
            {
                width = 0;
                if (++lines == 2)
                    second = i;
                if (lines == MaxLines + 1)
                    overflow = i;
            }
            width += advance;
        }
        return new(bytes, lines, overflow, second);
    }
}
