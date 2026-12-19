using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Configuration;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Utility;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace PartyFinderScheduleCN;

public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; }
    public ulong ActiveCharacter { get; set; }
    public bool AutoRenewCurrentRecruitment { get; set; }
    public bool PreventSlotLocks { get; set; }
    public List<Plan> Plans { get; set; } = [];
    public List<RecruitmentPreset> Presets { get; set; } = [];
    public List<InterruptedOccurrence> Interruptions { get; set; } = [];
}

public sealed record RecruitmentPreset(Guid Id, string Name, string Comment, RecruitmentCategory Category,
    RecruitmentScope Scope, int? MinimumItemLevel, bool LockBeastmaster = false,
    NativeRecruitmentTemplate? NativeTemplate = null, byte[]? NativeCommentBytes = null)
{
    internal bool UsesGameDraft => NativeTemplate is not null || NativeCommentBytes is not null;

    internal Plan ToPlan() => new()
    {
        Comment = Comment,
        Category = Category,
        Scope = Scope,
        MinimumItemLevel = MinimumItemLevel,
        LockBeastmaster = LockBeastmaster
    };
}

public sealed class Plugin : IDalamudPlugin
{
    private enum NativeDraftOperation { LockBeastmaster, SavePreset, LoadPreset, UpdatePreset }
    private sealed record NativeDraftRequest(NativeDraftOperation Operation, ushort Editor, RecruitmentPreset? Preset,
        string? Name);

    private sealed record CommentReview(string? Original, CommentFilterResult? Result);

    private sealed class PlanRow(Plan plan, IReadOnlySet<char> glyphs, CommentLayout layout)
    {
        public readonly Plan Plan = plan;
        public readonly string Id = plan.Id.ToString("N");
        public readonly string Time = $"{plan.Start} – {(plan.EndsNextDay() ? "次日 " : "")}{plan.End}";
        public readonly string Summary = BuildPlanSubline(plan);
        public readonly string? Error = plan.Validate(glyphs) ?? layout.Validate(plan.Comment);
        public bool Interrupted;
        private float width = -1;
        private float fontSize;
        private string fitted = "";

        public string FitSummary(float available)
        {
            if (width != available || fontSize != ImGui.GetFontSize())
            {
                width = available;
                fontSize = ImGui.GetFontSize();
                fitted = FitRowText(Summary, available);
            }
            return fitted;
        }
    }

    private static readonly char[] FeaturedGameGlyphs =
    [
        '\uE036', '\uE03C', '\uE03D', '\uE03A', '\uE03B', '\uE040', '\uE041', '\uE049',
        '\uE04C', '\uE04D', '\uE051', '\uE052', '\uE053', '\uE054', '\uE055', '\uE056',
        '\uE057', '\uE058', '\uE059', '\uE05A', '\uE05B', '\uE060', '\uE061', '\uE062',
        '\uE063', '\uE064', '\uE065', '\uE066', '\uE067', '\uE068', '\uE069', '\uE06A',
        '\uE06B', '\uE06C', '\uE06D', '\uE06E', '\uE06F', '\uE071', '\uE072', '\uE073',
        '\uE074', '\uE075', '\uE076', '\uE077', '\uE078', '\uE079', '\uE07A', '\uE07B',
        '\uE07C', '\uE07D', '\uE07E', '\uE07F', '\uE080', '\uE081', '\uE082', '\uE083',
        '\uE084', '\uE085', '\uE086', '\uE087', '\uE088', '\uE089', '\uE08A', '\uE08F',
        '\uE090', '\uE091', '\uE092', '\uE093', '\uE094', '\uE095', '\uE096', '\uE097',
        '\uE098', '\uE099', '\uE0BB', '\uE0BC'
    ];

    private const string OpenCommand = "/zm";
    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IFramework framework;
    private readonly IPluginLog log;
    private readonly IToastGui toast;
    private readonly NativeRecruitment game;
    private readonly NativeRecruitmentShortcut nativeShortcut;
    private readonly RecruitmentCommentFilter commentFilter;
    private readonly CommentLayout commentLayout;
    private readonly RecruitmentRunner runner;
    private readonly Configuration configuration;
    private readonly IFontHandle font;
    private readonly IReadOnlySet<char> gameGlyphs;
    private readonly IReadOnlyList<char> orderedGameGlyphs;
    private readonly IReadOnlyList<char> featuredGlyphs;
    private readonly bool commandRegistered;
    private readonly Action detachListingListener;
    private long nextTick;
    private bool open;
    private bool reveal;
    private int selected = -1;
    private Plan draft = new();
    private readonly Dictionary<Guid, Plan> unsavedDrafts = [];
    private readonly List<PlanRow> planRows = [];
    private long displayedMinute = -1;
    private int displayedRevision;
    private ulong displayedCharacter;
    private Occurrence? displayedSchedule;
    private int enabledCount;
    private long footerSecond = -1;
    private string clockText = "";
    private string footerSummary = "";
    private Plan? validatedDraft;
    private string? draftError;
    private string? draftDuration;
    private bool draftOvernight;
    private CommentLayout.Measurement draftMeasure;
    private bool hasEligiblePlans;
    private bool scrollToSelection;
    private bool scrollToEditor;
    private bool confirmDelete;
    private bool showPreviewStatus;
    private bool showPresetStatus;
    private bool showNativePresetStatus;
    private bool showAllGlyphs;
    private long copiedCommentUntil;
    private string? glyphInsertNotice;
    private string? previewFilterError;
    private string? presetFilterError;
    private CommentReview? draftReview;
    private ulong filterCharacter;
    private long retryFilterAt;
    private readonly Dictionary<string, CommentFilterResult> filterCache = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, string> blockedPlans = [];
    private List<Plan> resolvedPlans = [];
    private bool plansDirty = true;
    private string presetName = "";
    private Guid? presetToDelete;
    private RecruitmentPreset? presetSettingsDraft;
    private RecruitmentPreset? newPresetSettings;
    private Plan? previewRequest;
    private Plan? presetRequest;
    private NativeDraftRequest? nativeDraftRequest;
    private string? nativeDraftStatus;
    private ulong pendingReconcileCharacter;
    private (Occurrence Occurrence, ulong Character, bool Resume)? cycleRequest;
    private Task<bool>? pendingSave;

    public Plugin(IDalamudPluginInterface pluginInterface, ICommandManager commands, IFramework framework, IPluginLog log,
        IClientState client, IPlayerState player, ICondition condition, IGameGui gui, IDataManager data,
        ISigScanner sigScanner, IAddonLifecycle addonLifecycle, IToastGui toast, IPartyFinderGui partyFinder,
        IChatGui chat, IPartyList party)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.framework = framework;
        this.log = log;
        this.toast = toast;
        configuration = pluginInterface.GetPluginConfig() as Configuration ?? new();
        configuration.Plans ??= [];
        configuration.Plans.RemoveAll(plan => plan is null);
        configuration.Presets ??= [];
        configuration.Presets.RemoveAll(preset => preset is null || preset.Id == Guid.Empty || string.IsNullOrWhiteSpace(preset.Name));
        configuration.Interruptions ??= [];
        configuration.Interruptions.RemoveAll(marker => marker is null || marker.Character == 0 || marker.PlanId == Guid.Empty);
        if (configuration.Plans.Count > 0)
            SelectPlan(0);
        var symbols = GameCommentSymbols.Load(data, log);
        gameGlyphs = symbols.Allowed;
        orderedGameGlyphs = symbols.OrderedGlyphs;
        featuredGlyphs = FeaturedGameGlyphs.Where(gameGlyphs.Contains).ToArray();
        commentFilter = new(sigScanner, log);
        commentLayout = GameCommentSymbols.LoadCommentLayout(data, log);
        game = new(client, player, condition, gui, commentLayout, log);
        nativeShortcut = new(pluginInterface, framework, gui, addonLifecycle, log,
            () => QueueNativeDraft(NativeDraftOperation.LockBeastmaster),
            () => QueueNativeDraft(NativeDraftOperation.SavePreset));
        runner = new(game, gameGlyphs, configuration.Interruptions, restoreCharacter: configuration.ActiveCharacter);
        font = symbols.CreateFont(pluginInterface.UiBuilder.FontAtlas);
        RefreshHasEligiblePlansFast();
        IPartyFinderGui.PartyFinderListingEventDelegate onListing = (listing, _) =>
        {
            if ((configuration.AutoRenewCurrentRecruitment || configuration.ActiveCharacter != 0) &&
                listing.ContentId == Volatile.Read(ref filterCharacter))
                runner.ObserveListing(listing.ContentId, listing.Id, listing.SecondsRemaining, DateTimeOffset.UtcNow);
        };
        ICondition.ConditionChangeDelegate onCondition = (flag, value) =>
        {
            if (flag == ConditionFlag.UsingPartyFinder && !value && configuration.AutoRenewCurrentRecruitment &&
                !condition[ConditionFlag.BetweenAreas] && !condition[ConditionFlag.BetweenAreas51] && !condition[ConditionFlag.LoggingOut])
                runner.ObserveRecruitmentEnd(Volatile.Read(ref filterCharacter), DateTimeOffset.UtcNow);
        };
        IChatGui.OnLogMessageDelegate onMessage = message =>
        {
            if (!configuration.AutoRenewCurrentRecruitment ||
                message.LogMessageId is not (>= 979 and <= 996 or 7398 or 7451 or 7452))
                return;
            var character = Volatile.Read(ref filterCharacter);
            if (party.Length > 0 && party.PartyLeaderIndex < party.Length &&
                party[(int)party.PartyLeaderIndex]?.ContentId is > 0 and var leader && leader != character)
                return;
            runner.ObserveRecruitmentMessage(character, message.LogMessageId, DateTimeOffset.UtcNow);
        };
        partyFinder.ReceiveListing += onListing;
        condition.ConditionChange += onCondition;
        chat.LogMessage += onMessage;
        detachListingListener = () =>
        {
            partyFinder.ReceiveListing -= onListing;
            condition.ConditionChange -= onCondition;
            chat.LogMessage -= onMessage;
        };

