using System.Text;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;

namespace PartyFinderScheduleCN;

internal static class NativeComment
{
    public static bool CanStore(ReadOnlySpan<byte> bytes) =>
        !bytes.IsEmpty && bytes.Length <= PlainComment.MaxBytes && TryRead(bytes, null);

    public static string? Validate(ReadOnlySpan<byte> bytes, CommentLayout layout)
    {
        // Existing manual listings can be empty. The raw byte limit also
        // includes game formatting; only the visible text consumes line width.
        if (bytes.IsEmpty)
            return null;
        if (bytes.Length > PlainComment.MaxBytes)
            return $"留言使用了 {bytes.Length} 字节，游戏上限为 {PlainComment.MaxBytes} 字节。";

        var visible = new StringBuilder(bytes.Length);
        if (!TryRead(bytes, visible))
            return "无法核对游戏留言的行数，请改用普通文字或游戏图标。";
        return layout.Validate(visible.ToString());
    }

    public static string? VisibleText(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty || bytes.Length > PlainComment.MaxBytes)
            return null;
        var visible = new StringBuilder(bytes.Length);
        return TryRead(bytes, visible) ? visible.ToString() : null;
    }

    // Insert only into text runs, preserving the original icon and formatting payloads verbatim.
    public static byte[]? WithSeparators(ReadOnlySpan<byte> bytes, string outgoing, CommentLayout layout)
    {
        if (bytes.IsEmpty || bytes.Length > PlainComment.MaxBytes || layout.Validate(outgoing) is not null)
            return null;
        var source = new StringBuilder(bytes.Length);
        var offsets = new List<int>(bytes.Length);
        if (!TryRead(bytes, source, offsets) || source.Length != offsets.Count)
            return null;
        var output = new List<byte>(bytes.Length);
        var cursor = 0;
        var target = 0;
        for (var i = 0; i < source.Length; i++)
        {
            if (target >= outgoing.Length)
                return null;
            if (source[i] != outgoing[target])
            {
                var offset = offsets[i];
                if (i == 0 || offset < cursor || outgoing[target] is not ('.' or '·' or '-'))
                    return null;
                output.AddRange(bytes[cursor..offset]);
                cursor = offset;
                output.AddRange(Encoding.UTF8.GetBytes(outgoing[target++].ToString()));
            }
            if (target >= outgoing.Length || source[i] != outgoing[target++])
                return null;
        }
        if (target != outgoing.Length)
            return null;
        output.AddRange(bytes[cursor..]);
        var result = output.ToArray();
        return VisibleText(result) == outgoing && Validate(result, layout) is null ? result : null;
    }

    private static bool TryRead(ReadOnlySpan<byte> bytes, StringBuilder? visible, List<int>? offsets = null)
    {
        if (bytes.Contains((byte)0))
            return false;
        foreach (var payload in new ReadOnlySeStringSpan(bytes))
        {
            if (payload.Type == ReadOnlySePayloadType.Text)
            {
                foreach (var value in payload.Body)
                    if (value < 0x20 || value == 0x7F)
                        return false;
                if (!System.Text.Unicode.Utf8.IsValid(payload.Body))
                    return false;
                if (visible is not null)
                {
                    var text = Encoding.UTF8.GetString(payload.Body);
                    visible.Append(text);
                    if (offsets is not null)
                    {
                        if (!bytes.Overlaps(payload.Body, out var offset))
                            return false;
                        foreach (var rune in text.EnumerateRunes())
                        {
                            if (!rune.IsBmp)
                                return false;
                            offsets.Add(offset);
                            offset += rune.Utf8SequenceLength;
                        }
                    }
                }
                continue;
            }
            if (payload.Type != ReadOnlySePayloadType.Macro || !payload.Validate())
                return false;
            switch (payload.MacroCode)
            {
                case MacroCode.Icon or MacroCode.Icon2:
                    offsets?.Add(-1);
                    visible?.Append('\uE0C0'); // Wide CN icon, not the raw formatting bytes.
                    break;
                case MacroCode.NonBreakingSpace:
                    offsets?.Add(-1);
                    visible?.Append('\u00A0');
                    break;
                case MacroCode.Hyphen:
                    offsets?.Add(-1);
                    visible?.Append('-');
                    break;
                case MacroCode.Color or MacroCode.EdgeColor or MacroCode.ShadowColor or
                     MacroCode.ColorType or MacroCode.EdgeColorType or MacroCode.Bold or
                     MacroCode.Italic or MacroCode.SoftHyphen:
                    break;
                default:
                    // In particular, auto-translate entries can expand into whole words.
                    return false;
            }
        }
        return true;
    }
}
