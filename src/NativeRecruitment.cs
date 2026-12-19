using System.Diagnostics;
using System.Text;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Gui.PartyFinder.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Text.ReadOnly;
using Stage = PartyFinderScheduleCN.RecruitmentStage;

namespace PartyFinderScheduleCN;

internal sealed unsafe partial class NativeRecruitment(IClientState client, IPlayerState player, ICondition condition,
    IGameGui gui, CommentLayout commentLayout, IPluginLog log) : IRecruitmentGame
{
    private const int FullPartySlots = 8;
    private const int ReservedSlot = FullPartySlots - 1;
    private const byte BeastmasterClassJobId = 43;
    private const ulong BeastmasterOnly = (ulong)JobFlags.Beastmaster;
    private const ulong AnyJob = ulong.MaxValue;
    private Stage stage;
    private ushort boardId;
    private ushort detailId;
    private ushort existingDetailId;
    private ushort editorId;
    private bool leaveEditorOpen;
    private bool openedRenewalEditor;
    private sealed record ManualDraft(ManualEdit Edit, AgentLookingForGroup.DutyCategory Category, ushort Duty,
        ushort ItemLevel, AgentLookingForGroup.JoinCondition Flags, byte[] Comment);
    private ManualDraft? manualDraft;
    public ManualEdit? PendingManualEdit => stage == Stage.Editor && !Submitted ? manualDraft?.Edit : null;
    public bool VerifiedManualDetail
    {
        get
        {
            var agent = AgentLookingForGroup.Instance();
            return agent != null && PendingManualEdit is { } edit && edit.Character == CurrentCharacter &&
                   IsOwnedListing(&agent->LastViewedListing, edit.Character, edit.ListingId);
        }
    }
    public void TraceManualEdit(string message) => log.Information("独立续期过渡核对 {Reason}", message);
    public bool AwaitingRequestedDetail =>
        (stage == Stage.ReceiptBoard && boardId != 0) ||
        (stage == Stage.ReceiptDetail && receiptRefresh.HasQueried);
    private DialogResponse responseSent;
    private long responseTime;
    private bool submittedCrossWorldHunt;
    private bool loggedDialogWait;
    private HuntRenewal? huntRenewal;
    private bool PendingConfirmation => RecruitmentConfirmation.Pending(stage, Submitted, submittedCrossWorldHunt,
        responseSent != DialogResponse.Wait);
    private ulong receiptId;
    private ulong receiptCharacter;
    private uint receiptSeconds;
    private long receiptTimestamp;
    private RecruitmentReceiptRefresh receiptRefresh;
    private long lastDetailQuery;
    private (ulong Listing, uint Seconds) beforeManualQuery;
    private int manualTimerRetries;
    private uint previousSeconds;
    private ulong observedListingId;
    private sealed record DraftRefresh(ulong Character, ushort Board, long Deadline, bool OpenSent, RecruitmentPreset? Preset,
        int? PendingItemLevel = null);
    private DraftRefresh? draftRefresh;
    public bool Submitted { get; private set; }
    public string Detail { get; private set; } = "";
    public ulong ObservedReconcileListingId => observedListingId;
    public bool PreventSlotLocks { get; set; }
    public ulong CurrentCharacter => client.IsLoggedIn && player.IsLoaded ? player.ContentId : 0;
    public string CurrentCharacterName => client.IsLoggedIn && player.IsLoaded ? player.CharacterName : "";
    public bool HasRecruitment => condition[ConditionFlag.UsingPartyFinder];
    internal bool RefreshingDraft => draftRefresh is not null;

    internal ushort DraftEditorId
    {
        get
        {
            var editor = gui.GetAddonByName<AddonLookingForGroupCondition>("LookingForGroupCondition");
            return Ready((AtkUnitBase*)editor) ? editor->Id : (ushort)0;
        }
    }

    internal bool PrepareNativeDraft(ushort expectedEditor, RecruitmentPreset? preset, out string status)
    {
        var agent = AgentLookingForGroup.Instance();
        var board = gui.GetAddonByName<AddonLookingForGroup>("LookingForGroup");
        var editor = gui.GetAddonByName<AddonLookingForGroupCondition>("LookingForGroupCondition");
        var state = Read();
        if (expectedEditor == 0 || agent == null || !state.CanOperate || state.Recruiting || FindDialog(out _) != null ||
            !Ready((AtkUnitBase*)editor) || editor->Id != expectedEditor || ((AtkUnitBase*)editor)->NumBlockingAddons != 0 ||
            !HasStartLabel(editor->RecruitMembersButton) ||
            !Ready((AtkUnitBase*)board) || (!HasStartLabel(board->RecruitMembersButton) &&
                !HasLabel(board->RecruitMembersButton, "招募队员")))
        {
            status = "请打开尚未发布的原生招募编辑窗再试。";
            return false;
        }

        int? pendingItemLevel = null;
        if (preset?.NativeTemplate is { } template)
        {
            if (!TryApplyTemplate(expectedEditor, template, out status))
                return false;
        }
        else if (preset is not null)
        {
            if (!TryApplyCapturedPreset(preset, agent, editor, out pendingItemLevel, out status))
                return false;
        }
        else if (!ApplyPresetSlots(true, agent, editor))
        {
            status = "锁位需要单队八人招募，且最后一格空闲。";
            return false;
        }

        draftRefresh = new(state.Character, board->Id, Environment.TickCount64 + 4000, false, preset, pendingItemLevel);
        editor->Close(true);
        status = "正在刷新原生招募草稿…";
        return true;
    }

    internal string? ContinueDraftRefresh(long tick)
    {
        if (draftRefresh is not { } refresh)
            return null;
        var board = gui.GetAddonByName<AddonLookingForGroup>("LookingForGroup");
        if (tick >= refresh.Deadline || CurrentCharacter != refresh.Character || HasRecruitment || FindDialog(out _) != null ||
            !Visible((AtkUnitBase*)board) || board->Id != refresh.Board)
        {
            draftRefresh = null;
            return "游戏编辑窗口已变更，请重新打开后核对草稿。";
        }

        var editor = gui.GetAddonByName<AddonLookingForGroupCondition>("LookingForGroupCondition");
        if (refresh.OpenSent)
        {
            if (!Ready((AtkUnitBase*)editor) || ((AtkUnitBase*)editor)->NumBlockingAddons != 0)
                return null;
            draftRefresh = null;
            if (!HasStartLabel(editor->RecruitMembersButton))
                return "招募编辑窗口已经切换，请重新打开后核对草稿。";
            var agent = AgentLookingForGroup.Instance();
            if (refresh.PendingItemLevel is { } deferredLevel && agent != null)
                ApplyItemLevel(agent, editor, deferredLevel);
            if (refresh.Preset is null && (agent == null || !MatchesPresetSlots(true,
                agent->StoredRecruitmentInfo.NumberOfGroups, agent->StoredRecruitmentInfo.NumberOfSlotsInMainParty,
                agent->StoredRecruitmentInfo.SlotFlags, agent->StoredRecruitmentInfo.MemberContentIds)))
                return "游戏重开时改写了招募职能，请核对最后一格。";
            if (refresh.Preset is { } preset && !MatchesRefreshedPreset(preset, agent, editor))
                return "游戏重开时改写了部分设置，请核对草稿后再提交。";
            return "草稿已载入，可在游戏内核对后开始招募。";
        }
        if (Visible((AtkUnitBase*)editor))
            return null;
        if (OpenEditor(board))
            draftRefresh = refresh with { OpenSent = true };
        return null;
    }

    private bool MatchesRefreshedPreset(RecruitmentPreset preset, AgentLookingForGroup* agent,
        AddonLookingForGroupCondition* editor)
    {
        if (preset.NativeTemplate is not { } expected)
            return MatchesCapturedPreset(preset, agent, editor);
        return TryCaptureTemplate(editor->Id, out var actual, out _) && actual is not null &&
            MatchesRefreshedTemplate(actual, expected, agent);
    }

    private static bool MatchesRefreshedTemplate(NativeRecruitmentTemplate actual, NativeRecruitmentTemplate expected,
        AgentLookingForGroup* agent)
    {
        if (actual.Scope != expected.Scope || actual.Category != expected.Category || actual.Mode != expected.Mode ||
            actual.DutyId != expected.DutyId || actual.MinimumItemLevel != expected.MinimumItemLevel ||
            actual.Objective != expected.Objective || actual.CompletionStatus != expected.CompletionStatus ||
            actual.DutyFinderSettings != expected.DutyFinderSettings || actual.LootRule != expected.LootRule ||
            actual.BeginnersWelcome != expected.BeginnersWelcome || actual.OnePlayerPerJob != expected.OnePlayerPerJob ||
            actual.EveryoneForVacancies != expected.EveryoneForVacancies || actual.UnselectClasses != expected.UnselectClasses ||
            !actual.CommentBytes.AsSpan().SequenceEqual(expected.CommentBytes))
            return false;
        if (expected.SlotMasks.Length == 0)
            return true;
        if (agent == null || actual.SlotMasks.Length != expected.SlotMasks.Length)
            return false;
        var members = agent->StoredRecruitmentInfo.MemberContentIds;
        if (members.Length < actual.SlotMasks.Length)
            return false;
        for (var index = 1; index < actual.SlotMasks.Length; index++)
        {
            if (members[index] == 0 && actual.SlotMasks[index] != expected.SlotMasks[index])
                return false;
        }
        return true;
    }

    public RecruitmentState Read()
    {
        var character = CurrentCharacter;
        if (character == 0)
            return default;
        var agent = AgentLookingForGroup.Instance();
        var waitReason = GetWaitReason();
        if (waitReason is null && (agent == null || player.CurrentWorld.RowId == 0 || client.TerritoryType == 0))
            waitReason = "游戏数据同步中";
        var recruiting = HasRecruitment;
        if (receiptCharacter != character || (!recruiting && waitReason is null && !Submitted && PendingManualEdit == null))
            receiptId = 0;
        uint? remaining = receiptId == 0 ? null : (uint)Math.Max(0, receiptSeconds - Math.Floor(Stopwatch.GetElapsedTime(receiptTimestamp).TotalSeconds));
        return new(character, recruiting ? receiptId : 0, recruiting, waitReason is null, remaining, waitReason,
            recruiting && agent != null ? agent->OwnListingId : 0);
    }

    public void UpdateReceiptTimer(ulong character, ulong listingId, uint? seconds)
    {
        if (listingId == 0 || receiptId != listingId || receiptCharacter != character || Submitted)
            return;
        if (seconds is > 0 and <= 3600)
            RememberReceipt(listingId, character, seconds.Value);
        else
            receiptId = 0;
    }

    private string? GetWaitReason()
    {
        if (condition[ConditionFlag.LoggingOut])
            return "正在登出";
        if (condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
            return "正在切换区域";
        if (condition[ConditionFlag.InCombat])
            return "战斗中";
        if (condition[ConditionFlag.BoundByDuty] || condition[ConditionFlag.BoundByDuty56] || condition[ConditionFlag.BoundByDuty95])
            return "副本中";
        if (condition[ConditionFlag.OccupiedInCutSceneEvent] ||
            (condition[ConditionFlag.OccupiedInEvent] && (!submittedCrossWorldHunt || FindDialog(out _) == null)))
            return "剧情或对话中";
        return null;
    }

    public Progress Advance(ActionKind action, Plan plan, ulong character, ulong listingId, bool maySubmit)
    {
        if (stage == Stage.Initial && (action is ActionKind.Publish or ActionKind.Preview or ActionKind.Renew or ActionKind.Repair) &&
            commentLayout.Validate(plan.Comment) is { } commentError)
            return Block(commentError);

        var agent = AgentLookingForGroup.Instance();
        if (agent == null)
            return Wait("等待招募服务。");

        var editor = gui.GetAddonByName<AddonLookingForGroupCondition>("LookingForGroupCondition");
        var board = gui.GetAddonByName<AddonLookingForGroup>("LookingForGroup");
        var detail = gui.GetAddonByName<AddonLookingForGroupDetail>("LookingForGroupDetail");
        var dialog = FindDialog(out var multipleDialogs);
        if (action == ActionKind.Repair && (character != CurrentCharacter || (!Submitted && !maySubmit) ||
            (PendingConfirmation && dialog != null && maySubmit &&
             (receiptId != listingId || !IsOwnedListing(&agent->LastViewedListing, character, listingId)))))
            return Block("当前班次或招募已变更，已取消更改设置。");
        if (PendingConfirmation && Visible((AtkUnitBase*)editor) && editor->Id != editorId)
        {
            leaveEditorOpen = true;
            return Block("招募编辑窗口已更换，已停止自动确认。");
        }
        // Check before the recruitment flag. Updating a cross-world listing can
        // temporarily withdraw it while the game waits for the player's answer.
        if (Submitted && dialog != null)
            return HandleConfirmation(action, character, dialog, multipleDialogs, maySubmit);
        if (responseSent == DialogResponse.Cancel)
        {
            Submitted = false;
            return Block("本次招募已停用或时段已结束，跨服确认窗口已关闭。");
        }
        if (stage == Stage.Result)
            return ReadResult(action, editor);
        if (action is ActionKind.Reconcile or ActionKind.ReadManual)
        {
            if (character != CurrentCharacter || (action == ActionKind.ReadManual && !maySubmit))
                return Block("招募设置已变更，已取消核对。");
            if (!HasRecruitment)
            {
                receiptId = 0;
                return action == ActionKind.ReadManual ? Block("当前没有可续期的招募。") : Progress.Done;
            }
            if (Visible((AtkUnitBase*)editor))
                return Wait("请先关闭游戏的招募编辑窗口，以便核对当前招募。");
            if (stage == Stage.Initial)
                stage = Stage.ReceiptBoard;
            return ReadReceipt(action, plan, agent, board, detail, dialog, character, listingId, maySubmit);
        }
        if (stage is Stage.ReceiptBoard or Stage.ReceiptDetail)
            return ReadReceipt(action, plan, agent, board, detail, dialog, character, listingId, maySubmit);

        var editingManual = action == ActionKind.RenewManual && PendingManualEdit is { } edit &&
                            edit.Character == character && edit.ListingId == listingId && character == CurrentCharacter &&
                            receiptCharacter == character && maySubmit;
        if ((!editingManual && condition[ConditionFlag.UsingPartyFinder] != (listingId != 0)) ||
            (listingId != 0 && receiptId != listingId))
            return Block("当前招募已经变化，操作已取消。");
        if (editingManual)
        {
            if (!MatchesManualDetail(agent, manualDraft!) || (editorId != 0 &&
                (!Visible((AtkUnitBase*)editor) || editor->Id != editorId)))
            {
                leaveEditorOpen = true;
                return Block("独立续期时招募或编辑窗口已经切换。");
            }
            if (Ready((AtkUnitBase*)editor) && HasLabel(editor->RecruitMembersButton, "更新招募内容"))
                editorId = editor->Id;
        }
        if (dialog != null)
            return action == ActionKind.Preview ? Block("有游戏确认窗口尚未关闭。关闭后再预填。") : Wait("等待当前确认窗口关闭。");
        if (Visible((AtkUnitBase*)editor) && ((AtkUnitBase*)editor)->NumBlockingAddons != 0)
            return Wait("等待当前招募的子窗口关闭。");

        switch (stage)
        {
            case Stage.Initial:
                if (Visible((AtkUnitBase*)editor) && action is ActionKind.Preview or ActionKind.Publish)
                {
                    if (!Ready((AtkUnitBase*)editor) || !HasStartLabel(editor->RecruitMembersButton))
                        return Wait("等待当前招募编辑窗口可以提交。");
                    if (CanCheckDraft(editor) && MatchesDraft(plan, agent, editor))
                    {
                        leaveEditorOpen = true;
                        return action == ActionKind.Preview ? Progress.Done : DispatchEditor(action, plan, agent, editor);
                    }
                    if (action == ActionKind.Publish)
                        return Block("当前游戏编辑窗有另一份招募草稿，请先完成或关闭该草稿。");
                    // A failed preview must not dismiss an editor the player already had open.
                    editorId = editor->Id;
                    leaveEditorOpen = true;
                    stage = Stage.Editor;
                    return Wait("正在预填已打开的招募编辑窗口。");
                }
                if ((action is ActionKind.Stop or ActionKind.StopMismatched or ActionKind.Renew or ActionKind.RenewManual or ActionKind.Repair) &&
                    character == CurrentCharacter && IsOwnedListing(&agent->LastViewedListing, character, listingId))
                {
                    if ((action is ActionKind.Stop or ActionKind.StopMismatched) && Ready((AtkUnitBase*)editor) &&
                        HasLabel(editor->RecruitMembersButton, "更新招募内容") &&
                        Click((AtkUnitBase*)editor, editor->CancelButton, "取消"))
                        return Wait("正在关闭这条招募的编辑窗口，准备结束招募。");
                    if (Ready((AtkUnitBase*)detail) && HasLabel(detail->SendTellButton, "结束") && !Visible((AtkUnitBase*)editor))
                    {
                        if (action is not (ActionKind.Stop or ActionKind.StopMismatched))
                            existingDetailId = detail->Id;
                        stage = Stage.Detail;
                        return Wait("正在核对当前打开的招募详情。");
                    }
                }
                if (Visible((AtkUnitBase*)editor) || Visible((AtkUnitBase*)detail))
                    return action == ActionKind.Preview ? Block("请先关闭正在查看的招募详情，再预填。") : Wait("等待已打开的招募编辑或详情窗口关闭。");
                OpenBoard(agent, board);
                stage = Stage.Board;
                return Wait("正在打开队员招募。");

            case Stage.Board:
            case Stage.Reopen:
                if (receiptRefresh.AwaitingClose(Visible((AtkUnitBase*)detail)))
                    return Wait("等待旧招募详情关闭，再向游戏查询。");
                if ((stage == Stage.Reopen || (listingId != 0 && boardId == 0)) && !Visible((AtkUnitBase*)editor))
                    OpenBoard(agent, board);
                if (!Ready((AtkUnitBase*)board) || Visible((AtkUnitBase*)editor))
                    return Wait("等待队员招募窗口就绪。");
                if (boardId == ushort.MaxValue)
                    boardId = board->Id;
                if (listingId != 0)
                {
                    if (lastDetailQuery != 0 && Stopwatch.GetElapsedTime(lastDetailQuery) < TimeSpan.FromSeconds(1.5))
                        return Wait("等待服务器刷新招募详情。");
                    if (action == ActionKind.RenewManual)
                        beforeManualQuery = (agent->LastViewedListing.ListingId, agent->LastViewedListing.TimeLeft);
                    if (!Click((AtkUnitBase*)board, board->RecruitMembersButton, "确认招募内容"))
                        return Wait("等待游戏启用「确认招募内容」。");
                    lastDetailQuery = Stopwatch.GetTimestamp();
                    stage = Stage.Detail;
                    return Wait("等待自己的招募详情。");
                }
                if (!OpenEditor(board))
                    return Wait("等待游戏启用「开始招募队员」。");
                stage = stage == Stage.Board ? Stage.Editor : Stage.ConfirmDraft;
                return Wait("等待招募编辑窗口就绪。");

            case Stage.Detail:
                if (!Ready((AtkUnitBase*)detail))
                    return Wait("等待自己的招募详情。");
                var ownListing = &agent->LastViewedListing;
                if (character != CurrentCharacter || !IsOwnedListing(ownListing, character, listingId) ||
                    !HasLabel(detail->SendTellButton, "结束"))
                {
                    receiptId = 0;
                    return Block("详情里的招募编号或招募者不匹配。");
                }
                detailId = detail->Id;
                if (action is ActionKind.Stop or ActionKind.StopMismatched)
                {
                    if (!Click((AtkUnitBase*)detail, detail->SendTellButton, "结束"))
                        return Wait("等待游戏启用招募详情中的「结束」。");
                    Submitted = true;
                    stage = Stage.Result;
                    return Wait("等待游戏结束招募。");
                }
                previousSeconds = ownListing->TimeLeft;
                if (action == ActionKind.RenewManual && existingDetailId == 0 &&
                    CheckManualTimer(detail, ownListing, lastDetailQuery != 0 ? lastDetailQuery : receiptRefresh.LastQuery)
                        is { } timerStatus)
                    return timerStatus;
                // A detail left open by the player can still contain its original countdown.
                var staleDetail = existingDetailId != 0 && lastDetailQuery == 0 &&
                                  (action is ActionKind.Renew or ActionKind.RenewManual ||
                                   Stopwatch.GetElapsedTime(receiptTimestamp) >= TimeSpan.FromSeconds(1.5));
                if (previousSeconds is 0 or > 3600 || staleDetail)
                {
                    if (!Click((AtkUnitBase*)detail, detail->BackButton, "返回"))
                        return Wait("等待返回招募板以刷新倒计时。");
                    detailId = 0;
                    receiptRefresh.RecordClose();
                    stage = Stage.Board;
                    return Wait("重新读取游戏招募倒计时。");
                }
                if (existingDetailId != 0)
                    existingDetailId = detailId;
                var differences = action == ActionKind.RenewManual ? ListingDifference.None : CompareListing(plan, ownListing);
                var matchesPlan = differences == ListingDifference.None;
                if (action == ActionKind.Renew && !matchesPlan)
                    return Mismatch(ownListing, character, plan, differences);
                if (action == ActionKind.Repair ? matchesPlan : previousSeconds > plan.RenewWhenRemainingMinutes * 60)
                {
                    RememberReceipt(listingId, character, previousSeconds);
                    return Progress.Done;
                }
                if (action == ActionKind.RenewManual && !CheckNativeComment(CStr(ownListing->Comment), out var manualError))
                    return SkipManualRenewal(manualError);
                // The client may withdraw the listing and clear LastViewedListing as soon as we click.
                // Never retain a native pointer across that event.
                ManualDraft? draft = null;
                if (action == ActionKind.RenewManual)
                {
                    if (!maySubmit || Visible((AtkUnitBase*)editor))
                        return Block("当前已有编辑窗口或续期已停用。");
                    draft = new(new(character, listingId, agent->OwnListingId, DateTimeOffset.UtcNow, previousSeconds),
                        ownListing->Category, ownListing->DutyId, ownListing->AvgItemLv, ownListing->JoinConditionFlags,
                        CStr(ownListing->Comment).ToArray());
                }
                if (!Click((AtkUnitBase*)detail, detail->JoinPartyButton, "更改"))
                    return Wait("等待游戏启用招募详情中的「更改」。");
                manualDraft = draft;
                openedRenewalEditor = true;
                stage = Stage.Editor;
                log.Information("已打开招募编辑窗，原因 {Reason}，游戏详情剩余 {Seconds} 秒。",
                    action == ActionKind.RenewManual ? "独立续期" : action == ActionKind.Renew ? "班次续期" : "更改班次设置",
                    previousSeconds);
                return Wait(action == ActionKind.Repair ? "正在打开当前招募以更改设置。" : "正在打开已有招募的编辑窗口。");

            case Stage.Editor:
                if (!Ready((AtkUnitBase*)editor))
                    return Wait("等待招募编辑窗口就绪。");
                if (editorId != 0 && editorId != editor->Id)
                    return Block("招募编辑窗口已经切换，已取消本次操作。");
                if (action is ActionKind.Publish or ActionKind.Preview && !HasStartLabel(editor->RecruitMembersButton))
                    return Wait("等待游戏显示新招募草稿。");
                if (action == ActionKind.RenewManual)
                {
                    if (!editingManual || manualDraft is not { } original)
                        return Block("独立续期已取消，未更新招募。");
                    if (!HasLabel(editor->RecruitMembersButton, "更新招募内容"))
                        return Wait("等待游戏显示「更新招募内容」。");
                    var remainingSeconds = agent->LastViewedListing.TimeLeft;
                    if (IsOwnedListing(&agent->LastViewedListing, character, listingId) &&
                        remainingSeconds is > 0 and <= 3600 && remainingSeconds > plan.RenewWhenRemainingMinutes * 60)
                    {
                        RememberReceipt(listingId, character, remainingSeconds);
                        Detail = $"本人详情已刷新，剩余 {remainingSeconds} 秒，取消重复续期。";
                        return Progress.Done;
                    }
                    var mismatch = ManualEditorMismatch(agent, editor, original);
                    if (mismatch != null && DateTimeOffset.UtcNow - original.Edit.OpenedAt < TimeSpan.FromSeconds(1.5))
                        return Wait($"等待招募编辑窗口同步{mismatch}。");
                    mismatch ??= PrepareManualEditor(agent, editor, original);
                    if (mismatch != null || !MatchesManualDetail(agent, original))
                    {
                        leaveEditorOpen = true;
                        return Block($"编辑窗口的{mismatch ?? "招募身份"}与本人详情不一致，未提交独立续期。");
                    }
                    var crossWorldHunt = original.Category == NativeCategory(RecruitmentCategory.Hunt) &&
                                         (original.Flags & AgentLookingForGroup.JoinCondition.DataCenter) != 0;
                    UnlockVacancies(agent);
                    return SubmitEditor(editor, renew: true, crossWorldHunt, crossWorldHunt
                        ? new(character, listingId, original.Duty, original.ItemLevel, (uint)original.Flags,
                            original.Comment, original.Edit.Seconds) : null);
                }
                if (action == ActionKind.Renew &&
                    (character != CurrentCharacter || !IsOwnedListing(&agent->LastViewedListing, character, listingId) ||
                     !HasLabel(editor->RecruitMembersButton, "更新招募内容")))
                    return Block("游戏编辑窗口与当前招募不一致，已取消续期。");
                if (action == ActionKind.Renew)
                {
                    // The countdown may have changed while the native editor was opening.
                    editorId = editor->Id;
                    var remaining = agent->LastViewedListing.TimeLeft;
                    if (remaining is 0 or > 3600)
                        return Block("招募倒计时暂不可用，已取消本次续期。");
                    if (remaining > plan.RenewWhenRemainingMinutes * 60)
                    {
                        RememberReceipt(listingId, character, remaining);
                        return Progress.Done;
                    }
                }
                if (action == ActionKind.Repair)
                {
                    if (!IsOwnedListing(&agent->LastViewedListing, character, listingId) ||
                        !HasLabel(editor->RecruitMembersButton, "更新招募内容"))
                        return Block("游戏编辑窗口与当前招募不一致，已取消更改设置。");
                    editorId = editor->Id;
                    if (!ApplyRepairDraft(plan, agent, editor, out var status))
                        return Block(status);
                    stage = Stage.RepairSubmit;
                    return Wait("已填写班次设置，正在核对游戏编辑窗口。");
                }
                editorId = editor->Id;
                if (action == ActionKind.Renew)
                    return DispatchEditor(action, plan, agent, editor, character, listingId);
                if (!ApplyDraft(plan, agent, editor))
                    return Block("当前客户端的招募分类或范围与模板不匹配。");
                if (!ApplyPresetSlots(plan.LockBeastmaster, agent, editor))
                    return Block("锁位驯兽师需要单队八人招募，且最后一格空闲。");
                editor->Close(true);
                editorId = 0;
                stage = Stage.Reopen;
                return Wait("正在重新打开编辑窗口，核对原生草稿。");

            case Stage.ConfirmDraft:
                if (!Ready((AtkUnitBase*)editor))
                    return Wait("等待原生草稿就绪。");
                if (!HasStartLabel(editor->RecruitMembersButton) || (editorId != 0 && editorId != editor->Id))
                    return Block("游戏编辑窗口已经切换，已取消核对。");
                editorId = editor->Id;
                return DispatchEditor(action, plan, agent, editor);

            case Stage.RepairSubmit:
                if (!Ready((AtkUnitBase*)editor))
                    return Wait("等待游戏刷新更改后的招募设置。");
                if (editorId != editor->Id || !HasLabel(editor->RecruitMembersButton, "更新招募内容") ||
                    !IsOwnedListing(&agent->LastViewedListing, character, listingId))
                    return Block("游戏编辑窗口与当前招募不一致，已取消更改设置。");
                return DispatchEditor(action, plan, agent, editor, character, listingId);

            default:
                return Block("未知的招募操作状态。");
        }
    }

    private Progress DispatchEditor(ActionKind action, Plan plan, AgentLookingForGroup* agent,
        AddonLookingForGroupCondition* editor, ulong character = 0, ulong listingId = 0)
    {
        if (!CanCheckDraft(editor))
            return Block("原生招募留言框或范围选项不可用。");

        // 编辑已有招募前先核对范围和分类。可能被客户端清空的留言从本地模板恢复。
        if (action == ActionKind.Renew && agent->StoredRecruitmentInfo.CommentString.Length == 0)
        {
            SetComment(agent, plan.Comment);
            editor->CommentTextInput->SetText(plan.Comment);
        }

        if (plan.MinimumItemLevel is { } minimum && !ApplyItemLevel(agent, editor, minimum))
            return Block("游戏未能应用该招募装等。请检查原生编辑窗口允许的装等范围。");
        var listing = &agent->LastViewedListing;
        var reservedMember = (action is ActionKind.Renew or ActionKind.Repair) && plan.LockBeastmaster is true &&
                             IsOwnedListing(listing, character, listingId)
            ? GetReservedBeastmasterMember(listing)
            : 0;
        if (!ApplyPresetSlots(plan.LockBeastmaster, agent, editor, reservedMember))
            return Block("锁位驯兽师需要单队八人招募，且最后一格空闲。");
        if (!MatchesDraft(plan, agent, editor, reservedMember))
            return Block("原生招募设置核对失败。请检查是否有其他招募设置正在应用。");
        if (!CheckNativeComment(CStr(agent->StoredRecruitmentInfo.Comment), out var commentError))
            return Block(commentError);
        if (action == ActionKind.Preview)
        {
            leaveEditorOpen = true;
            return Progress.Done;
        }
        UnlockVacancies(agent);
        return SubmitEditor(editor, renew: action is ActionKind.Renew or ActionKind.Repair,
            crossWorldHunt: plan.Scope == RecruitmentScope.CrossWorld && plan.Category == RecruitmentCategory.Hunt,
            action == ActionKind.Renew ? CaptureHunt(listing) : null);
    }

    private void UnlockVacancies(AgentLookingForGroup* agent)
    {
        if (!PreventSlotLocks)
            return;

        var recruitment = &agent->StoredRecruitmentInfo;
        RecruitmentSlotPolicy.UnlockVacancies(recruitment->SlotFlags, recruitment->MemberContentIds,
            recruitment->NumberOfGroups, recruitment->NumberOfSlotsInMainParty, BeastmasterOnly);
    }

    private Progress SkipManualRenewal(string error)
    {
        Detail = $"当前招募已跳过自动续期。{error}";
        return Progress.InvalidComment;
    }

    private static HuntRenewal? CaptureHunt(AgentLookingForGroup.Detailed* listing) =>
        listing != null && listing->Category == NativeCategory(RecruitmentCategory.Hunt) &&
        (listing->JoinConditionFlags & AgentLookingForGroup.JoinCondition.DataCenter) != 0
            ? new(listing->LeaderContentId, listing->ListingId, listing->DutyId, listing->AvgItemLv,
                (uint)listing->JoinConditionFlags, CStr(listing->Comment).ToArray(), listing->TimeLeft)
            : null;

    private Progress SubmitEditor(AddonLookingForGroupCondition* editor, bool renew, bool crossWorldHunt,
        HuntRenewal? original)
    {
        var label = renew ? "更新招募内容" : "开始招募队员";
        var alternate = renew ? null : "开始招募";
        var button = editor->RecruitMembersButton;
        if (button == null || !button->IsEnabled)
            return Wait($"游戏当前未启用「{label}」。请检查招募空位、任务条件和留言。");
        if (!HasLabel(button, label) && (alternate is null || !HasLabel(button, alternate)))
            return Block($"原生提交按钮文字与「{label}」不符。");
        editorId = editor->Id;
        huntRenewal = crossWorldHunt ? original : null;
        if (!Click((AtkUnitBase*)editor, button, label, alternate))
            return Wait($"等待「{label}」按钮就绪。");
        Submitted = true;
        submittedCrossWorldHunt = crossWorldHunt;
        // The query used to decide a renewal cannot also verify its result.
        receiptRefresh = default;
        observedListingId = 0;
        stage = Stage.Result;
        if (crossWorldHunt)
            log.Information("已提交跨服怪物狩猎{Action}，等待游戏确认。", renew ? "更新" : "招募");
        return Wait("等待游戏确认招募。");
    }

    private Progress HandleConfirmation(ActionKind action, ulong character, AddonSelectYesno* dialog,
        bool multipleDialogs, bool maySubmit)
    {
        if (responseSent != DialogResponse.Wait)
        {
            if (Stopwatch.GetElapsedTime(responseTime) < TimeSpan.FromSeconds(2))
                return Wait("已发送跨服招募操作，等待确认窗口关闭。");
            return WaitForPlayer("发送操作后确认窗口仍然可见");
        }
        if (!PendingConfirmation)
            return Wait("等待你处理游戏的确认窗口。");
        if (!Ready((AtkUnitBase*)dialog) || dialog->PromptText == null)
            return Wait("等待跨服招募确认窗口就绪。");
        var response = RecruitmentConfirmation.Decide(action, PendingConfirmation, character != 0 && character == CurrentCharacter,
            multipleDialogs, ReadText(dialog->PromptText), maySubmit);
        if (response == DialogResponse.Wait)
            return WaitForPlayer(multipleDialogs ? "多个确认窗口" : "确认内容与本次操作不符");

        var yes = response == DialogResponse.Confirm;
        var button = yes ? dialog->YesButton : dialog->NoButton;
        if (button == null || !button->IsEnabled || button->OwnerNode == null || !button->OwnerNode->AtkResNode.IsVisible() ||
            button->ButtonTextNode == null)
            return Wait("等待跨服怪物狩猎确认按钮就绪。");
        var label = ReadText(button->ButtonTextNode).Trim();
        if (yes ? label is not ("是" or "确定") : label is not ("否" or "取消"))
            return WaitForPlayer("确认按钮文字不符");

        // SelectYesno uses one integer (0 = yes, 1 = no). Its button need not
        // have a ButtonClick listener registered on the addon itself.
        AtkValue answer = new() { Type = AtkValueType.Int, Int = yes ? 0 : 1 };
        responseSent = response;
        responseTime = Stopwatch.GetTimestamp();
        loggedDialogWait = false;
        var dispatched = dialog->FireCallback(1, &answer, true);
        log.Information("已向跨服怪物狩猎确认框发送「{Response}」，阶段 {Stage}，回调返回 {Result}。", label, stage, dispatched);
        // Any query made before the confirmation referred to the old listing.
        receiptRefresh = default;
        observedListingId = 0;
        stage = Stage.Result;
        return Wait(yes ? "已发送跨服招募确认，等待服务器回执。" : "已发送取消，等待确认窗口关闭。");
    }

    private Progress WaitForPlayer(string reason)
    {
        if (!loggedDialogWait)
        {
            loggedDialogWait = true;
            log.Information("跨服招募等待手动处理，阶段 {Stage}，原因 {Reason}。", stage, reason);
        }
        return Wait($"{reason}，请手动处理。");
    }

    private Progress ReadResult(ActionKind action, AddonLookingForGroupCondition* editor)
    {
        var notice = gui.GetAddonByName<AddonSelectOk>("SelectOk");
        if (Ready((AtkUnitBase*)notice) && notice->PromptText != null)
        {
            var reason = ReadText(notice->PromptText).Trim();
            if (reason.Length > 0)
                return Block($"游戏提示：{reason}");
        }

        var recruiting = condition[ConditionFlag.UsingPartyFinder];
        if (action is ActionKind.Stop or ActionKind.StopMismatched or ActionKind.Reconcile)
        {
            if (recruiting)
                return Wait("等待原招募结束。");
            receiptId = 0;
            return Progress.Done;
        }
        if (recruiting && !Visible((AtkUnitBase*)editor))
        {
            stage = Stage.ReceiptBoard;
            return Wait("正在读取游戏返回的招募编号和剩余时间。");
        }
        return Wait("等待服务器确认招募。");
    }

    private Progress ReadReceipt(ActionKind action, Plan plan, AgentLookingForGroup* agent, AddonLookingForGroup* board,
        AddonLookingForGroupDetail* detail, AddonSelectYesno* dialog, ulong character, ulong expectedListingId, bool maySubmit)
    {
        var reconcile = action == ActionKind.Reconcile;
        var inspect = reconcile || action == ActionKind.ReadManual;
        var manualRenew = action == ActionKind.RenewManual;
        var pinned = action is ActionKind.Renew or ActionKind.RenewManual or ActionKind.Repair ||
                     (inspect && expectedListingId != 0);
        if (dialog != null || !condition[ConditionFlag.UsingPartyFinder])
            return Wait("等待游戏返回招募详情。");
        if (stage == Stage.ReceiptBoard)
        {
            if (receiptRefresh.AwaitingClose(Visible((AtkUnitBase*)detail)))
                return Wait("等待旧招募详情关闭，再向游戏查询。");
            if (Ready((AtkUnitBase*)detail))
            {
                var visibleListing = &agent->LastViewedListing;
                if (visibleListing->ListingId == 0 || visibleListing->LeaderContentId != character ||
                    !HasLabel(detail->SendTellButton, "结束"))
                    return Wait("等待已打开的招募详情关闭。");
                if (Submitted && (action is ActionKind.Renew or ActionKind.RenewManual) && !receiptRefresh.HasQueried)
                    return RefreshReceipt(detail, "正在重新读取续期后的招募和倒计时。");
                if ((observedListingId != 0 && visibleListing->ListingId != observedListingId) ||
                    (pinned && visibleListing->ListingId != expectedListingId))
                    return ChangedReceipt(pinned);
                observedListingId = visibleListing->ListingId;
                if (action == ActionKind.ReadManual && !receiptRefresh.HasQueried)
                {
                    // This may be a snapshot from before the player re-listed. Never date it as fresh.
                    return Wait("等待已打开的招募详情关闭，再核对实际余量。");
                }
                if (!receiptRefresh.HasQueried && (inspect || action == ActionKind.Repair ||
                    ((action is ActionKind.Publish or ActionKind.Renew) && !MatchesListing(plan, visibleListing))))
                {
                    // Re-read the same listing before using a previously opened detail to schedule a renewal.
                    if (inspect)
                        existingDetailId = detail->Id;
                    return RefreshReceipt(detail, "正在重新读取当前招募的设置。");
                }
                if (!inspect || receiptRefresh.HasQueried)
                    detailId = detail->Id;
                stage = Stage.ReceiptDetail;
                return Wait("正在核对招募信息。");
            }
            OpenBoard(agent, board);
            if (!Ready((AtkUnitBase*)board))
                return Wait("等待招募板刷新。");
            if (boardId == ushort.MaxValue)
                boardId = board->Id;
            if (receiptRefresh.HasQueried && Stopwatch.GetElapsedTime(receiptRefresh.LastQuery) < TimeSpan.FromSeconds(1.5))
                return Wait("等待服务器刷新招募详情。");
            if (action is ActionKind.ReadManual or ActionKind.RenewManual)
                beforeManualQuery = (agent->LastViewedListing.ListingId, agent->LastViewedListing.TimeLeft);
            if (!Click((AtkUnitBase*)board, board->RecruitMembersButton, "确认招募内容"))
                return Wait("等待游戏启用「确认招募内容」。");
            receiptRefresh.RecordQuery(Stopwatch.GetTimestamp());
            stage = Stage.ReceiptDetail;
            return Wait("正在核对招募信息。");
        }
        if (!Ready((AtkUnitBase*)detail))
            return Wait("等待服务器返回详情。");

        var listing = &agent->LastViewedListing;
        if (manualRenew && Submitted && receiptRefresh.AwaitingManualReceipt(character, listing->LeaderContentId,
                listing->ListingId, HasLabel(detail->SendTellButton, "结束"), listing->TimeLeft) &&
            Stopwatch.GetElapsedTime(receiptRefresh.LastQuery) < TimeSpan.FromSeconds(1.5))
            return Wait("等待本人续期回执和倒计时加载完成。");
        if (action == ActionKind.ReadManual && AwaitingRequestedDetail &&
            (listing->ListingId == 0 || listing->LeaderContentId == 0 || !HasLabel(detail->SendTellButton, "结束")))
            return Wait("等待本人招募详情加载完成。");
        if (listing->ListingId == 0 || listing->LeaderContentId != character || !HasLabel(detail->SendTellButton, "结束"))
            return Block("游戏未返回当前角色自己的招募详情。");
        if (observedListingId != 0 && listing->ListingId != observedListingId)
            return ChangedReceipt(pinned);
        if ((action == ActionKind.ReadManual || manualRenew) && receiptRefresh.HasQueried &&
            CheckManualTimer(detail, listing, receiptRefresh.LastQuery) is { } timerStatus)
            return timerStatus;
        var renumbered = pinned && listing->ListingId != expectedListingId;
        if (renumbered && huntRenewal?.MatchesReplacement(action, responseSent == DialogResponse.Confirm, receiptRefresh.HasQueried,
                expectedListingId, CaptureHunt(listing)) != true)
            return ChangedReceipt(pinned);
        if (!inspect || receiptRefresh.HasQueried)
            detailId = detail->Id;
        if (existingDetailId != 0)
            existingDetailId = detail->Id;
        // An old countdown can still arrive during propagation. Keep the
        // original ID guard until the server supplies an actual renewal.
        if (huntRenewal == null || responseSent != DialogResponse.Confirm || renumbered)
            observedListingId = listing->ListingId;
        var differences = action == ActionKind.ReadManual || manualRenew ? ListingDifference.None : CompareListing(plan, listing);
        var matchesPlan = differences == ListingDifference.None;
        if (renumbered && !matchesPlan)
            return ChangedReceipt(pinned);
        var seconds = listing->TimeLeft;
        var needsFreshDetail = !receiptRefresh.HasQueried && (!matchesPlan || seconds is 0 or > 3600);
        if (reconcile && !matchesPlan && !needsFreshDetail)
        {
            if (!maySubmit)
                return Block("当前招募设置与班次不同。请暂停后重新启动招募，以重新核对并处理。");
            if (!Click((AtkUnitBase*)detail, detail->SendTellButton, "结束"))
                return Wait("当前招募与班次不同，等待游戏启用「结束」。");
            Submitted = true;
            stage = Stage.Result;
            return Wait("当前招募与班次不同，正在结束旧招募。");
        }
        if (seconds is 0 or > 3600 ||
            (matchesPlan && (action == ActionKind.Renew || manualRenew) && seconds <= previousSeconds + 10) ||
            needsFreshDetail)
            return RefreshReceipt(detail, "重新读取游戏招募详情。");

        if (!matchesPlan)
        {
            // An update can leave the old listing visible until the server distributes the change.
            if ((action is ActionKind.Publish or ActionKind.Renew or ActionKind.Repair) &&
                receiptRefresh.ShouldRecheckMismatch(Submitted))
                return RefreshReceipt(detail, "游戏回执暂未同步，正在复查同一条招募。");
            return Mismatch(listing, character, plan, differences);
        }
        RememberReceipt(listing->ListingId, character, seconds);
        if (Submitted && action is ActionKind.Renew or ActionKind.RenewManual)
            log.Information("已核实招募续期回执，游戏返回剩余 {Seconds} 秒，编号变化 {Renumbered}。", seconds, renumbered);
        if (action == ActionKind.ReadManual && receiptRefresh.HasQueried && maySubmit &&
            seconds <= plan.RenewWhenRemainingMinutes * 60)
        {
            // Reuse our freshly opened detail on the next tick. Stage.Detail
            // verifies owner, ID and countdown again before touching the editor.
            stage = Stage.Detail;
            return Progress.ManualDue;
        }
        // Closing the board alone can leave its detail on screen. Use the native
        // Back action only after verifying the response to our own query.
        if (action is ActionKind.ReadManual or ActionKind.RenewManual && receiptRefresh.HasQueried &&
            existingDetailId == 0 && detailId == detail->Id && detailId != 0)
        {
            var returned = Click((AtkUnitBase*)detail, detail->BackButton, "返回");
            if (returned)
            {
                detailId = 0;
                receiptRefresh = default;
            }
            log.Information("已核对本人招募，剩余 {Seconds} 秒，详情返回 {Returned}。", seconds, returned);
        }
        return Progress.Done;
    }

    private Progress? CheckManualTimer(AddonLookingForGroupDetail* detail, AgentLookingForGroup.Detailed* listing,
        long query)
    {
        if (query == 0 || listing->TimeLeft is 0 or > 3600)
            return null;
        var minutes = detail->TimeRemainingTextNode == null ? 0 :
            RecruitmentReceiptRefresh.VisibleMinutes(ReadText(detail->TimeRemainingTextNode));
        var cached = beforeManualQuery == (listing->ListingId, listing->TimeLeft);
        var conflict = RecruitmentReceiptRefresh.ConflictingTimer(minutes, listing->TimeLeft);
        var elapsed = Stopwatch.GetElapsedTime(query);
        if ((cached || minutes == 0 || conflict) && elapsed < TimeSpan.FromMilliseconds(800))
            return Wait("等待本人招募倒计时同步。");
        log.Information("本人招募倒计时核对，详情 {Seconds} 秒，窗口 {Minutes} 分，和查询前相同 {Cached}，耗时 {Ms} ms。",
            listing->TimeLeft, minutes, cached, (int)elapsed.TotalMilliseconds);
        if (!conflict && !cached)
        {
            manualTimerRetries = 0;
            return null;
        }
        // Both native fields and the displayed minutes may still be the previous
        // frame. Do not date that snapshot as a fresh query or submit against it.
        if (manualTimerRetries >= 2)
        {
            detailId = detail->Id;
            return Block("本人招募倒计时仍未同步，已暂停本次操作，稍后重新核对。");
        }
        var beforeEdit = stage == Stage.Detail;
        var result = RefreshReceipt(detail, "招募倒计时尚未刷新，重新核对本人招募。");
        if (stage == Stage.ReceiptBoard)
        {
            manualTimerRetries++;
            if (beforeEdit)
            {
                lastDetailQuery = query;
                stage = Stage.Board;
            }
        }
        return result;
    }

    private Progress RefreshReceipt(AddonLookingForGroupDetail* detail, string status)
    {
        if (!Click((AtkUnitBase*)detail, detail->BackButton, "返回"))
            return Wait("等待游戏启用详情中的「返回」。");
        detailId = 0;
        receiptRefresh.RecordClose();
        stage = Stage.ReceiptBoard;
        return Wait(status);
    }

    private Progress Mismatch(AgentLookingForGroup.Detailed* listing, ulong character, Plan plan, ListingDifference differences)
    {
        RememberReceipt(listing->ListingId, character, listing->TimeLeft);
        var fields = new List<string>();
        if (differences.HasFlag(ListingDifference.Category))
            fields.Add("招募分类");
        if (differences.HasFlag(ListingDifference.Comment))
            fields.Add("招募留言");
        if (differences.HasFlag(ListingDifference.Scope))
            fields.Add("招募范围");
        if (differences.HasFlag(ListingDifference.Privacy))
            fields.Add("密码限制");
        if (differences.HasFlag(ListingDifference.ItemLevel))
            fields.Add($"平均品级（班次 {plan.MinimumItemLevel}，游戏 {listing->AvgItemLv}）");
        if (differences.HasFlag(ListingDifference.Slots))
            fields.Add("驯兽师锁位或其他职能槽位");
        Detail = $"游戏回执与班次不一致（{string.Join("、", fields)}）。";
        return Progress.SettingsMismatch;
    }

    private Progress ChangedReceipt(bool pinned)
    {
        detailId = 0;
        if (pinned)
            receiptId = 0;
        return Block("当前招募在核对时已变更。");
    }

    private static bool IsOwnedListing(AgentLookingForGroup.Detailed* listing, ulong character, ulong listingId) =>
        listingId != 0 && listing->ListingId == listingId && listing->LeaderContentId == character;

    private void RememberReceipt(ulong listingId, ulong character, uint seconds)
    {
        receiptId = listingId;
        receiptCharacter = character;
        receiptSeconds = seconds;
        receiptTimestamp = Stopwatch.GetTimestamp();
    }

    private void OpenBoard(AgentLookingForGroup* agent, AddonLookingForGroup* board)
    {
        if (boardId != ushort.MaxValue && !Visible((AtkUnitBase*)board))
        {
            agent->Show();
            boardId = ushort.MaxValue;
        }
    }

    public void Reset()
    {
        if (PendingManualEdit != null)
            log.Information("独立续期在提交前停止，编辑窗 {Editor}，最后状态 {Status}", editorId, Detail);
        if (AwaitingRequestedDetail && detailId == 0)
            log.Information("招募详情尚未完成核对，最后状态 {Status}。", Detail);
        var canCloseBoard = !leaveEditorOpen && FindDialog(out _) == null &&
            !Visible((AtkUnitBase*)gui.GetAddonByName<AddonSelectOk>("SelectOk"));
        if (!leaveEditorOpen && (!Submitted || (openedRenewalEditor && canCloseBoard)))
            CloseOwned("LookingForGroupCondition", editorId);
        if (detailId != existingDetailId)
            CloseOwned("LookingForGroupDetail", detailId);
        // Closing a parent board also dismisses a detail that was open before our refresh.
        if (canCloseBoard && (existingDetailId == 0 ||
            !Visible((AtkUnitBase*)gui.GetAddonByName<AddonLookingForGroupDetail>("LookingForGroupDetail"))))
            CloseOwned("LookingForGroup", boardId);
        editorId = detailId = existingDetailId = boardId = 0;
        leaveEditorOpen = openedRenewalEditor = submittedCrossWorldHunt = loggedDialogWait = Submitted = false;
        responseSent = DialogResponse.Wait;
        responseTime = 0;
        previousSeconds = 0;
        manualDraft = null;
        huntRenewal = null;
        receiptRefresh = default;
        lastDetailQuery = 0;
        beforeManualQuery = default;
        manualTimerRetries = 0;
        observedListingId = 0;
        stage = Stage.Initial;
    }

    private bool ApplyDraft(Plan plan, AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor)
    {
        if (!ApplyCategory(plan.Category, agent, editor))
            return false;
        SetOption(agent, 22, plan.Scope == RecruitmentScope.World ? 0u : 1u);
        SetOption(agent, 21, 0); // Disable private/password recruitment.
        SetComment(agent, plan.Comment);
        return true;
    }

    private static bool ApplyRepairDraft(Plan plan, AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor,
        out string status)
    {
        if (!CanCheckDraft(editor) || editor->FormPrivatePartyCheckbox == null)
        {
            status = "当前招募编辑窗口缺少范围、密码或留言控件。";
            return false;
        }

        var stored = &agent->StoredRecruitmentInfo;
        var scope = editor->LimitToWorldServerCheckbox;
        var password = editor->FormPrivatePartyCheckbox;
        var worldOnly = plan.Scope == RecruitmentScope.World;
        var scopeValue = worldOnly ? 0u : 1u;
        if (stored->SelectedCategory != NativeCategory(plan.Category) && !ApplyCategory(plan.Category, agent, editor))
        {
            status = "游戏不允许更改当前招募的分类。";
            return false;
        }
        if (stored->LimitRecruitingToWorld != scopeValue || scope->IsChecked != worldOnly)
        {
            if (!scope->IsEnabled)
            {
                status = "游戏不允许更改当前招募的范围。";
                return false;
            }
            SetOption(agent, 22, scopeValue);
            if (stored->LimitRecruitingToWorld != scopeValue)
            {
                status = "游戏未接受更改后的招募范围。";
                return false;
            }
            if (scope->IsChecked != worldOnly)
                scope->SetChecked(worldOnly);
        }
        if (stored->Password != 10000 || password->IsChecked)
        {
            if (!password->IsEnabled)
            {
                status = "游戏不允许取消当前招募的密码。";
                return false;
            }
            SetOption(agent, 21, 0);
            if (stored->Password != 10000)
            {
                status = "游戏未取消当前招募的密码。";
                return false;
            }
            if (password->IsChecked)
                password->SetChecked(false);
        }
        if (stored->CommentString != plan.Comment || editor->CommentTextInput->EvaluatedString.ToString() != plan.Comment)
        {
            SetComment(agent, plan.Comment);
            editor->CommentTextInput->SetText(plan.Comment);
        }
        status = "";
        return true;
    }

    private static bool ApplyCategory(RecruitmentCategory category, AgentLookingForGroup* agent,
        AddonLookingForGroupCondition* editor)
    {
        var list = editor->DutyCategoryDropDown == null ? null : editor->DutyCategoryDropDown->List;
        var index = RecruitmentCategories.Index(category);
        if (list == null || index < 0 || index >= list->ListLength)
            return false;

        var nativeCategory = NativeCategory(category);
        if (agent->StoredRecruitmentInfo.SelectedCategory != nativeCategory)
            SetOption(agent, 12, (uint)index);
        return agent->StoredRecruitmentInfo.SelectedCategory == nativeCategory;
    }

    private static bool MatchesDraft(Plan plan, AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor,
        ulong reservedMember = 0) =>
        agent->StoredRecruitmentInfo.SelectedCategory == NativeCategory(plan.Category) &&
        agent->StoredRecruitmentInfo.CommentString == plan.Comment &&
        agent->StoredRecruitmentInfo.LimitRecruitingToWorld == (plan.Scope == RecruitmentScope.World ? 0 : 1) &&
        agent->StoredRecruitmentInfo.Password == 10000 &&
        editor->CommentTextInput->EvaluatedString.ToString() == plan.Comment &&
        editor->LimitToWorldServerCheckbox->IsChecked == (plan.Scope == RecruitmentScope.World) &&
        editor->FormPrivatePartyCheckbox != null && !editor->FormPrivatePartyCheckbox->IsChecked &&
        (plan.MinimumItemLevel is not { } minimum || MatchesItemLevel(agent, editor, minimum)) &&
        MatchesPresetSlots(plan.LockBeastmaster, agent->StoredRecruitmentInfo.NumberOfGroups,
            agent->StoredRecruitmentInfo.NumberOfSlotsInMainParty, agent->StoredRecruitmentInfo.SlotFlags,
            agent->StoredRecruitmentInfo.MemberContentIds, reservedMember);

    [Flags]
    private enum ListingDifference { None = 0, Category = 1, Comment = 2, Scope = 4, Privacy = 8, ItemLevel = 16, Slots = 32 }

    private static bool MatchesListing(Plan plan, AgentLookingForGroup.Detailed* listing) =>
        CompareListing(plan, listing) == ListingDifference.None;

    private static ListingDifference CompareListing(Plan plan, AgentLookingForGroup.Detailed* listing)
    {
        var differences = ListingDifference.None;
        if (listing->Category != NativeCategory(plan.Category))
            differences |= ListingDifference.Category;
        if (listing->CommentString != plan.Comment)
            differences |= ListingDifference.Comment;
        var isCrossWorld = (listing->JoinConditionFlags & AgentLookingForGroup.JoinCondition.DataCenter) != 0;
        if (isCrossWorld != (plan.Scope == RecruitmentScope.CrossWorld))
            differences |= ListingDifference.Scope;
        if ((listing->JoinConditionFlags & AgentLookingForGroup.JoinCondition.Private) != 0)
            differences |= ListingDifference.Privacy;
        if (plan.MinimumItemLevel is { } minimum && listing->AvgItemLv != minimum)
            differences |= ListingDifference.ItemLevel;
        if (!MatchesPresetSlots(plan.LockBeastmaster, listing->NumberOfParties, listing->TotalSlots,
                listing->SlotFlags, listing->MemberContentIds, GetReservedBeastmasterMember(listing)))
            differences |= ListingDifference.Slots;
        return differences;
    }

    private static ulong GetReservedBeastmasterMember(AgentLookingForGroup.Detailed* listing)
    {
        if (listing->NumberOfParties != 1 || listing->TotalSlots != FullPartySlots ||
            listing->SlotFlags.Length < FullPartySlots || listing->MemberContentIds.Length < FullPartySlots)
            return 0;
        var assignedJob = listing->Jobs.Length >= FullPartySlots && listing->Jobs[ReservedSlot] == BeastmasterClassJobId;
        return listing->SlotFlags[ReservedSlot] == BeastmasterOnly || assignedJob ? listing->MemberContentIds[ReservedSlot] : 0;
    }

    private static bool ApplyPresetSlots(bool? lockBeastmaster, AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor,
        ulong reservedMember = 0)
    {
        if (lockBeastmaster is not { } locked)
            return true;

        var recruitment = &agent->StoredRecruitmentInfo;
        if (recruitment->NumberOfGroups != 1 || recruitment->NumberOfSlotsInMainParty != FullPartySlots)
            return !locked;
        var slots = recruitment->SlotFlags;
        var members = recruitment->MemberContentIds;
        if (slots.Length < FullPartySlots || members.Length < FullPartySlots)
            return !locked;

        if (!locked)
        {
            if (members[ReservedSlot] == 0 && slots[ReservedSlot] == BeastmasterOnly)
                slots[ReservedSlot] = AnyJob;
            return true;
        }
        var occupied = members[ReservedSlot] != 0;
        if (occupied && members[ReservedSlot] != reservedMember)
            return false;

        // The native “all open slots accept everyone” option overwrites the custom slot below.
        if (!occupied)
        {
            var allSlots = editor->RemoveRoleRestrictionsCheckBox;
            if (allSlots == null)
                return false;
            if (allSlots->IsChecked)
                SetBooleanOption(agent, 33, false);
            if (members[ReservedSlot] != 0)
                return false;
            slots[ReservedSlot] = BeastmasterOnly;
        }
        for (var slot = 1; slot < ReservedSlot; slot++)
        {
            if (members[slot] == 0)
                slots[slot] = AnyJob;
        }
        return MatchesPresetSlots(locked, recruitment->NumberOfGroups, recruitment->NumberOfSlotsInMainParty, slots, members, reservedMember);
    }

    private static bool MatchesPresetSlots(bool? locked, uint groups, uint count, ReadOnlySpan<ulong> slots,
        ReadOnlySpan<ulong> members, ulong reservedMember = 0)
    {
        if (locked is null)
            return true;
        if (groups != 1 || count != FullPartySlots || slots.Length < FullPartySlots || members.Length < FullPartySlots)
            return locked is false;
        if (locked is false)
            return members[ReservedSlot] != 0 || slots[ReservedSlot] != BeastmasterOnly;
        if (slots[ReservedSlot] != BeastmasterOnly && (reservedMember == 0 || members[ReservedSlot] != reservedMember))
            return false;
        for (var slot = 1; slot < ReservedSlot; slot++)
        {
            if (members[slot] == 0 && slots[slot] != AnyJob)
                return false;
        }
        return true;
    }

    private static bool ApplyItemLevel(AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor, int minimum)
    {
        if (MatchesItemLevel(agent, editor, minimum))
            return true;

        var checkbox = editor->AvgItemLevelCheckbox;
        var input = editor->AvgItemLevelNumericInput;
        if (checkbox == null || input == null || !checkbox->IsEnabled)
            return false;

        var enabled = minimum > 0;
        var lower = input->Data.Min;
        var upper = input->Data.Max;
        if (lower > upper || (enabled && (minimum < lower || minimum > upper)))
            return false;

        checkbox->SetChecked(enabled);
        input->SetEnabledState(enabled);
        if (enabled && input->Value != minimum)
            input->SetValue(minimum);

        AtkValue* values = stackalloc AtkValue[3];
        values[1] = new() { Type = AtkValueType.UInt, UInt = (uint)Math.Clamp(input->Value, lower, upper) };
        values[2] = new() { Type = AtkValueType.Bool, Byte = (byte)(enabled ? 1 : 0) };
        // The native average-item-level event takes both the numeric value and checkbox state.
        SendEditorEvent(agent, 11, values);
        return MatchesItemLevel(agent, editor, minimum);
    }

    private static bool MatchesItemLevel(AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor, int minimum)
    {
        var enabled = minimum > 0;
        var checkbox = editor->AvgItemLevelCheckbox;
        if (checkbox == null || checkbox->IsChecked != enabled || (agent->AvgItemLvEnabled != 0) != enabled)
            return false;
        return !enabled || (agent->AvgItemLv == minimum && editor->AvgItemLevelNumericInput != null &&
                           editor->AvgItemLevelNumericInput->Value == minimum);
    }

    private static bool MatchesManualDetail(AgentLookingForGroup* agent, ManualDraft draft)
    {
        var live = &agent->LastViewedListing;
        var edit = draft.Edit;
        // The agent's short key may roll over on withdrawal. Only the complete owner's
        // detail can override a conflicting key, never the cached receipt alone.
        if (IsOwnedListing(live, edit.Character, edit.ListingId))
            return true;
        return (live->ListingId == 0 || live->ListingId == edit.ListingId) &&
               (live->LeaderContentId == 0 || live->LeaderContentId == edit.Character) &&
               !edit.KeyChanged(agent->OwnListingId);
    }

    // Read-only until the controls have caught up with the newly opened editor.
    private static string? ManualEditorMismatch(AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor,
        ManualDraft listing)
    {
        if (!CanCheckDraft(editor) || editor->FormPrivatePartyCheckbox == null)
            return "控件";
        var isCrossWorld = (listing.Flags & AgentLookingForGroup.JoinCondition.DataCenter) != 0;
        var isPrivate = (listing.Flags & AgentLookingForGroup.JoinCondition.Private) != 0;
        var stored = &agent->StoredRecruitmentInfo;
        if (stored->SelectedCategory != listing.Category)
            return "分类";
        if (stored->SelectedDutyId != listing.Duty)
            return "任务";
        if (stored->LimitRecruitingToWorld != (isCrossWorld ? 1 : 0) || editor->LimitToWorldServerCheckbox->IsChecked == isCrossWorld)
            return "招募范围";
        if ((stored->Password != 10000) != isPrivate || editor->FormPrivatePartyCheckbox->IsChecked != isPrivate)
            return "私人招募设置";
        return null;
    }

    private static string? PrepareManualEditor(AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor,
        ManualDraft listing)
    {
        if ((listing.ItemLevel != 0 || editor->AvgItemLevelCheckbox != null) &&
            !ApplyItemLevel(agent, editor, listing.ItemLevel))
            return "装等";

        // Compare the native bytes so game-specific text payloads can pass through untouched.
        var stored = &agent->StoredRecruitmentInfo;
        ReadOnlySpan<byte> comment = listing.Comment;
        var editorText = editor->CommentTextInput;
        if (MatchesManualComment(comment, stored, editorText))
            return null;

        var storedComment = CStr(stored->Comment);
        var rawComment = CStr(editorText->RawString.AsSpan());
        var displayedComment = CStr(editorText->EvaluatedString.AsSpan());
        var editorEmpty = rawComment.IsEmpty && displayedComment.IsEmpty;
        if (comment.IsEmpty || (!storedComment.IsEmpty && !comment.SequenceEqual(storedComment)) ||
            (!editorEmpty && !comment.SequenceEqual(rawComment) && !comment.SequenceEqual(displayedComment)))
            return "留言";

        // The native editor can open with an empty comment. Restore only that missing copy from the same listing.
        var storedEmpty = storedComment.IsEmpty;
        byte* nativeComment = stackalloc byte[comment.Length + 1];
        var original = new Span<byte>(nativeComment, comment.Length);
        comment.CopyTo(original);
        nativeComment[comment.Length] = 0;
        if (storedEmpty)
            SetComment(agent, nativeComment);
        if (editorEmpty)
            editorText->SetText(nativeComment);
        return MatchesManualComment(original, stored, editorText) ? null : "留言";
    }

    private static bool MatchesManualComment(ReadOnlySpan<byte> comment, AgentLookingForGroup.RecruitmentSub* stored,
        AtkComponentTextInput* editor) => comment.SequenceEqual(CStr(stored->Comment)) &&
        (comment.SequenceEqual(CStr(editor->EvaluatedString.AsSpan())) || comment.SequenceEqual(CStr(editor->RawString.AsSpan())));

    private static ReadOnlySpan<byte> CStr(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return end < 0 ? bytes : bytes[..end];
    }

    private static AgentLookingForGroup.DutyCategory NativeCategory(RecruitmentCategory category)
    {
        var index = RecruitmentCategories.Index(category);
        // Native event case 12 stores 1 << index, except “无”, which is 0.
        return index > 0 ? (AgentLookingForGroup.DutyCategory)(1u << index) : AgentLookingForGroup.DutyCategory.None;
    }

    private static void SetOption(AgentLookingForGroup* agent, int eventCase, uint option)
    {
        AtkValue* values = stackalloc AtkValue[3];
        values[1] = new() { Type = AtkValueType.UInt, UInt = option };
        values[2] = new() { Type = AtkValueType.Int };
        SendEditorEvent(agent, eventCase, values);
    }

    private static void SetBooleanOption(AgentLookingForGroup* agent, int eventCase, bool option)
    {
        AtkValue* values = stackalloc AtkValue[3];
        values[1] = new() { Type = AtkValueType.Bool, Byte = (byte)(option ? 1 : 0) };
        values[2] = new() { Type = AtkValueType.Int };
        SendEditorEvent(agent, eventCase, values);
    }

    private static void SetComment(AgentLookingForGroup* agent, string comment)
    {
        var bytes = Encoding.UTF8.GetBytes(comment + '\0');
        fixed (byte* utf8 = bytes)
            SetComment(agent, utf8);
    }

    private static void SetComment(AgentLookingForGroup* agent, byte* utf8)
    {
        AtkValue* values = stackalloc AtkValue[3];
        values[1] = new() { Type = AtkValueType.String, String = utf8 };
        values[2] = new() { Type = AtkValueType.Int };
        SendEditorEvent(agent, 15, values);
    }

    private static void SendEditorEvent(AgentLookingForGroup* agent, int eventCase, AtkValue* values)
    {
        AtkValue result = default;
        values[0] = new() { Type = AtkValueType.Int, Int = eventCase };
        agent->ReceiveEvent(&result, values, 3, 3);
    }

    private AddonSelectYesno* FindDialog(out bool multiple)
    {
        multiple = false;
        AddonSelectYesno* first = null;
        for (var i = 1; i <= 12; i++)
        {
            var candidate = gui.GetAddonByName<AddonSelectYesno>("SelectYesno", i);
            if (!Visible((AtkUnitBase*)candidate))
                continue;
            if (first != null)
            {
                multiple = true;
                break;
            }
            first = candidate;
        }
        return first;
    }

    private void CloseOwned(string name, ushort id)
    {
        if (id is 0 or ushort.MaxValue)
            return;
        var addon = gui.GetAddonByName<AtkUnitBase>(name);
        if (Ready(addon) && addon->Id == id)
            addon->Close(true);
    }

    private static bool Click(AtkUnitBase* addon, AtkComponentButton* button, string label, string? alternate = null)
    {
        if (!Ready(addon) || button == null || !button->IsEnabled || button->OwnerNode == null ||
            button->AtkResNode == null || !button->AtkResNode->IsVisible() || button->ButtonTextNode == null)
            return false;
        var actual = ReadText(button->ButtonTextNode).Trim();
        if (actual != label && actual != alternate)
            return false;

        var registered = button->OwnerNode->AtkResNode.AtkEventManager.Event;
        for (var i = 0; registered != null && i < 16; i++, registered = registered->NextEvent)
        {
            if (registered->State.EventType != AtkEventType.ButtonClick || registered->Listener != &addon->AtkEventListener)
                continue;
            // CN's ReceiveEvent reads both event buffers. Use the registered callback ID with a fresh button event.
            const int bufferSize = 0x40;
            byte* eventBuffer = stackalloc byte[bufferSize];
            byte* inputBuffer = stackalloc byte[bufferSize];
            new Span<byte>(eventBuffer, bufferSize).Clear();
            new Span<byte>(inputBuffer, bufferSize).Clear();
            var click = (AtkEvent*)eventBuffer;
            click->Node = &button->OwnerNode->AtkResNode;
            click->Target = (AtkEventTarget*)click->Node;
            click->Listener = &addon->AtkEventListener;
            click->Param = registered->Param;
            click->State.EventType = AtkEventType.ButtonClick;
            addon->ReceiveEvent(AtkEventType.ButtonClick, (int)registered->Param, click, (AtkEventData*)inputBuffer);
            return true;
        }
        return false;
    }

    private static bool HasLabel(AtkComponentButton* button, string label) =>
        button != null && button->ButtonTextNode != null && ReadText(button->ButtonTextNode).Trim() == label;

    private static bool OpenEditor(AddonLookingForGroup* board) =>
        HasStartLabel(board->RecruitMembersButton)
            ? Click((AtkUnitBase*)board, board->RecruitMembersButton, "开始招募队员", "开始招募")
            : Click((AtkUnitBase*)board, board->RecruitMembersButton, "招募队员");

    internal static bool HasStartLabel(AtkComponentButton* button)
    {
        if (button == null || button->ButtonTextNode == null)
            return false;
        var bytes = button->ButtonTextNode->NodeText.AsSpan();
        if (bytes.SequenceEqual("开始招募队员"u8) || bytes.SequenceEqual("开始招募"u8))
            return true;
        if (bytes.SequenceEqual("更新招募内容"u8))
            return false;
        return ReadText(button->ButtonTextNode).Trim() is "开始招募队员" or "开始招募";
    }

    private static bool CanCheckDraft(AddonLookingForGroupCondition* editor) =>
        editor->CommentTextInput != null && editor->LimitToWorldServerCheckbox != null;

    private static string ReadText(AtkTextNode* node) => ((ReadOnlySeString)node->NodeText.AsSpan()).ToString();
    private static bool Visible(AtkUnitBase* addon) => addon != null && addon->IsVisible;
    private static bool Ready(AtkUnitBase* addon) => Visible(addon) && addon->IsReady;
    private Progress Wait(string status) { Detail = status; return Progress.Waiting; }
    private Progress Block(string status) { Detail = status; return Progress.Blocked; }
}
