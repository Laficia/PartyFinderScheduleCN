using System.Text;

namespace PartyFinderScheduleCN;

internal readonly record struct CommentHighlight(int Start, int Length);

internal sealed record CommentFilterResult(
    string? PublishText, IReadOnlyList<CommentHighlight> Highlights, bool Available, string? Error = null);

internal sealed partial class RecruitmentCommentFilter
{
    // Each option only inserts visible punctuation. Never substitute the actual word.
    private static readonly Func<string, string>[] Rewriters =
    [
        word => Insert(word, ".", word.Length / 2),
        word => Insert(word, ".", (word.Length + 1) / 2),
        word => Insert(word, "·", word.Length / 2),
        word => Insert(word, "-", word.Length / 2),
        word => string.Join('.', word.ToCharArray()),
        word => string.Join('·', word.ToCharArray())
    ];

    private static string Insert(string word, string separator, int at) =>
        word.Length < 2 ? word : word.Insert(at, separator);

    internal static CommentFilterResult Analyze(string original, IReadOnlySet<char> gameGlyphs,
        Func<string, string?> mask, Func<string, bool>? fits = null)
    {
        if (!PlainComment.IsValid(original, gameGlyphs))
            return new(null, [], false, "请检查留言长度或格式。");

        var masked = mask(original);
        if (masked is null)
            return new(original, [], false);
        if (masked == original)
            return new(original, [], true);
        if (FindHighlights(original, masked) is not { Count: > 0 } highlights)
            return new(null, [], true, "无法定位游戏屏蔽的留言文字，请修改后再试。");
        if (highlights.Any(hit => hit.Length < 2))
            return new(null, highlights, true, "标红处含单个屏蔽字，无法在字内加符号，请换个说法。");

        var attempted = new HashSet<string>(StringComparer.Ordinal);
        var tooLong = false;
        var unavailable = false;
        var probesLeft = 16;
        bool Passes(string text)
        {
            if (probesLeft == 0 || unavailable)
                return false;
            probesLeft--;
            var filtered = mask(text);
            unavailable = filtered is null;
            return filtered == text;
        }
        bool Accepted(string text)
        {
            if (text == original || !attempted.Add(text))
                return false;
            if (!PlainComment.IsValid(text, gameGlyphs) || fits?.Invoke(text) == false)
            {
                tooLong = true;
                return false;
            }
            return Passes(text);
        }

        foreach (var rewrite in Rewriters)
        {
            var candidate = Rewrite(original, highlights, rewrite);
            if (Accepted(candidate))
                return new(candidate, highlights, true);
            if (unavailable)
                break;
        }
        if (highlights.Count > 1 && probesLeft > highlights.Count && !unavailable)
        {
            var combined = new StringBuilder(original.Length + highlights.Count);
            var cursor = 0;
            foreach (var part in highlights)
            {
                var word = original.Substring(part.Start, part.Length);
                var tried = new HashSet<string>(StringComparer.Ordinal);
                string? chosen = null;
                foreach (var rewrite in Rewriters)
                {
                    // Reserve one check for the complete, combined sentence.
                    if (probesLeft <= 1 || unavailable)
                        break;
                    var attempt = rewrite(word);
                    if (tried.Add(attempt) && PlainComment.IsValid(attempt, gameGlyphs) && Passes(attempt))
                    {
                        chosen = attempt;
                        break;
                    }
                }
                if (chosen is null)
                    break;
                combined.Append(original.AsSpan(cursor, part.Start - cursor)).Append(chosen);
                cursor = part.Start + part.Length;
            }
            if (cursor == highlights[^1].Start + highlights[^1].Length)
            {
                var candidate = combined.Append(original.AsSpan(cursor)).ToString();
                if (Accepted(candidate))
                    return new(candidate, highlights, true);
            }
        }
        var reason = unavailable ? "游戏检测暂时不可用，未发送改写内容。" :
            tooLong ? "加符号后无法在 2 行、192 字节内通过检查，请缩短标红内容。" :
            "加符号后仍被屏蔽，请修改标红内容。";
        return new(null, highlights, !unavailable, reason);
    }

    private static List<CommentHighlight>? FindHighlights(string original, string masked)
    {
        if (masked.Length == original.Length)
        {
            var sameLength = new List<CommentHighlight>();
            var index = 0;
            while (index < original.Length)
            {
                if (original[index] == masked[index])
                {
                    index++;
                    continue;
                }
                if (masked[index] != '*')
                    break;
                var start = index;
                do { index++; } while (index < original.Length && masked[index] == '*' && original[index] != '*');
                sameLength.Add(new(start, index - start));
            }
            if (index == original.Length)
                return sameLength;
        }

        if (masked.Length > PlainComment.MaxBytes)
            return null;

        // The client can emit a different number of asterisks than the characters it masked.
        var tokens = new List<(char Literal, int Stars)>();
        for (var index = 0; index < masked.Length;)
        {
            var start = index++;
            if (masked[start] != '*')
                tokens.Add((masked[start], 0));
            else
            {
                while (index < masked.Length && masked[index] == '*')
                    index++;
                tokens.Add((default, index - start));
            }
        }

        var length = original.Length;
        const int impossible = 1_000_000;
        var costs = new int[tokens.Count + 1, length + 1];
        var next = new int[tokens.Count, length + 1];
        for (var index = 0; index < length; index++)
            costs[tokens.Count, index] = impossible;

        for (var i = tokens.Count - 1; i >= 0; i--)
        {
            var token = tokens[i];
            for (var index = 0; index <= length; index++)
            {
                costs[i, index] = impossible;
                if (token.Stars == 0)
                {
                    if (index < length && original[index] == token.Literal)
                    {
                        costs[i, index] = costs[i + 1, index + 1];
                        next[i, index] = index + 1;
                    }
                    continue;
                }

                for (var end = index + 1; end <= length; end++)
                {
                    var cost = costs[i + 1, end] + Math.Abs(end - index - token.Stars);
                    if (cost >= costs[i, index])
                        continue;
                    costs[i, index] = cost;
                    next[i, index] = end;
                }
            }
        }

        if (costs[0, 0] == impossible)
            return null;

        var parts = new List<CommentHighlight>();
        for (int i = 0, index = 0; i < tokens.Count; i++)
        {
            var end = next[i, index];
            if (tokens[i].Stars > 0)
            {
                var start = index;
                while (start < end && original[start] == '*')
                    start++;
                var last = end;
                while (last > start && original[last - 1] == '*')
                    last--;
                if (last > start)
                    parts.Add(new(start, last - start));
            }
            index = end;
        }
        return parts;
    }

    private static string Rewrite(string original, List<CommentHighlight> highlights, Func<string, string> rewrite)
    {
        var output = new StringBuilder(original.Length);
        var cursor = 0;
        foreach (var part in highlights)
        {
            output.Append(original.AsSpan(cursor, part.Start - cursor));
            output.Append(rewrite(original.Substring(part.Start, part.Length)));
            cursor = part.Start + part.Length;
        }
        output.Append(original.AsSpan(cursor));
        return output.ToString();
    }
}