        commandRegistered = commands.AddHandler(OpenCommand, new CommandInfo((_, _) => Open()) { HelpMessage = "打开 Party Finder 招募面板" });
        if (!commandRegistered)
            log.Warning("Party Finder 指令 {Command} 已被占用。", OpenCommand);
        framework.Update += Update;
        pluginInterface.UiBuilder.OpenConfigUi += Open;
        pluginInterface.UiBuilder.OpenMainUi += Open;
        pluginInterface.UiBuilder.Draw += Draw;
    }

    private void Open()
    {
        confirmDelete = false;
        open = true;
        reveal = true;
    }

    private void Update(IFramework _)
    {
        try
        {
            nativeShortcut.Tick();
        }
        catch (Exception error)
        {
            log.Error(error, "更新原生招募快捷按钮失败");
        }

        var tick = Environment.TickCount64;
        if (tick < nextTick)
            return;
        nextTick = tick + 225;
        var now = DateTimeOffset.UtcNow;
        try
        {
            var activeCharacter = configuration.ActiveCharacter;
            var currentCharacter = game.CurrentCharacter;
            if (filterCharacter != currentCharacter)
            {
                Volatile.Write(ref filterCharacter, currentCharacter);
                filterCache.Clear();
                draftReview = null;
                retryFilterAt = 0;
                plansDirty = true;
            }
            game.PreventSlotLocks = configuration.PreventSlotLocks;
            if (game.RefreshingDraft)
            {
                if (game.ContinueDraftRefresh(tick) is { } result)
                    ReportNativeDraft(result);
                if (game.RefreshingDraft)
                    return;
            }
            if (nativeDraftRequest is { } nativeRequest)
            {
                nativeDraftRequest = null;
                HandleNativeDraft(nativeRequest);
                if (game.RefreshingDraft)
                    return;
            }
            if (currentCharacter != 0 && retryFilterAt != 0 && tick >= retryFilterAt)
            {
                retryFilterAt = 0;
                plansDirty = true;
                draftReview = null;
            }
            if (plansDirty && currentCharacter != 0)
                ResolvePlans();
            if (pendingReconcileCharacter != 0)
            {
                var requested = pendingReconcileCharacter;
                pendingReconcileCharacter = 0;
                if (activeCharacter != 0 && requested == activeCharacter && activeCharacter == currentCharacter &&
                    Schedule.Current(resolvedPlans, now, gameGlyphs) is { } occurrence &&
                    !runner.IsInterrupted(occurrence, activeCharacter) && game.HasRecruitment)
                {
                    runner.RequestReconciliation(activeCharacter, occurrence);
                }
            }
            if (open && currentCharacter != 0 && (draftReview is null || draftReview.Original != draft.Comment))
            {
                var original = draft.Comment;
                draftReview = new(original, CheckComment(original));
            }
            if (open && currentCharacter != 0 && presetSettingsDraft is { UsesGameDraft: false, Comment: { } edited } &&
                !filterCache.ContainsKey(edited) && retryFilterAt == 0)
                CheckComment(edited);
            var previousInterruptionRevision = runner.InterruptionRevision;
            if (cycleRequest is { } change)
            {
                cycleRequest = null;
                if (activeCharacter != 0 && change.Character == activeCharacter && activeCharacter == currentCharacter &&
                    Schedule.Current(resolvedPlans, now, gameGlyphs) is { } current &&
                    current.Plan.Id == change.Occurrence.Plan.Id && current.Start == change.Occurrence.Start)
                {
                    if (change.Resume)
                        runner.Resume(current, activeCharacter);
                    else
                        runner.Interrupt(current, activeCharacter);
                }
            }
            if (previewRequest is { } request)
            {
                previewRequest = null;
                if (ResolveComment(request, out previewFilterError) is { } ready)
                    runner.Preview(ready, now, activeCharacter != 0);
            }
            var scheduleEnabled = activeCharacter != 0 && activeCharacter == currentCharacter;
            if (presetRequest is { } publish)
            {
                presetRequest = null;
                if (ResolveComment(publish, out presetFilterError) is { } ready)
                    runner.PublishPreset(ready, now, scheduleEnabled && Schedule.Current(resolvedPlans, now, gameGlyphs) is not null);
            }
            runner.Tick(resolvedPlans, scheduleEnabled, now, configuration.AutoRenewCurrentRecruitment);
            if (runner.InterruptionRevision != previousInterruptionRevision)
                Save();
        }
        catch (Exception error)
        {
            log.Error(error, "读取或操作原生招募界面失败");
            runner.Fail("原生招募界面调用失败。请打开 /xllog 查看详细信息。", now);
        }
    }

    private void Draw()
    {
        if (!open)
            return;
        using var fontScope = font.Push();
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 10) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 6) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8, 4) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 5 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 6 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 6 * scale);
        ImGui.SetNextWindowSize(new Vector2(760, 480) * scale, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new Vector2(680, 390) * scale, new Vector2(float.MaxValue));
        if (reveal)
        {
            ImGui.SetNextWindowCollapsed(false, ImGuiCond.Always);
            ImGui.SetNextWindowFocus();
            reveal = false;
        }
        var visible = ImGui.Begin("Party Finder###PartyFinderScheduleWindow", ref open);
        try
        {
            if (!visible)
                return;
            var character = game.CurrentCharacter;
            var now = DateTimeOffset.UtcNow;
            RefreshPlanRows(character, now);
            DrawToolbar(scale, character);
            DrawWorkspace(scale, displayedSchedule);
            DrawFooter(scale, character, now, displayedSchedule);
        }
        finally
        {
            ImGui.End();
            ImGui.PopStyleVar(6);
        }
    }

    private void QueueNativeDraft(NativeDraftOperation operation, RecruitmentPreset? preset = null, string? name = null)
    {
        var editor = game.DraftEditorId;
        if (editor != 0)
        {
            nativeDraftRequest = new(operation, editor, preset, name);
            nativeDraftStatus = "正在读取原生招募草稿…";
        }
        else
            nativeDraftStatus = "请先打开游戏的招募编辑窗口。";
    }

    private void ReportNativeDraft(string status)
    {
        nativeDraftStatus = status;
        toast.ShowNormal(status);
    }

    private void HandleNativeDraft(NativeDraftRequest request)
    {
        if (runner.IsBusy || (runner.HasListing && request.Operation is NativeDraftOperation.LoadPreset or NativeDraftOperation.LockBeastmaster))
        {
            ReportNativeDraft("自动招募正在操作，请稍后再试。");
            return;
        }
        if (request.Operation is NativeDraftOperation.SavePreset or NativeDraftOperation.UpdatePreset)
        {
            if (game.TryCapturePreset(request.Editor, out var captured, out var feedback) && captured is not null)
            {
                var saved = SaveNativePreset(captured, request.Preset?.Id, request.Name);
                feedback = feedback.Length == 0 ? saved : $"{saved} {feedback}";
            }
            ReportNativeDraft(feedback);
            return;
        }

        var preset = request.Preset;
        if (request.Operation == NativeDraftOperation.LoadPreset && preset is not null &&
            (preset.NativeTemplate?.CommentBytes ?? preset.NativeCommentBytes) is { } bytes &&
            NativeComment.VisibleText(bytes) is { } original && CheckComment(original) is { } result)
        {
            if (result.PublishText is not { } outgoing)
            {
                ReportNativeDraft(result.Error ?? "请修改预设中被屏蔽的文字。");
                return;
            }
            if (outgoing != original)
            {
                if (NativeComment.WithSeparators(bytes, outgoing, commentLayout) is not { } updated)
                {
                    ReportNativeDraft("加符号后无法保留原有格式或超出留言限制，请缩短原文。");
                    return;
                }
                preset = preset.NativeTemplate is { } template
                    ? preset with { Comment = outgoing, NativeTemplate = template with { Comment = outgoing, CommentBytes = updated } }
                    : preset with { Comment = outgoing, NativeCommentBytes = updated };
            }
        }
        if (game.PrepareNativeDraft(request.Editor, preset, out var status))
            nativeDraftStatus = status;
        else
            ReportNativeDraft(status);
    }

    private string SaveNativePreset(RecruitmentPreset captured, Guid? existing, string? requestedName)
    {
        var index = existing is { } id ? configuration.Presets.FindIndex(item => item.Id == id) : -1;
        if (existing is not null && index < 0)
            return "要更新的预设已经删除。";
        var name = index < 0 ? NewPresetName(requestedName, captured.Category) : configuration.Presets[index].Name;
        var saved = captured with { Id = existing ?? Guid.NewGuid(), Name = name };
        if (index < 0)
            configuration.Presets.Add(saved);
        else
            configuration.Presets[index] = saved;
        Save();
        return $"已保存「{name}」。";
    }

    private string NewPresetName(string? requested, RecruitmentCategory category)
    {
        var baseName = string.IsNullOrWhiteSpace(requested) ? RecruitmentCategories.Name(category) : requested.Trim();
        var name = baseName;
        for (var suffix = 2; configuration.Presets.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)); suffix++)
            name = $"{baseName} {suffix}";
        return name;
    }

    private void DrawToolbar(float scale, ulong character)
    {
        var style = ImGui.GetStyle();
        var height = 30 * scale;
        var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;

        if (configuration.ActiveCharacter != 0)
        {
            if (ScheduleWindowStyle.SecondaryButton("暂停招募", new(0, height)))
            {
                configuration.ActiveCharacter = 0;
                pendingReconcileCharacter = 0;
                runner.RequestReconciliation(0);
                Save();
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("暂停自动排班，并在游戏允许操作时结束插件管理的当前班次招募。");
        }
        else
        {
            ImGui.BeginDisabled(character == 0 || !hasEligiblePlans);
            if (ScheduleWindowStyle.PrimaryButton("启动招募", new(0, height)))
            {
                configuration.ActiveCharacter = character;
                pendingReconcileCharacter = character;
                Save();
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                var tip = character == 0 ? "请先登录游戏角色。" :
                    !hasEligiblePlans ? "请先保存至少一条已启用且有效的招募排班。" :
                    "为当前角色启动自动招募排班。";
                ImGui.SetTooltip(tip);
            }
        }

        DrawCycleButtons(character, height);

        var presetLabel = configuration.Presets.Count > 0 ? $"预设招募 ({configuration.Presets.Count})" : "预设招募";
        var presetWidth = ImGui.CalcTextSize(presetLabel).X + style.FramePadding.X * 2;
        var addWidth = ImGui.CalcTextSize("+ 新增招募").X + style.FramePadding.X * 2;
        ImGui.SameLine();
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), right - addWidth - presetWidth - style.ItemSpacing.X));
        DrawPresets(scale, presetLabel, new(presetWidth, height));
        ImGui.SameLine();
        if (ScheduleWindowStyle.SecondaryButton("+ 新增招募", new(addWidth, height)))
        {
            if (selected >= 0)
            {
                RememberDraft();
                StartNewPlan();
            }
            scrollToEditor = true;
        }
        if (ImGui.IsItemHovered() && unsavedDrafts.ContainsKey(Guid.Empty))
            ImGui.SetTooltip("继续编辑尚未保存的新招募。");

        // Status & global options strip
        var otherActive = configuration.ActiveCharacter != 0 && configuration.ActiveCharacter != character;
        var autoRenew = configuration.AutoRenewCurrentRecruitment;
        var status = otherActive && !autoRenew
            ? "等待已启动自动招募的角色登录。"
            : otherActive
                ? $"其他角色已启动自动排班 · {runner.Status}"
                : runner.Status;

        var statusColor = ResolveStatusColor(character, otherActive);
        var stripHeight = ImGui.GetFrameHeight() + 8 * scale;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ScheduleWindowStyle.SurfaceCardColor);
        ImGui.PushStyleColor(ImGuiCol.Border, ScheduleWindowStyle.SubtleBorderColor);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 4) * scale);
        var stripVisible = ImGui.BeginChild("StatusStrip", new(0, stripHeight), true,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        try
        {
            if (stripVisible)
            {
                var frameHeight = ImGui.GetFrameHeight();
                var renewWidth = frameHeight + style.ItemInnerSpacing.X + ImGui.CalcTextSize("自动续期当前招募").X;
                var unlockWidth = frameHeight + style.ItemInnerSpacing.X + ImGui.CalcTextSize("开启防锁位").X;
                var optionsWidth = renewWidth + unlockWidth + style.ItemSpacing.X * 2;
                var stripRight = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
                var optionsX = Math.Max(ImGui.GetCursorPosX() + 120 * scale, stripRight - optionsWidth);

                ScheduleWindowStyle.DrawStatusDot(statusColor, 4.2f * scale);
                ImGui.SameLine(0, 6 * scale);
                ImGui.AlignTextToFramePadding();
                var textBudget = Math.Max(40 * scale, optionsX - ImGui.GetCursorPosX() - style.ItemSpacing.X);
                var fittedStatus = FitRowText(status, textBudget);
                ImGui.TextUnformatted(fittedStatus);
                if (ImGui.IsItemHovered() && fittedStatus != status)
                {
                    ImGui.BeginTooltip();
                    ImGui.PushTextWrapPos(ImGui.GetFontSize() * 26);
                    ImGui.TextUnformatted(status);
                    ImGui.PopTextWrapPos();
                    ImGui.EndTooltip();
                }

                ImGui.SameLine();
                ImGui.SetCursorPosX(optionsX);
                if (ImGui.Checkbox("自动续期当前招募", ref autoRenew))
                {
                    configuration.AutoRenewCurrentRecruitment = autoRenew;
                    Save();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("排班暂停或处于空档时也生效。手动重开后重新计时，核实当前招募剩余不超过 5 分钟才续期。");

                ImGui.SameLine();
                var preventSlotLocks = configuration.PreventSlotLocks;
                if (ImGui.Checkbox("开启防锁位", ref preventSlotLocks))
                {
                    configuration.PreventSlotLocks = preventSlotLocks;
                    Save();
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("发布或续期单队招募时，将已开启的空位设为不限职业，保留已有队员、关闭槽位和驯兽师专位。");
            }
        }
        finally
        {
            ImGui.EndChild();
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(2);
        }

        if (showPresetStatus)
        {
            var presetMessage = showNativePresetStatus
                ? nativeDraftStatus ?? "正在读取原生招募草稿…"
                : presetRequest is null
                    ? presetFilterError ?? runner.PresetStatus ?? "正在准备预设招募…"
                    : "正在准备预设招募…";
            var isPresetError = presetFilterError is not null || presetMessage.Contains("失败") ||
                                presetMessage.Contains("无法") || presetMessage.Contains("请先") ||
                                presetMessage.Contains("已有招募") || presetMessage.Contains("已取消");
            var closeWidth = ImGui.CalcTextSize("×").X + style.FramePadding.X * 2;
            ImGui.AlignTextToFramePadding();
            ImGui.PushStyleColor(ImGuiCol.Text, isPresetError ? ScheduleWindowStyle.WarningColor : ScheduleWindowStyle.InfoColor);
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Math.Max(80 * scale, ImGui.GetContentRegionAvail().X - closeWidth - style.ItemSpacing.X));
            ImGui.TextUnformatted(presetMessage);
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.SetCursorPosX(right - closeWidth);
            if (ScheduleWindowStyle.SecondaryButton("×##DismissPresetStatus", new(closeWidth, 0)))
                showPresetStatus = false;
        }
    }

    private Vector4 ResolveStatusColor(ulong character, bool otherActive)
    {
        if (character == 0)
            return ScheduleWindowStyle.MutedColor;
        if (otherActive)
            return ScheduleWindowStyle.WarningColor;
        var text = runner.Status;
        if (text.Contains("失败") || text.Contains("中止") || text.Contains("超时") || text.Contains("不匹配"))
            return ScheduleWindowStyle.DangerColor;
        if (text.Contains("已手动中断") || text.Contains("原招募已变更") || text.Contains("未确认") || text.Contains("跳过自动续期") ||
            text.Contains(" · 等待") || text.StartsWith("等待游戏允许", StringComparison.Ordinal))
            return ScheduleWindowStyle.WarningColor;
        if (runner.HasListing || text.StartsWith("正在招募", StringComparison.Ordinal) || text.StartsWith("当前招募", StringComparison.Ordinal))
            return ScheduleWindowStyle.SuccessColor;
        if (configuration.ActiveCharacter == character || configuration.AutoRenewCurrentRecruitment)
            return ScheduleWindowStyle.InfoColor;
        return ScheduleWindowStyle.MutedColor;
    }

    private void RememberDraft()
    {
        if (selected < 0)
            unsavedDrafts[Guid.Empty] = draft;
        else if (draft != configuration.Plans[selected])
            unsavedDrafts[draft.Id] = draft;
    }

    private void StartNewPlan()
    {
        selected = -1;
        draft = unsavedDrafts.Remove(Guid.Empty, out var saved) ? saved : new();
        confirmDelete = false;
        showPreviewStatus = false;
        previewRequest = null;
        glyphInsertNotice = null;
        copiedCommentUntil = 0;
    }

    private void DrawPresets(float scale, string buttonLabel, Vector2 buttonSize)
    {
        if (ScheduleWindowStyle.SecondaryButton(buttonLabel, buttonSize))
        {
            presetToDelete = null;
            presetSettingsDraft = null;
            ImGui.OpenPopup("RecruitmentPresets");
        }
        if (!ImGui.IsPopupOpen("RecruitmentPresets"))
        {
            presetSettingsDraft = null;
            return;
        }
        var popupArea = ImGui.GetMainViewport().WorkSize - ImGui.GetStyle().DisplaySafeAreaPadding * 2;
        var popupWidth = Math.Min(404 * scale, popupArea.X);
        ImGui.SetNextWindowSizeConstraints(new Vector2(popupWidth, 0), new Vector2(popupWidth, Math.Min(540 * scale, popupArea.Y)));
        if (!ImGui.BeginPopup("RecruitmentPresets"))
            return;

        if (presetSettingsDraft is { } settings)
        {
            DrawPresetSettings(scale, settings);
            ImGui.EndPopup();
            return;
        }

        if (configuration.Presets.Count == 0)
        {
            ImGui.TextDisabled("可保存面板文案或游戏招募草稿。");
        }
        else
        {
            // Keep a whole-pixel row stride so off-screen rows do not change
            // the scroll range at fractional UI scales.
            var frameH = ImGui.GetFrameHeight();
            var spacing = ImGui.GetStyle().ItemSpacing;
            var rowHeight = MathF.Round(frameH + spacing.Y);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(spacing.X, rowHeight - frameH));
            var visibleRows = Math.Clamp((int)(210 * scale / rowHeight), 1, configuration.Presets.Count);
            var listHeight = visibleRows * rowHeight;
            if (ImGui.BeginChild("PresetRows", new(0, listHeight), false))
            {
                var style = ImGui.GetStyle();
                var editWidth = ImGui.CalcTextSize("编辑").X + style.FramePadding.X * 2;
                var deleteWidth = ImGui.CalcTextSize("删除").X + style.FramePadding.X * 2;
                var rowSize = new Vector2(ImGui.GetContentRegionAvail().X, frameH);
                for (var i = 0; i < configuration.Presets.Count; i++)
                {
                    if (!ImGui.IsRectVisible(rowSize))
                    {
                        ImGui.Dummy(rowSize);
                        continue;
                    }
                    var preset = configuration.Presets[i];
                    ImGui.PushID(preset.Id.ToString("N"));
                    if (presetToDelete == preset.Id)
                    {
                        ImGui.AlignTextToFramePadding();
                        var confirmWidth = ImGui.CalcTextSize("确认删除取消").X + 4 * style.FramePadding.X + 2 * style.ItemSpacing.X;
                        ImGui.TextUnformatted(FitRowText($"删除「{preset.Name}」？", ImGui.GetContentRegionAvail().X - confirmWidth));
                        ImGui.SameLine();
                        if (ScheduleWindowStyle.DangerButton("确认删除", default))
                        {
                            configuration.Presets.RemoveAt(i--);
                            presetToDelete = null;
                            Save();
                        }
                        ImGui.SameLine();
                        if (ScheduleWindowStyle.SecondaryButton("取消", default))
                            presetToDelete = null;
                    }
                    else
                    {
                        var sizeError = preset.UsesGameDraft ? null : CommentSizeError(preset.Comment);
                        var tagText = sizeError is not null ? "需修改" : preset.UsesGameDraft ? "草稿" : "直发";
                        var tagColor = sizeError is not null ? ScheduleWindowStyle.DangerColor :
                            preset.UsesGameDraft ? ScheduleWindowStyle.SuccessColor : ScheduleWindowStyle.InfoColor;
                        var tagWidth = ScheduleWindowStyle.MeasureBadgeWidth(tagText, scale);
                        var actionWidth = editWidth + deleteWidth + style.ItemSpacing.X * 2;
                        var itemWidth = Math.Max(80 * scale, ImGui.GetContentRegionAvail().X - actionWidth - style.ItemSpacing.X);
                        var rowStart = ImGui.GetCursorScreenPos();
                        ImGui.BeginDisabled(sizeError is not null);
                        if (ImGui.Selectable("##SelectPreset", false, ImGuiSelectableFlags.None, new(itemWidth, frameH)))
                        {
                            presetFilterError = null;
                            showNativePresetStatus = preset.UsesGameDraft;
                            if (preset.UsesGameDraft)
                                QueueNativeDraft(NativeDraftOperation.LoadPreset, preset);
                            else
                                presetRequest = preset.ToPlan();
                            showPresetStatus = true;
                        }
                        ImGui.EndDisabled();
                        var hovered = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled);

                        var draw = ImGui.GetWindowDrawList();
                        var textHeight = ImGui.GetTextLineHeight();
                        var badgePos = new Vector2(rowStart.X + 4 * scale, rowStart.Y + (frameH - (textHeight + 3 * scale)) * 0.5f);
                        ScheduleWindowStyle.DrawBadge(tagText, tagColor, scale, badgePos);
                        var textX = badgePos.X + tagWidth + 6 * scale;
                        var textBudget = Math.Max(30 * scale, rowStart.X + itemWidth - textX - 4 * scale);
                        var label = FitRowText(preset.Name, textBudget);
                        draw.AddText(new Vector2(textX, rowStart.Y + (frameH - textHeight) * 0.5f),
                            ImGui.GetColorU32(ScheduleWindowStyle.Color(ImGuiCol.Text)), label);

                        if (hovered && sizeError is not null)
                            ImGui.SetTooltip(sizeError + " 点击「编辑」修改留言。");
                        else if (hovered)
                            DrawPresetTooltip(preset);

                        ImGui.SameLine();
                        if (ScheduleWindowStyle.SecondaryButton("编辑", new(editWidth, 0)))
                            presetSettingsDraft = preset;
                        ImGui.SameLine();
                        if (ScheduleWindowStyle.SecondaryButton("删除", new(deleteWidth, 0)))
                            presetToDelete = preset.Id;
                    }
                    ImGui.PopID();
                }
            }
            ImGui.EndChild();
            ImGui.PopStyleVar();
        }

        ImGui.Separator();

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##PresetName", "预设名称（留空按分类命名）", ref presetName, 97);
        var name = presetName.Trim();
        var exists = name.Length > 0 && configuration.Presets.Any(preset => string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase));
        var fromNativeEditor = game.DraftEditorId != 0;
        var presetPlan = CreateNewPreset(name);
        var panelError = CommentSizeError(presetPlan.Comment);
        var panelValid = panelError is null && PlainComment.IsValid(presetPlan.Comment, gameGlyphs) &&
                         Enum.IsDefined(presetPlan.Category) && Enum.IsDefined(presetPlan.Scope) &&
                         presetPlan.MinimumItemLevel is not (< 0 or > Plan.MaxItemLevel);
        var styleAfter = ImGui.GetStyle();
        var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;

        if (fromNativeEditor)
        {
            ImGui.BeginDisabled(exists);
            if (ScheduleWindowStyle.PrimaryButton("保存游戏草稿", default))
            {
                QueueNativeDraft(NativeDraftOperation.SavePreset, name: name);
                showPresetStatus = showNativePresetStatus = true;
                presetName = "";
            }
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("抓取当前打开的游戏招募编辑窗的留言、分类、范围、装等与驯兽师锁位；点击载入到游戏编辑窗。");

            ImGui.SameLine();
        }
        ImGui.BeginDisabled(exists || !panelValid);
        var saveDirect = fromNativeEditor
            ? ScheduleWindowStyle.SecondaryButton("存面板为直发", default)
            : ScheduleWindowStyle.PrimaryButton("保存为直发预设", default);
        if (saveDirect && ConfirmCommentSize(presetPlan.Comment) is null)
        {
            configuration.Presets.Add(presetPlan with { Id = Guid.NewGuid(), Name = NewPresetName(name, presetPlan.Category) });
            newPresetSettings = null;
            presetName = "";
            Save();
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(panelValid ? "保存右侧编辑器的文案、分类及预设参数，点击预设名称可直接发布。" :
                panelError ?? "请先在右侧编辑器输入有效的招募留言。");

        ImGui.SameLine();
        var settingsWidth = ImGui.CalcTextSize("新建参数").X + styleAfter.FramePadding.X * 2;
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), right - settingsWidth));
        if (ScheduleWindowStyle.SecondaryButton("新建参数", new(settingsWidth, 0)))
            presetSettingsDraft = CreateNewPreset(name);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("自定义新建直发预设的默认范围、平均品级和锁位驯兽师。");

        if (newPresetSettings is { } custom)
        {
            var ilText = custom.MinimumItemLevel is { } il ? (il == 0 ? "装等不限" : $"装等 {il}") : "装等默认";
            var lockText = custom.LockBeastmaster ? " · 锁驯兽师" : "";
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ScheduleWindowStyle.InfoColor, $"{ScopeName(custom.Scope)} · {ilText}{lockText}");
            ImGui.SameLine();
            if (ScheduleWindowStyle.SecondaryButton("重置##ResetNewPresetSettings", default))
                newPresetSettings = null;
        }
        if (exists)
            ImGui.TextColored(ScheduleWindowStyle.DangerColor, "已有同名预设，请换一个名称。");
        else if (showNativePresetStatus && nativeDraftStatus is { } feedback)
            ImGui.TextWrapped(feedback);
        ImGui.EndPopup();
    }

    private RecruitmentPreset CreateNewPreset(string name)
    {
        var settings = newPresetSettings;
        return new(Guid.Empty, name, draft.Comment, draft.Category, settings?.Scope ?? draft.Scope,
            settings is null ? draft.MinimumItemLevel : settings.MinimumItemLevel,
            settings?.LockBeastmaster ?? (draft.LockBeastmaster is true));
    }

    private void DrawPresetSettings(float scale, RecruitmentPreset settings)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("编辑对象");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##PresetSettingsTarget", settings.Id == Guid.Empty ? "新建直发预设参数" : settings.Name))
        {
            if (ImGui.Selectable("新建直发预设参数", settings.Id == Guid.Empty) && settings.Id != Guid.Empty)
                settings = CreateNewPreset(presetName.Trim());
            foreach (var preset in configuration.Presets)
            {
                var label = $"{preset.Name.Replace('#', '＃')}##{preset.Id:N}";
                if (ImGui.Selectable(label, preset.Id == settings.Id) && preset.Id != settings.Id)
                    settings = preset;
            }
            ImGui.EndCombo();
        }
        ImGui.Separator();

        var creating = settings.Id == Guid.Empty;
        if (settings.NativeTemplate is not null)
        {
            ImGui.TextDisabled("原生模板 · 载入游戏编辑窗");
            var name = settings.Name;
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##RenameNativePreset", "预设名称", ref name, 97))
                settings = settings with { Name = name };
            presetSettingsDraft = settings;
            name = settings.Name.Trim();
            var duplicateName = name.Length > 0 && configuration.Presets.Any(item => item.Id != settings.Id &&
                string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (duplicateName)
                ImGui.TextColored(ScheduleWindowStyle.DangerColor, "已有同名预设。");
            ImGui.BeginDisabled(name.Length == 0 || duplicateName);
            if (ScheduleWindowStyle.PrimaryButton("保存名称", default))
            {
                var index = configuration.Presets.FindIndex(item => item.Id == settings.Id);
                if (index >= 0)
                {
                    configuration.Presets[index] = settings with { Name = name };
                    Save();
                }
                presetSettingsDraft = null;
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (ScheduleWindowStyle.SecondaryButton("返回", default))
                presetSettingsDraft = null;
            DrawUpdateFromGameDraftButton(settings);
            return;
        }

        if (!creating)
        {
            var typeHint = settings.UsesGameDraft
                ? "草稿 · 载入游戏编辑窗"
                : "直发 · 点击预设即可发布";
            ImGui.TextDisabled(typeHint);

            var presetLabel = settings.Name;
            ImGui.TextUnformatted("预设名称");
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##RenamePreset", "预设名称", ref presetLabel, 97))
                settings = settings with { Name = presetLabel };
        }

        if (!creating && !settings.UsesGameDraft)
        {
            ImGui.TextUnformatted("招募分类");
            ImGui.SetNextItemWidth(-1);
            if (ImGui.BeginCombo("##PresetCategory", RecruitmentCategories.Name(settings.Category), ImGuiComboFlags.HeightLargest))
            {
                foreach (var (category, catName) in RecruitmentCategories.InGameOrder)
                {
                    if (ImGui.Selectable(catName, settings.Category == category))
                        settings = settings with { Category = category };
                    if (settings.Category == category)
                        ImGui.SetItemDefaultFocus();
                }
                ImGui.EndCombo();
            }

            var presetComment = settings.Comment ?? "";
            var measure = commentLayout.Measure(presetComment);
            ImGui.TextUnformatted("招募留言");
            ImGui.SameLine();
            ImGui.TextColored(measure.Exceeded ? ScheduleWindowStyle.DangerColor : ScheduleWindowStyle.MutedColor, measure.Counter);
            ImGui.SetNextItemWidth(-1);
            if (ImGui.InputTextWithHint("##PresetComment", "输入招募留言", ref presetComment, 512))
                settings = settings with { Comment = presetComment };
            if (filterCache.GetValueOrDefault(presetComment) is { } presetReview &&
                (presetReview.Highlights.Count > 0 || !presetReview.Available))
            {
                ImGui.PushID("PresetReview");
                DrawCommentPreviewCard(scale, ReviewHeight(presetComment, presetReview, scale),
                    presetComment, presetReview, false);
                ImGui.PopID();
            }
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("招募范围");
        ImGui.SameLine();
        if (ImGui.RadioButton("跨服小队", settings.Scope == RecruitmentScope.CrossWorld))
            settings = settings with { Scope = RecruitmentScope.CrossWorld };
        ImGui.SameLine();
        if (ImGui.RadioButton("服务器内", settings.Scope == RecruitmentScope.World))
            settings = settings with { Scope = RecruitmentScope.World };

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("平均品级");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(84 * scale);
        var itemLevel = settings.MinimumItemLevel;
        if (DrawMinimumItemLevelInput(ref itemLevel))
            settings = settings with { MinimumItemLevel = itemLevel };

        ImGui.SameLine(0, 18 * scale);
        var lockBeastmaster = settings.LockBeastmaster;
        if (ImGui.Checkbox("锁位驯兽师", ref lockBeastmaster))
            settings = settings with { LockBeastmaster = lockBeastmaster };
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("八人招募的最后一个槽位仅限驯兽师。");

        presetSettingsDraft = settings;
        ImGui.Separator();
        var savedName = settings.Name.Trim();
        var duplicate = !creating && savedName.Length > 0 && configuration.Presets.Any(item =>
            item.Id != settings.Id && string.Equals(item.Name, savedName, StringComparison.OrdinalIgnoreCase));
        var invalidName = !creating && (savedName.Length == 0 || duplicate);
        var sizeError = creating || settings.UsesGameDraft ? null : CommentSizeError(settings.Comment);
        var invalidComment = sizeError is not null ||
            (!creating && !settings.UsesGameDraft && !PlainComment.IsValid(settings.Comment, gameGlyphs));
        if (duplicate)
            ImGui.TextColored(ScheduleWindowStyle.DangerColor, "已有同名预设。");
        else if (invalidComment)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ScheduleWindowStyle.DangerColor);
            ImGui.TextWrapped(sizeError ?? "请输入有效的招募留言。");
            ImGui.PopStyleColor();
        }

        ImGui.BeginDisabled(invalidName || invalidComment || !Enum.IsDefined(settings.Scope) || settings.MinimumItemLevel is < 0 or > Plan.MaxItemLevel);
        if (ScheduleWindowStyle.PrimaryButton(creating ? "应用到新预设" : "保存设置", default) &&
            (creating || settings.UsesGameDraft || ConfirmCommentSize(settings.Comment) is null))
        {
            if (creating)
            {
                newPresetSettings = settings;
            }
            else
            {
                var index = configuration.Presets.FindIndex(preset => preset.Id == settings.Id);
                if (index >= 0)
                {
                    configuration.Presets[index] = settings with { Name = savedName };
                    Save();
                }
            }
            presetSettingsDraft = null;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (ScheduleWindowStyle.SecondaryButton("返回", default))
            presetSettingsDraft = null;
        if (settings.NativeCommentBytes is not null)
        {
            ImGui.SameLine();
            DrawUpdateFromGameDraftButton(settings);
        }
    }

    private void DrawUpdateFromGameDraftButton(RecruitmentPreset settings)
    {
        if (!ScheduleWindowStyle.SecondaryButton("用游戏草稿更新", default))
            return;
        QueueNativeDraft(NativeDraftOperation.UpdatePreset, settings);
        showPresetStatus = showNativePresetStatus = true;
        presetSettingsDraft = null;
        ImGui.CloseCurrentPopup();
    }

    private void DrawCycleButtons(ulong character, float height)
    {
        var occurrence = character != 0 && configuration.ActiveCharacter == character
            ? runner.CurrentOccurrence
            : null;
        var interrupted = occurrence is not null && runner.IsInterrupted(occurrence, character);
        ImGui.SameLine();
        ImGui.BeginDisabled(occurrence is null || interrupted);
        if (ScheduleWindowStyle.SecondaryButton("中断本次", new(0, height)) && occurrence is not null)
            cycleRequest = (occurrence, character, false);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("仅结束并跳过当前正在执行的这一场班次，后续班次照常进行。");

        ImGui.SameLine();
        ImGui.BeginDisabled(occurrence is null || !interrupted || runner.IsBusy);
        if (ScheduleWindowStyle.SecondaryButton("恢复本次", new(0, height)) && occurrence is not null)
            cycleRequest = (occurrence, character, true);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("取消当前班次的中断状态；若仍在时段内，将立即重新发布。");
    }

    // Displayed times have minute precision. Rebuild only when a shift, edit or interruption can change the list.
    private void RefreshPlanRows(ulong character, DateTimeOffset now)
    {
        var minute = now.ToUnixTimeSeconds() / 60;
        if (minute == displayedMinute && displayedRevision == runner.InterruptionRevision && displayedCharacter == character)
            return;

        displayedMinute = minute;
        footerSecond = -1;
        displayedRevision = runner.InterruptionRevision;
        displayedCharacter = character;
        displayedSchedule = Schedule.Current(plansDirty
            ? configuration.Plans.Where(p => CommentSizeError(p.Comment) is null).ToList()
            : resolvedPlans, now, gameGlyphs);
        enabledCount = 0;
        if (planRows.Count > configuration.Plans.Count)
            planRows.RemoveRange(configuration.Plans.Count, planRows.Count - configuration.Plans.Count);
        for (var i = 0; i < configuration.Plans.Count; i++)
        {
            var plan = configuration.Plans[i];
            if (plan.Enabled)
                enabledCount++;
            if (i == planRows.Count)
                planRows.Add(new(plan, gameGlyphs, commentLayout));
            else if (!ReferenceEquals(planRows[i].Plan, plan))
                planRows[i] = new(plan, gameGlyphs, commentLayout);
            planRows[i].Interrupted = runner.IsInterrupted(plan, character, now);
        }
    }

    private void DrawWorkspace(float scale, Occurrence? activeSchedule)
    {
        var available = ImGui.GetContentRegionAvail();
        var footerHeight = ImGui.GetTextLineHeight() + ImGui.GetStyle().ItemSpacing.Y * 2 + 4 * scale;
        var paneHeight = Math.Max(180 * scale, available.Y - footerHeight);
        var listWidth = Math.Clamp(available.X * .28f, 192 * scale, 248 * scale);
        DrawPlans(new(listWidth, paneHeight), scale, activeSchedule);
        ImGui.SameLine();
        var visible = ImGui.BeginChild("Editor", new(0, paneHeight), false);
        try
        {
            if (visible)
                DrawEditor(scale);
        }
        finally
        {
            ImGui.EndChild();
        }
    }

    private void DrawFooter(float scale, ulong character, DateTimeOffset now, Occurrence? activeSchedule)
    {
        ImGui.Separator();
        if (footerSecond != now.ToUnixTimeSeconds())
        {
            footerSecond = now.ToUnixTimeSeconds();
            clockText = $"北京时间  {now.ToOffset(Schedule.Beijing):MM-dd  HH:mm:ss}";
            var name = game.CurrentCharacterName;
            var prefix = string.IsNullOrEmpty(name) ? "" : $"{name} · ";
            footerSummary = character == 0 ? "未登录游戏" : activeSchedule is not null
                ? $"{prefix}当前时段 {activeSchedule.Plan.Start}–{(activeSchedule.Plan.EndsNextDay() ? "次日 " : "")}{activeSchedule.Plan.End}"
                : $"{prefix}已启用 {enabledCount}/{configuration.Plans.Count} 条";
        }
        ImGui.TextDisabled(clockText);
        var summaryWidth = ImGui.CalcTextSize(footerSummary).X;
        var rightEdge = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.SameLine();
        var targetX = rightEdge - summaryWidth;
        if (targetX > ImGui.GetCursorPosX() + 12 * scale)
        {
            ImGui.SetCursorPosX(targetX);
            ImGui.TextDisabled(footerSummary);
        }
    }

    private void DrawPlans(Vector2 size, float scale, Occurrence? activeSchedule)
    {
        ImGui.PushStyleColor(ImGuiCol.Border, ScheduleWindowStyle.SubtleBorderColor);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(8, 7) * scale);
        var visible = ImGui.BeginChild("Plans", size, true);
        ImGui.PopStyleVar();
        try
        {
            if (!visible)
                return;

            var style = ImGui.GetStyle();
            var headerRight = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted($"已保存 ({configuration.Plans.Count})");
            var sortRequested = false;
            if (configuration.Plans.Count >= 2)
            {
                var sortLabel = "排序";
                var sortWidth = ImGui.CalcTextSize(sortLabel).X + style.FramePadding.X * 1.4f;
                ImGui.SameLine();
                ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), headerRight - sortWidth));
                ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(5, 2) * scale);
                sortRequested = ScheduleWindowStyle.SecondaryButton(sortLabel, new(sortWidth, 0));
                ImGui.PopStyleVar();
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("按每日开始时间从早到晚整理列表（开始时间相同时保持原顺序）。");
            }
            ImGui.Separator();

            if (configuration.Plans.Count == 0)
            {
                ImGui.Spacing();
                ImGui.TextDisabled("暂无招募");
                ImGui.TextDisabled("在右侧新建并保存");
                return;
            }

            var rowsVisible = ImGui.BeginChild("PlanListScroll", new(0, 0), false);
            try
            {
                if (!rowsVisible)
                    return;

                var lineHeight = ImGui.GetTextLineHeight();
                var rowHeight = lineHeight * 2 + 12 * scale;
                var draw = ImGui.GetWindowDrawList();
                var normalTextU32 = ImGui.GetColorU32(ScheduleWindowStyle.Color(ImGuiCol.Text));
                var mutedTextU32 = ImGui.GetColorU32(ScheduleWindowStyle.MutedColor);
                var dividerU32 = ImGui.GetColorU32(ScheduleWindowStyle.SubtleBorderColor with { W = 0.28f });

                var moveFrom = -1;
                var moveTo = -1;
                var duplicateIndex = -1;
                var toggleIndex = -1;
                var deleteIndex = -1;

                for (var i = 0; i < planRows.Count; i++)
                {
                    var row = planRows[i];
                    var plan = row.Plan;
                    var isSelected = selected == i;
                    var interrupted = row.Interrupted;
                    var isOwned = runner.OwnedPlanId == plan.Id;
                    var isCurrentSlot = activeSchedule?.Plan.Id == plan.Id;
                    var invalidReason = row.Error ?? blockedPlans.GetValueOrDefault(plan.Id);
                    var isInvalid = invalidReason is not null;

                    string? badgeText = null;
                    Vector4 badgeColor = default;
                    if (isOwned)
                    {
                        badgeText = "运行中";
                        badgeColor = ScheduleWindowStyle.SuccessColor;
                    }
                    else if (interrupted)
                    {
                        badgeText = "已中断";
                        badgeColor = ScheduleWindowStyle.WarningColor;
                    }
                    else if (!plan.Enabled)
                    {
                        badgeText = "停用";
                        badgeColor = ScheduleWindowStyle.MutedColor;
                    }
                    else if (isInvalid)
                    {
                        badgeText = "需修改";
                        badgeColor = ScheduleWindowStyle.DangerColor;
                    }
                    else if (isCurrentSlot)
                    {
                        badgeText = "当前";
                        badgeColor = ScheduleWindowStyle.InfoColor;
                    }

                    ImGui.PushID(row.Id);
                    var rowMin = ImGui.GetCursorScreenPos();
                    var rowWidth = ImGui.GetContentRegionAvail().X;
                    if (ImGui.Selectable("##PlanRow", isSelected, ImGuiSelectableFlags.None, new(rowWidth, rowHeight)) && !isSelected)
                    {
                        RememberDraft();
                        SelectPlan(i);
                    }

                    var hovered = ImGui.IsItemHovered();
                    var rowVisible = ImGui.IsItemVisible();
                    if (scrollToSelection && isSelected)
                        ImGui.SetScrollHereY();

                    if (ImGui.BeginPopupContextItem("PlanContext"))
                    {
                        ImGui.BeginDisabled(isInvalid && !plan.Enabled);
                        if (ImGui.MenuItem(plan.Enabled ? "停用此招募" : "启用此招募"))
                            toggleIndex = i;
                        ImGui.EndDisabled();
                        ImGui.BeginDisabled(isInvalid);
                        if (ImGui.MenuItem("复制为新招募"))
                            duplicateIndex = i;
                        ImGui.EndDisabled();
                        ImGui.Separator();
                        if (ImGui.MenuItem("上移", "", false, i > 0))
                        {
                            moveFrom = i;
                            moveTo = i - 1;
                        }
                        if (ImGui.MenuItem("下移", "", false, i < configuration.Plans.Count - 1))
                        {
                            moveFrom = i;
                            moveTo = i + 1;
                        }
                        ImGui.Separator();
                        if (ImGui.BeginMenu("删除此招募"))
                        {
                            ImGui.TextDisabled(row.Time);
                            if (ImGui.MenuItem("确认删除"))
                                deleteIndex = i;
                            ImGui.EndMenu();
                        }
                        ImGui.EndPopup();
                    }
                    if (!rowVisible)
                    {
                        ImGui.PopID();
                        continue;
                    }

                    var accentBarColor = isOwned ? ScheduleWindowStyle.SuccessColor :
                        interrupted ? ScheduleWindowStyle.WarningColor :
                        isCurrentSlot && plan.Enabled ? ScheduleWindowStyle.InfoColor :
                        (Vector4?)null;
                    if (accentBarColor is { } barColor)
                    {
                        draw.AddRectFilled(
                            new Vector2(rowMin.X, rowMin.Y + 3 * scale),
                            new Vector2(rowMin.X + 3 * scale, rowMin.Y + rowHeight - 3 * scale),
                            ImGui.GetColorU32(barColor), 2 * scale);
                    }

                    var padLeft = 7 * scale;
                    var padRight = 4 * scale;
                    var topY = rowMin.Y + 4 * scale;
                    var bottomY = topY + lineHeight + 3 * scale;

                    var badgeWidth = badgeText is not null ? ScheduleWindowStyle.MeasureBadgeWidth(badgeText, scale) : 0f;
                    var contentWidth = rowWidth - padLeft - padRight;
                    var badgeSpace = badgeWidth > 0 ? badgeWidth + 6 * scale : 0;
                    var badgeBelow = badgeSpace > 0 && ImGui.CalcTextSize(row.Time).X + badgeSpace > contentWidth;
                    draw.AddText(new Vector2(rowMin.X + padLeft, topY),
                        plan.Enabled ? normalTextU32 : mutedTextU32, FitRowText(row.Time, contentWidth));

                    if (badgeText is not null)
                    {
                        var badgePos = new Vector2(rowMin.X + rowWidth - padRight - badgeWidth, (badgeBelow ? bottomY : topY) - scale);
                        ScheduleWindowStyle.DrawBadge(badgeText, badgeColor, scale, badgePos);
                    }

                    var hasDraft = unsavedDrafts.ContainsKey(plan.Id);
                    var subBudget = contentWidth - (badgeBelow ? badgeSpace : 0);
                    draw.AddText(new Vector2(rowMin.X + padLeft, bottomY),
                        hasDraft ? ImGui.GetColorU32(ScheduleWindowStyle.WarningColor) : mutedTextU32, row.FitSummary(subBudget));

                    if (i + 1 < configuration.Plans.Count)
                    {
                        draw.AddLine(
                            new Vector2(rowMin.X + 4 * scale, rowMin.Y + rowHeight),
                            new Vector2(rowMin.X + rowWidth - 4 * scale, rowMin.Y + rowHeight),
                            dividerU32);
                    }

                    if (hovered)
                        DrawPlanTooltip(plan, interrupted, isOwned, invalidReason, hasDraft);

                    ImGui.PopID();
                }

                scrollToSelection = false;
                if (sortRequested)
                    SortPlansByStartTime();
                else if (toggleIndex >= 0)
                    TogglePlanEnabled(toggleIndex);
                else if (duplicateIndex >= 0)
                    DuplicatePlan(duplicateIndex);
                else if (moveFrom >= 0 && moveTo >= 0)
                    MovePlan(moveFrom, moveTo);
                else if (deleteIndex >= 0)
                    RemovePlanAt(deleteIndex);
            }
            finally
            {
                ImGui.EndChild();
            }
        }
        finally
        {
            ImGui.EndChild();
            ImGui.PopStyleColor();
        }
    }

    private static string BuildPlanSubline(Plan plan)
    {
        var scope = plan.Scope == RecruitmentScope.CrossWorld ? "跨服" : "本服";
        var comment = string.IsNullOrWhiteSpace(plan.Comment) ? "（无留言）" : plan.Comment;
        return $"{scope} · {comment}";
    }

    private void SortPlansByStartTime()
    {
        var selectedId = selected >= 0 && selected < configuration.Plans.Count ? configuration.Plans[selected].Id : (Guid?)null;
        var sorted = configuration.Plans
            .Select((plan, index) => (plan, index, hasTime: plan.TryGetTimes(out var start, out _), start))
            .OrderBy(item => item.hasTime ? 0 : 1)
            .ThenBy(item => item.start)
            .ThenBy(item => item.index)
            .Select(item => item.plan)
            .ToList();
        configuration.Plans.Clear();
        configuration.Plans.AddRange(sorted);
        if (selectedId is { } id)
            selected = configuration.Plans.FindIndex(item => item.Id == id);
        scrollToSelection = true;
        SavePlanChanges();
    }

    private void TogglePlanEnabled(int index)
    {
        var updated = configuration.Plans[index] with { Enabled = !configuration.Plans[index].Enabled };
        configuration.Plans[index] = updated;
        if (selected == index)
            draft = draft with { Enabled = updated.Enabled };
        else if (unsavedDrafts.TryGetValue(updated.Id, out var editing))
            unsavedDrafts[updated.Id] = editing with { Enabled = updated.Enabled };
        SavePlanChanges();
    }

    private void DuplicatePlan(int index)
    {
        RememberDraft();
        var copy = configuration.Plans[index] with { Id = Guid.NewGuid() };
        configuration.Plans.Insert(index + 1, copy);
        SelectPlan(index + 1);
        scrollToSelection = true;
        SavePlanChanges();
    }

    private void MovePlan(int from, int to)
    {
        var item = configuration.Plans[from];
        configuration.Plans.RemoveAt(from);
        configuration.Plans.Insert(to, item);
        if (selected == from)
            selected = to;
        else if (from < to && selected > from && selected <= to)
            selected--;
        else if (from > to && selected >= to && selected < from)
            selected++;
        SavePlanChanges();
    }

    private void RemovePlanAt(int index)
    {
        unsavedDrafts.Remove(configuration.Plans[index].Id);
        configuration.Plans.RemoveAt(index);
        if (selected == index)
        {
            if (configuration.Plans.Count == 0)
                StartNewPlan();
            else
                SelectPlan(Math.Min(index, configuration.Plans.Count - 1));
        }
        else if (selected > index)
            selected--;
        confirmDelete = false;
        SavePlanChanges();
    }

    private void SavePlanChanges()
    {
        displayedMinute = -1;
        plansDirty = true;
        RefreshHasEligiblePlansFast();
        Save();
    }

    private void SelectPlan(int index)
    {
        scrollToEditor = true;
        selected = index;
        var saved = configuration.Plans[index];
        draft = unsavedDrafts.Remove(saved.Id, out var editing) ? editing : saved;
        confirmDelete = false;
        showPreviewStatus = false;
        previewRequest = null;
        glyphInsertNotice = null;
        copiedCommentUntil = 0;
    }

    private static string ScopeName(RecruitmentScope scope) => scope == RecruitmentScope.CrossWorld ? "跨服小队" : "服务器内";

    private static string FitRowText(string text, float width)
    {
        if (width <= 0)
            return "";
        if (ImGui.CalcTextSize(text).X <= width)
            return text;
        const string ellipsis = "…";
        var budget = width - ImGui.CalcTextSize(ellipsis).X;
        if (budget <= 0)
            return ellipsis;
        var start = 0;
        var end = text.Length;
        while (start < end)
        {
            var mid = (start + end + 1) / 2;
            if (ImGui.CalcTextSize(text.AsSpan(0, mid)).X <= budget)
                start = mid;
            else
                end = mid - 1;
        }
        return text[..start] + ellipsis;
    }

    private static void DrawPlanTooltip(Plan plan, bool interrupted, bool isOwned, string? error, bool hasDraft)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24);
        ImGui.TextUnformatted($"{RecruitmentCategories.Name(plan.Category)} · {ScopeName(plan.Scope)}");
        var meta = new List<string>();
        if (plan.FormatDuration() is { } duration)
            meta.Add($"时长 {duration}");
        if (plan.MinimumItemLevel is { } itemLevel)
            meta.Add(itemLevel == 0 ? "装等不限" : $"装等 {itemLevel}");
        meta.Add($"剩 {plan.RenewWhenRemainingMinutes} 分续期");
        if (plan.LockBeastmaster is true)
            meta.Add("锁位驯兽师");
        ImGui.TextDisabled(string.Join(" · ", meta));
        if (hasDraft)
            ImGui.TextColored(ScheduleWindowStyle.WarningColor, "有未保存的修改，点击继续编辑。");
        if (isOwned)
            ImGui.TextColored(ScheduleWindowStyle.SuccessColor, "当前正在自动运行此招募。");
        if (interrupted)
            ImGui.TextColored(ScheduleWindowStyle.WarningColor, "本次已手动中断，后续班次照常进行。");
        if (error is not null)
            ImGui.TextColored(ScheduleWindowStyle.DangerColor, $"已跳过。{error}");
        if (!string.IsNullOrEmpty(plan.Comment))
        {
            ImGui.Separator();
            ImGui.TextUnformatted(plan.Comment);
        }
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private static void DrawPresetTooltip(RecruitmentPreset preset)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24);
        ImGui.TextColored(preset.UsesGameDraft ? ScheduleWindowStyle.SuccessColor : ScheduleWindowStyle.InfoColor,
            preset.UsesGameDraft ? "点击载入到当前打开的游戏招募编辑窗" : "点击直接发布招募（当前无招募且无排班冲突时）");
        ImGui.TextUnformatted($"{RecruitmentCategories.Name(preset.Category)} · {ScopeName(preset.Scope)}");
        var meta = new List<string>();
        if (preset.MinimumItemLevel is { } itemLevel)
            meta.Add(itemLevel == 0 ? "平均品级不限" : $"平均品级 {itemLevel}");
        if (preset.LockBeastmaster)
            meta.Add("锁位驯兽师");
        if (meta.Count > 0)
            ImGui.TextDisabled(string.Join(" · ", meta));
        if (!string.IsNullOrEmpty(preset.Comment))
        {
            ImGui.Separator();
            ImGui.TextUnformatted(preset.Comment);
        }
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private void DrawEditor(float scale)
    {
        var style = ImGui.GetStyle();
        var enabled = draft.Enabled;
        var comment = draft.Comment ?? "";
        var reviewedDraft = draftReview;
        RefreshDraftValidation();

        var isDirty = selected >= 0 && selected < configuration.Plans.Count && draft != configuration.Plans[selected];
        var buttonHeight = Math.Max(ImGui.GetFrameHeight(), 28 * scale);
        var editorRight = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;

        if (scrollToEditor)
        {
            ImGui.SetScrollY(0);
            scrollToEditor = false;
        }
        var titleX = ImGui.GetCursorPosX();
        ImGui.AlignTextToFramePadding();
        if (isDirty)
            ImGui.TextColored(ScheduleWindowStyle.WarningColor, "未保存");
        else
            ImGui.TextUnformatted(selected < 0 ? "新建招募" : "编辑招募");
        ImGui.SameLine(titleX + ImGui.CalcTextSize("编辑招募").X + 10 * scale);
        if (ImGui.Checkbox("启用此招募", ref enabled))
            draft = draft with { Enabled = enabled };
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("保存后，此招募会按每日时间自动执行。");

        // Right-aligned action buttons
        var saveLabel = selected < 0 ? "保存招募" : "保存修改";
        var saveWidth = ImGui.CalcTextSize(saveLabel).X + style.FramePadding.X * 2;
        var revertWidth = isDirty ? ImGui.CalcTextSize("还原").X + style.FramePadding.X * 2 + style.ItemSpacing.X : 0f;
        var previewWidth = ImGui.CalcTextSize("预填").X + style.FramePadding.X * 2;
        var deleteWidth = selected >= 0 ? ImGui.CalcTextSize("删除").X + style.FramePadding.X * 2 + style.ItemSpacing.X : 0f;
        var totalButtonsWidth = saveWidth + revertWidth + previewWidth + style.ItemSpacing.X + deleteWidth;
        ImGui.SameLine();
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), editorRight - totalButtonsWidth));
        if (isDirty)
        {
            if (ScheduleWindowStyle.SecondaryButton("还原", new(0, buttonHeight)))
            {
                SelectPlan(selected);
                comment = draft.Comment ?? "";
                RefreshDraftValidation();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("放弃未保存的修改，恢复到上次保存的内容。");
            ImGui.SameLine();
        }

        var review = reviewedDraft?.Original == comment ? reviewedDraft.Result : null;
        var validation = draftError ?? CommentSizeError(comment, review);
        ImGui.BeginDisabled(validation is not null);
        var saveRequested = ScheduleWindowStyle.PrimaryButton(saveLabel, new(saveWidth, buttonHeight));
        ImGui.EndDisabled();
        if (validation is not null && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(validation);
        ImGui.SameLine();
        ImGui.BeginDisabled(validation is not null || review is { PublishText: null });
        var previewRequested = ScheduleWindowStyle.SecondaryButton("预填", new(previewWidth, buttonHeight));
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(validation ?? review?.Error ?? "将当前草稿填入本地游戏招募编辑窗核对（不会自动发布，暂停自动招募且当前无招募时可用）。");

        if (selected >= 0)
        {
            ImGui.SameLine();
            ImGui.BeginDisabled(confirmDelete);
            if (ScheduleWindowStyle.SecondaryButton("删除", new(0, buttonHeight)))
                confirmDelete = true;
            ImGui.EndDisabled();
        }

        var deleteRequested = false;
        if (selected >= 0 && confirmDelete)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ScheduleWindowStyle.DangerColor,
                runner.OwnedPlanId == draft.Id ? "删除并结束当前招募？" : "确定删除这条招募？");
            ImGui.SameLine();
            deleteRequested = ScheduleWindowStyle.DangerButton("确认删除", new(0, 24 * scale));
            ImGui.SameLine();
            if (ScheduleWindowStyle.SecondaryButton("取消##DeletePlan", new(0, 24 * scale)))
                confirmDelete = false;
        }
        ImGui.Separator();

        DrawFields(scale);

        // Comment header row: title + quick tools + byte counter
        var commentRight = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("招募留言");
        if (orderedGameGlyphs.Count > 0)
        {
            ImGui.SameLine(0, 8 * scale);
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6, 2) * scale);
            if (ScheduleWindowStyle.SecondaryButton("插入图标", default))
            {
                glyphInsertNotice = null;
                ImGui.OpenPopup("GameGlyphPicker");
            }
            ImGui.PopStyleVar();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("插入国服游戏字体支持显示的招募图标（如爪印、HQ、编号等）。");
            DrawGlyphPickerPopup(scale);
            comment = draft.Comment ?? "";
            RefreshDraftValidation();
        }

        ImGui.SameLine();
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6, 2) * scale);
        var copiedNow = Environment.TickCount64 < copiedCommentUntil;
        var copyReview = reviewedDraft?.Original == comment ? reviewedDraft.Result : null;
        var copyText = copyReview?.PublishText ?? comment;
        ImGui.BeginDisabled(string.IsNullOrEmpty(copyText));
        if (ScheduleWindowStyle.SecondaryButton(copiedNow ? "已复制" : "复制", default))
        {
            if (copyReview is null && game.CurrentCharacter != 0)
                copyText = CheckComment(comment)?.PublishText ?? comment;
            ImGui.SetClipboardText(copyText);
            copiedCommentUntil = Environment.TickCount64 + 1500;
        }
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(copyText != comment ? "复制已加符号的发送文案。" : "复制当前原文。");
        ImGui.PopStyleVar();

        var byteText = draftMeasure.Counter;
        var byteColor = draftMeasure.Exceeded
            ? ScheduleWindowStyle.DangerColor
            : draftMeasure.Bytes >= 170
                ? ScheduleWindowStyle.WarningColor
                : ScheduleWindowStyle.MutedColor;
        var counterX = commentRight - ImGui.CalcTextSize(byteText).X;
        var cleanReview = reviewedDraft is { Result: { Available: true, Highlights.Count: 0, Error: null } } &&
                          reviewedDraft.Original == comment && reviewedDraft.Result.PublishText == comment;
        var showOverflow = draftMeasure.OverflowIndex >= 0;
        var showHit = copyReview is { Highlights.Count: > 0 };
        var checkedLabel = showOverflow ? $"第 {draftMeasure.OverflowIndex + 1} 字起超出" :
            showHit ? $"屏蔽词 {copyReview!.Highlights.Count} 处" : "未检出屏蔽词";
        var resultWidth = ImGui.CalcTextSize(checkedLabel).X;
        ImGui.SameLine();
        var inlineResult = (cleanReview || showOverflow || showHit) && ImGui.GetCursorPosX() + resultWidth + 12 * scale <= counterX;
        var inlineError = inlineResult && showOverflow ? draftMeasure.Error : null;
        if (inlineResult)
        {
            ImGui.SetCursorPosX(counterX - resultWidth - 12 * scale);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(showOverflow || showHit ? ScheduleWindowStyle.DangerColor : ScheduleWindowStyle.SuccessColor, checkedLabel);
            ImGui.SameLine();
        }
        if (ImGui.GetCursorPosX() > counterX)
            ImGui.NewLine();
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), counterX));
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(byteColor, byteText);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(draftMeasure.Error ?? "按国服招募框的字体和宽度估算，最多 2 行、192 个 UTF-8 字节。");

        ImGui.SetNextItemWidth(-1);
        if (ImGui.InputTextWithHint("##Comment", "输入留言或插入游戏图标，自动折行最多 2 行", ref comment, 512))
        {
            draft = draft with { Comment = comment };
            copiedCommentUntil = 0;
            glyphInsertNotice = null;
        }

        if (glyphInsertNotice is not null)
            ImGui.TextColored(ScheduleWindowStyle.WarningColor, glyphInsertNotice);

        RefreshDraftValidation();
        var error = draftError ?? CommentSizeError(comment);
        if (saveRequested && error is null)
            error = ConfirmCommentSize(comment);
        if (saveRequested && error is null)
        {
            draft = draft.NormalizeTimes();
            if (selected < 0)
            {
                configuration.Plans.Add(draft);
                selected = configuration.Plans.Count - 1;
            }
            else
                configuration.Plans[selected] = draft;
            scrollToSelection = true;
            confirmDelete = false;
            SavePlanChanges();
        }
        if (previewRequested && error is null)
        {
            previewRequest = draft;
            previewFilterError = null;
            showPreviewStatus = true;
        }
        if (deleteRequested)
        {
            RemovePlanAt(selected);
            RefreshDraftValidation();
            comment = draft.Comment ?? "";
            error = draftError ?? CommentSizeError(comment);
        }

        var hasValidationError = error is not null && (comment.Length != 0 || !draft.TryGetTimes(out _, out _));
        if (hasValidationError && error != inlineError)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ScheduleWindowStyle.DangerColor);
            ImGui.TextWrapped(error!);
            ImGui.PopStyleColor();
        }

        if (showPreviewStatus)
        {
            var statusMsg = previewRequest is null
                ? previewFilterError ?? runner.PreviewStatus ?? "正在准备预填…"
                : "正在准备预填…";
            var isWarn = previewFilterError is not null || statusMsg.Contains("暂停") ||
                         statusMsg.Contains("已有") || statusMsg.Contains("无法") || statusMsg.Contains("未及时");
            var closeW = ImGui.CalcTextSize("×").X + style.FramePadding.X * 1.6f;
            ImGui.AlignTextToFramePadding();
            ImGui.PushStyleColor(ImGuiCol.Text, isWarn ? ScheduleWindowStyle.WarningColor : ScheduleWindowStyle.InfoColor);
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + Math.Max(60 * scale, ImGui.GetContentRegionAvail().X - closeW - style.ItemSpacing.X));
            ImGui.TextUnformatted(statusMsg);
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), editorRight - closeW));
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(5, 2) * scale);
            if (ScheduleWindowStyle.SecondaryButton("×##DismissPreviewStatus", new(closeW, 0)))
                showPreviewStatus = false;
            ImGui.PopStyleVar();
        }

        if (pendingSave is { } saveTask)
        {
            if (!saveTask.IsCompleted)
                ImGui.TextDisabled("正在保存设置…");
            else if (!saveTask.IsCompletedSuccessfully || !saveTask.Result)
                ImGui.TextColored(ScheduleWindowStyle.DangerColor, "写入设置失败，当前更改仍在窗口中。请再次保存。");
        }

        var currentReview = reviewedDraft?.Original == comment ? reviewedDraft.Result : null;
        var fitsInput = ImGui.CalcTextSize(comment).X + 2 * style.FramePadding.X + 4 * scale < ImGui.GetContentRegionAvail().X;
        if (!string.IsNullOrWhiteSpace(comment) && (draftMeasure.Lines >= 2 || !fitsInput ||
            currentReview is { Highlights.Count: > 0 } || (!inlineResult && currentReview is not null)))
        {
            var minHeight = draftMeasure.OverflowIndex >= 0
                ? ImGui.GetTextLineHeight() * 3 + 24 * scale : (inlineResult ? 58 : 76) * scale;
            if (currentReview is { Highlights.Count: > 0 })
                minHeight = ReviewHeight(comment, currentReview, scale, inlineResult);
            var previewHeight = Math.Max(minHeight, ImGui.GetContentRegionAvail().Y);
            DrawCommentPreviewCard(scale, previewHeight, comment, currentReview, inlineResult);
        }
    }

    private void DrawGlyphPickerPopup(float scale)
    {
        if (!ImGui.IsPopupOpen("GameGlyphPicker"))
            return;

        var safeArea = ImGui.GetMainViewport().WorkSize - ImGui.GetStyle().DisplaySafeAreaPadding * 2;
        // Popups auto-size every frame, including when their scrollable child uses the remaining space.
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(360, 260) * scale, Vector2.Max(Vector2.One, safeArea)), ImGuiCond.Always);
        if (!ImGui.BeginPopup("GameGlyphPicker", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            return;

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("点击插入游戏图标");
        ImGui.SameLine();
        ImGui.Checkbox("显示全部", ref showAllGlyphs);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"当前国服字体共加载了 {orderedGameGlyphs.Count} 个可显示的游戏图标。");
        ImGui.Separator();

        var source = showAllGlyphs || featuredGlyphs.Count == 0 ? orderedGameGlyphs : featuredGlyphs;
        if (ImGui.BeginChild("GlyphGrid", new(0, 0), false, ImGuiWindowFlags.AlwaysVerticalScrollbar))
        {
            var buttonExtent = 30 * scale;
            var spacing = ImGui.GetStyle().ItemSpacing.X;
            var avail = ImGui.GetContentRegionAvail().X;
            var columns = Math.Max(1, (int)((avail + spacing) / (buttonExtent + spacing)));

            for (var i = 0; i < source.Count; i++)
            {
                if (i % columns != 0)
                    ImGui.SameLine();
                var buttonSize = new Vector2(buttonExtent);
                if (!ImGui.IsRectVisible(buttonSize))
                {
                    ImGui.Dummy(buttonSize);
                    continue;
                }
                var ch = source[i];
                if (ScheduleWindowStyle.SecondaryButton(ch.ToString(), buttonSize))
                {
                    var current = draft.Comment ?? "";
                    var next = current + ch;
                    if (commentLayout.Validate(next) is { } limit)
                    {
                        glyphInsertNotice = $"未插入图标。{limit}";
                    }
                    else
                    {
                        draft = draft with { Comment = next };
                        copiedCommentUntil = 0;
                        glyphInsertNotice = null;
                    }
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"图标：{ch}  (U+{(int)ch:X4}，占 3 字节)");
            }
        }
        ImGui.EndChild();
        ImGui.EndPopup();
    }

    private float ReviewHeight(string comment, CommentFilterResult review, float scale, bool inlineResult = false)
    {
        var rows = commentLayout.Measure(comment).Lines + (inlineResult ? 0 : 1);
        if (review.PublishText is { } outgoing && outgoing != comment)
            rows += 1 + commentLayout.Measure(outgoing).Lines;
        return (ImGui.GetTextLineHeight() + 4 * scale) * rows + 28 * scale;
    }

    private void DrawCommentPreviewCard(float scale, float height, string comment, CommentFilterResult? review, bool inlineResult)
    {
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ScheduleWindowStyle.SurfaceCardColor);
        ImGui.PushStyleColor(ImGuiCol.Border, ScheduleWindowStyle.SubtleBorderColor);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 8) * scale);
        var visible = ImGui.BeginChild("CommentPreviewCard", new(0, height), true);
        try
        {
            if (!visible)
                return;

            var wrapWidth = Math.Max(40 * scale, ImGui.GetContentRegionAvail().X - 2 * scale);
            var measure = commentLayout.Measure(comment);
            var hasHighlights = review is { Highlights.Count: > 0 };
            if (measure.OverflowIndex >= 0)
                review = null;
            else if (hasHighlights && !inlineResult)
            {
                ImGui.TextColored(ScheduleWindowStyle.DangerColor, $"发现 {review!.Highlights.Count} 处屏蔽词");
            }
            else if (review is { Available: true, Error: null } && !inlineResult)
            {
                ImGui.TextColored(ScheduleWindowStyle.SuccessColor, "未检出屏蔽词");
            }
            else if (review is { Available: false })
            {
                ImGui.TextDisabled("游戏屏蔽词检测暂不可用");
            }
            else if (review is null)
            {
                ImGui.TextDisabled("留言预览");
            }

            ScheduleWindowStyle.DrawHighlightedComment(comment, review?.Highlights, wrapWidth, scale, measure);

            if (review is { PublishText: { } outgoing } && outgoing != comment)
            {
                ImGui.Separator();
                var measured = commentLayout.Measure(outgoing);
                ImGui.TextColored(measured.Exceeded ? ScheduleWindowStyle.DangerColor : ScheduleWindowStyle.InfoColor,
                    $"已自动加符号 · {measured.Counter}");
                ScheduleWindowStyle.DrawHighlightedComment(outgoing, null, wrapWidth, scale, measured);
            }
        }
        finally
        {
            ImGui.EndChild();
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(2);
        }
    }

    private void DrawFields(float scale)
    {
        if (!ImGui.BeginTable("PlanFields", 2, ImGuiTableFlags.SizingStretchProp))
            return;

        ImGui.TableSetupColumn("标签", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("自动续期").X + 8 * scale);
        ImGui.TableSetupColumn("值", ImGuiTableColumnFlags.WidthStretch);

        FieldLabel("每日时间");
        var fieldRight = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        var start = draft.Start ?? "";
        var end = draft.End ?? "";
        ImGui.SetNextItemWidth(66 * scale);
        if (ImGui.InputText("##Start", ref start, 16)) draft = draft with { Start = start };
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(draftOvernight ? "至次日" : "至");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(66 * scale);
        if (ImGui.InputText("##End", ref end, 16)) draft = draft with { End = end };
        if (draftDuration is { } duration && ImGui.CalcTextSize(duration).X + 12 * scale <= fieldRight - ImGui.GetItemRectMax().X)
        {
            ImGui.SameLine(0, 10 * scale);
            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled(duration);
        }

        FieldLabel("招募分类");
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##Category", RecruitmentCategories.Name(draft.Category), ImGuiComboFlags.HeightLargest))
        {
            foreach (var (category, name) in RecruitmentCategories.InGameOrder)
            {
                if (ImGui.Selectable(name, draft.Category == category)) draft = draft with { Category = category };
                if (draft.Category == category) ImGui.SetItemDefaultFocus();
            }
            ImGui.EndCombo();
        }

        FieldLabel("招募范围");
        var style = ImGui.GetStyle();
        var lockWidth = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + ImGui.CalcTextSize("锁位驯兽师").X;
        var itemLabelWidth = ImGui.CalcTextSize("装等").X + 6 * scale;
        var secondaryWidth = Math.Max(lockWidth, itemLabelWidth + 58 * scale);
        var secondaryX = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - secondaryWidth;

        if (ImGui.RadioButton("跨服小队", draft.Scope == RecruitmentScope.CrossWorld))
            draft = draft with { Scope = RecruitmentScope.CrossWorld };
        ImGui.SameLine();
        if (ImGui.RadioButton("服务器内", draft.Scope == RecruitmentScope.World))
            draft = draft with { Scope = RecruitmentScope.World };

        ImGui.SameLine();
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), secondaryX));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("装等");
        ImGui.SameLine(0, 6 * scale);
        ImGui.SetNextItemWidth(secondaryWidth - itemLabelWidth);
        var itemLevel = draft.MinimumItemLevel;
        if (DrawMinimumItemLevelInput(ref itemLevel))
            draft = draft with { MinimumItemLevel = itemLevel };

        FieldLabel("自动续期");
        var renew = draft.RenewWhenRemainingMinutes;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("剩余");
        ImGui.SameLine(0, 6 * scale);
        ImGui.SetNextItemWidth(96 * scale);
        if (ImGui.InputInt("##RenewMinutes", ref renew))
            draft = draft with { RenewWhenRemainingMinutes = Math.Clamp(renew, 1, 59) };
        ImGui.SameLine(0, 6 * scale);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("分钟");

        ImGui.SameLine();
        ImGui.SetCursorPosX(Math.Max(ImGui.GetCursorPosX(), secondaryX));
        var lockBeastmaster = draft.LockBeastmaster is true;
        if (ImGui.Checkbox("锁位驯兽师", ref lockBeastmaster))
            draft = draft with { LockBeastmaster = lockBeastmaster };
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("八人招募的最后一格仅限驯兽师。随当前招募一起保存。");

        ImGui.EndTable();
    }

    private static bool DrawMinimumItemLevelInput(ref int? itemLevel)
    {
        var text = itemLevel?.ToString(CultureInfo.InvariantCulture) ?? "";
        var changed = ImGui.InputTextWithHint("##MinimumItemLevel", "默认", ref text, 4, ImGuiInputTextFlags.CharsDecimal);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("最低平均品级：留空沿用游戏设置，输入 0 取消装等限制。");
        if (!changed)
            return false;
        if (text.Length == 0)
        {
            itemLevel = null;
            return true;
        }
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var minimum))
            return false;
        itemLevel = minimum;
        return true;
    }

    private static void FieldLabel(string label)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(ScheduleWindowStyle.MutedColor, label);
        ImGui.TableNextColumn();
    }

    private void RefreshDraftValidation()
    {
        if (ReferenceEquals(validatedDraft, draft))
            return;
        validatedDraft = draft;
        draftMeasure = commentLayout.Measure(draft.Comment);
        draftError = draft.Validate(gameGlyphs) ?? draftMeasure.Error;
        draftDuration = draft.FormatDuration();
        draftOvernight = draft.EndsNextDay();
    }

    // A click can arrive before the next periodic review of the latest edit.
    private string? ConfirmCommentSize(string? comment) =>
        CommentSizeError(comment, game.CurrentCharacter != 0 ? CheckComment(comment) : null);

    // A rewrite can add punctuation, pushing an otherwise valid comment onto a third line.
    private string? CommentSizeError(string? original, CommentFilterResult? checkedResult = null)
    {
        if (string.IsNullOrEmpty(original))
            return null;
        if (commentLayout.Validate(original) is { } error)
            return error;
        checkedResult ??= filterCache.GetValueOrDefault(original);
        if (checkedResult is { PublishText: null, Error: { } reason })
            return reason;
        return checkedResult?.PublishText is { } outgoing && outgoing != original &&
               commentLayout.Validate(outgoing) is { } rewrittenError
            ? $"自动改写后超限。{rewrittenError}" : null;
    }

    private CommentFilterResult? CheckComment(string? comment)
    {
        if (comment is null || !PlainComment.IsValid(comment, gameGlyphs) || commentLayout.Measure(comment).Exceeded)
            return null;
        if (filterCache.TryGetValue(comment, out var result))
            return result;

        result = commentFilter.Analyze(comment, gameGlyphs, text => !commentLayout.Measure(text).Exceeded);
        if (!result.Available && commentFilter.IsSupported)
        {
            if (retryFilterAt == 0)
                retryFilterAt = Environment.TickCount64 + 1500;
            return result;
        }
        if (filterCache.Count >= 96)
            filterCache.Clear();
        filterCache[comment] = result;
        return result;
    }

    private Plan? ResolveComment(Plan plan, out string? error)
    {
        var result = CheckComment(plan.Comment);
        error = plan.Validate(gameGlyphs) ?? CommentSizeError(plan.Comment, result);
        if (error is not null)
            return null;
        if (result is null)
            return plan;
        if (result.PublishText is not { } publishText)
        {
            error = result.Error ?? "游戏屏蔽了部分留言，请修改后再试。";
            return null;
        }
        return publishText == plan.Comment ? plan : plan with { Comment = publishText };
    }

    private void RefreshHasEligiblePlansFast()
    {
        hasEligiblePlans = configuration.Plans.Any(plan =>
            plan.Enabled && plan.Validate(gameGlyphs) is null && CommentSizeError(plan.Comment) is null &&
            !(filterCache.TryGetValue(plan.Comment ?? "", out var cached) && cached.PublishText is null));
    }

    private void ResolvePlans()
    {
        displayedMinute = -1;
        resolvedPlans = new(configuration.Plans.Count);
        blockedPlans.Clear();
        foreach (var plan in configuration.Plans)
        {
            if (!plan.Enabled)
                continue;
            if (ResolveComment(plan, out var error) is { } resolved)
                resolvedPlans.Add(resolved);
            else
                blockedPlans[plan.Id] = error ?? "请修改招募留言。";
        }
        hasEligiblePlans = resolvedPlans.Count > 0;
        plansDirty = false;
    }

    private void Save()
    {
        var snapshot = new Configuration
        {
            Version = configuration.Version,
            ActiveCharacter = configuration.ActiveCharacter,
            AutoRenewCurrentRecruitment = configuration.AutoRenewCurrentRecruitment,
            PreventSlotLocks = configuration.PreventSlotLocks,
            Plans = [.. configuration.Plans],
            Presets = [.. configuration.Presets],
            Interruptions = [.. configuration.Interruptions]
        };
        // The storage call is synchronous. Queue independent snapshots so database writes never block drawing.
        Task previous = pendingSave ?? Task.FromResult(true);
        pendingSave = previous.ContinueWith(_ =>
        {
            try
            {
                pluginInterface.SavePluginConfig(snapshot);
                return true;
            }
            catch (Exception error)
            {
                log.Error(error, "保存定时招募设置失败");
                return false;
            }
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    public void Dispose()
    {
        detachListingListener();
        framework.Update -= Update;
        pluginInterface.UiBuilder.Draw -= Draw;
        pluginInterface.UiBuilder.OpenMainUi -= Open;
        pluginInterface.UiBuilder.OpenConfigUi -= Open;
        if (commandRegistered)
            commands.RemoveHandler(OpenCommand);
        try
        {
            pendingSave?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception error)
        {
            log.Warning(error, "插件卸载时等待保存设置未完成。");
        }
        nativeShortcut.Dispose();
        font.Dispose();
    }
}
