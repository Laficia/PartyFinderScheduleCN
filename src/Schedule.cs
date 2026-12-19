using System.Globalization;
using System.Text;

namespace PartyFinderScheduleCN;

public enum RecruitmentCategory
{
    Hunt, Fates, Treasure,
    None, Roulette, Dungeons, Guildhests, Trials, Raids, HighEndDuty, PvP, GoldSaucer,
    Gathering, DeepDungeons, FieldOperations, VariantAndCriterion
}
public enum RecruitmentScope { World, CrossWorld }

internal static class RecruitmentCategories
{
    // Native CN recruitment editor order. The first item is “无”, while the search window uses “全部”.
    public static readonly (RecruitmentCategory Category, string Name)[] InGameOrder =
    [
        (RecruitmentCategory.None, "无"),
        (RecruitmentCategory.Roulette, "随机任务"),
        (RecruitmentCategory.Dungeons, "迷宫挑战"),
        (RecruitmentCategory.Guildhests, "行会令"),
        (RecruitmentCategory.Trials, "讨伐歼灭战"),
        (RecruitmentCategory.Raids, "大型任务"),
        (RecruitmentCategory.HighEndDuty, "高难度任务"),
        (RecruitmentCategory.PvP, "对战"),
        (RecruitmentCategory.GoldSaucer, "金碟游乐场"),
        (RecruitmentCategory.Fates, "危命任务"),
        (RecruitmentCategory.Treasure, "寻宝"),
        (RecruitmentCategory.Hunt, "怪物狩猎"),
        (RecruitmentCategory.Gathering, "采集活动"),
        (RecruitmentCategory.DeepDungeons, "深层迷宫"),
        (RecruitmentCategory.FieldOperations, "特殊场景探索"),
        (RecruitmentCategory.VariantAndCriterion, "特殊迷宫探索")
    ];

    public static int Index(RecruitmentCategory category) => Array.FindIndex(InGameOrder, entry => entry.Category == category);
    public static string Name(RecruitmentCategory category)
    {
        var index = Index(category);
        return index >= 0 ? InGameOrder[index].Name : "未知分类";
    }
}

public sealed record Plan
{
    internal const int MaxItemLevel = 999;
    private static readonly string[] TimeFormats = ["H:mm", "HH:mm"];

    public Guid Id { get; init; } = Guid.NewGuid();
    public bool Enabled { get; init; } = true;
    public string Start { get; init; } = "20:00";
    public string End { get; init; } = "21:00";
    public string Comment { get; init; } = "";
    public RecruitmentCategory Category { get; init; }
    public RecruitmentScope Scope { get; init; } = RecruitmentScope.CrossWorld;
    public int? MinimumItemLevel { get; init; }
    public bool? LockBeastmaster { get; init; }
    public int RenewWhenRemainingMinutes { get; init; } = 10;

    public string? Validate(IReadOnlySet<char>? gameGlyphs = null)
    {
        if (!TryGetTimes(out _, out _))
            return "请输入两个不同的北京时间，例如 4:00 或 04:00。";
        var bytes = PlainComment.ByteCount(Comment);
        if (bytes > PlainComment.MaxBytes)
            return $"留言使用了 {bytes} 字节，游戏上限为 {PlainComment.MaxBytes} 字节。";
        if (!PlainComment.IsValid(Comment, gameGlyphs))
            return "请输入单行招募留言，可使用普通文字和游戏支持的图标。";
        if (!Enum.IsDefined(Category) || !Enum.IsDefined(Scope) || RenewWhenRemainingMinutes is < 1 or > 59)
            return "请选择有效的分类和范围，并将续期阈值设为 1–59 分钟。";
        if (MinimumItemLevel is < 0 or > MaxItemLevel)
            return $"招募装等须在 0–{MaxItemLevel} 之间。留空沿用游戏设置。";
        return null;
    }

    internal bool EndsNextDay() => TryGetTimes(out var start, out var end) && end < start;

    internal string? FormatDuration()
    {
        if (!TryGetTimes(out var start, out var end))
            return null;
        var span = end > start ? end - start : TimeSpan.FromDays(1) - (start - end);
        var totalMinutes = (int)Math.Round(span.TotalMinutes);
        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        return hours == 0 ? $"{minutes} 分钟" : minutes == 0 ? $"{hours} 小时" : $"{hours} 小时 {minutes} 分";
    }

    internal bool TryGetTimes(out TimeOnly start, out TimeOnly end)
    {
        var validStart = TryParseTime(Start, out start);
        var validEnd = TryParseTime(End, out end);
        return validStart && validEnd && start != end;
    }

    private static bool TryParseTime(string? input, out TimeOnly value) =>
        TimeOnly.TryParseExact(input?.Trim().Replace('：', ':'), TimeFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out value);

    internal Plan NormalizeTimes() => TryGetTimes(out var start, out var end)
        ? this with { Start = start.ToString("HH:mm", CultureInfo.InvariantCulture), End = end.ToString("HH:mm", CultureInfo.InvariantCulture) }
        : this;
}

internal static class PlainComment
{
    public const int MaxBytes = 192;

    public static int ByteCount(string? text) => text is null ? 0 : Encoding.UTF8.GetByteCount(text);

    public static bool IsValid(string? text, IReadOnlySet<char>? gameGlyphs = null)
    {
        if (string.IsNullOrWhiteSpace(text) || ByteCount(text) > MaxBytes)
            return false;

        foreach (var character in text)
        {
            var category = char.GetUnicodeCategory(character);
            if (category == UnicodeCategory.PrivateUse)
            {
                if (gameGlyphs?.Contains(character) != true)
                    return false;
                continue;
            }
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ||
                character is '\uFFFD' or '\u034F' or '\u115F' or '\u1160' or '\u3164' or '\uFFA0' or >= '\uFE00' and <= '\uFE0F')
                return false;
        }
        return true;
    }
}

internal sealed record Occurrence(Plan Plan, DateTimeOffset Start, DateTimeOffset End);

public sealed record InterruptedOccurrence(ulong Character, Guid PlanId, DateTimeOffset CycleStart);

internal static class Schedule
{
    public static readonly TimeSpan Beijing = TimeSpan.FromHours(8);

    public static Occurrence? Current(IReadOnlyList<Plan> plans, DateTimeOffset now, IReadOnlySet<char>? gameGlyphs = null)
    {
        now = now.ToOffset(Beijing);
        Occurrence? current = null;
        foreach (var plan in plans)
        {
            if (plan is null || !plan.Enabled)
                continue;
            if (CurrentFor(plan, now) is { } occurrence && (current is null || occurrence.Start > current.Start) &&
                plan.Validate(gameGlyphs) is null)
                current = occurrence;
        }
        return current;
    }

    public static Occurrence? CurrentFor(Plan plan, DateTimeOffset now)
    {
        if (!plan.TryGetTimes(out var start, out var end))
            return null;
        now = now.ToOffset(Beijing);
        var date = DateOnly.FromDateTime(now.DateTime);
        var overnight = end < start;
        if (overnight && TimeOnly.FromDateTime(now.DateTime) < end)
        {
            if (date == DateOnly.MinValue)
                return null;
            date = date.AddDays(-1);
        }
        if (overnight && date == DateOnly.MaxValue)
            return null;
        var startsAt = new DateTimeOffset(date.ToDateTime(start), Beijing);
        var endsAt = new DateTimeOffset(date.AddDays(overnight ? 1 : 0).ToDateTime(end), Beijing);
        return now >= startsAt && now < endsAt ? new Occurrence(plan, startsAt, endsAt) : null;
    }

    public static DateTimeOffset? NextStart(IReadOnlyList<Plan> plans, DateTimeOffset now, IReadOnlySet<char>? gameGlyphs)
    {
        now = now.ToOffset(Beijing);
        var date = DateOnly.FromDateTime(now.DateTime);
        DateTimeOffset? next = null;
        foreach (var plan in plans)
        {
            if (plan is null || !plan.Enabled || plan.Validate(gameGlyphs) is not null || !plan.TryGetTimes(out var start, out _))
                continue;
            var startsAt = new DateTimeOffset(date.ToDateTime(start), Beijing);
            if (startsAt <= now)
            {
                if (date == DateOnly.MaxValue)
                    continue;
                startsAt = startsAt.AddDays(1);
            }
            if (next is null || startsAt < next)
                next = startsAt;
        }
        return next;
    }
}

internal static class RecruitmentPrompt
{
    public static bool IsCrossWorldHunt(string text) => Compact(text) ==
        "确定要以跨服小队形式进行下列任务的招募吗?怪物狩猎此类任务无法使用跨服小队参加,建议在任务开始前将队伍转换为服务器内小队。※可以在快捷指令小队的小队队员中将小队变为服务器内小队。";

    private static string Compact(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormKC))
            if (!char.IsWhiteSpace(character) && character is not ('“' or '”' or '「' or '」' or '·' or '・' or '•'))
                result.Append(character);
        return result.ToString();
    }
}
