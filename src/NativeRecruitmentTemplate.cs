using System.Numerics;
using System.Text;
using Dalamud.Game.Gui.PartyFinder.Types;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;

namespace PartyFinderScheduleCN;

public sealed record NativeRecruitmentTemplate
{
    public string Comment { get; init; } = "";
    public byte[] CommentBytes { get; init; } = [];
    public RecruitmentCategory Category { get; init; }
    public RecruitmentScope Scope { get; init; }
    public int? MinimumItemLevel { get; init; }
    public bool LockBeastmaster { get; init; }
    public ushort DutyId { get; init; }
    public int? DutyIndex { get; init; }
    public int Mode { get; init; }
    public byte Objective { get; init; }
    public byte CompletionStatus { get; init; }
    public byte DutyFinderSettings { get; init; }
    public byte LootRule { get; init; }
    public bool BeginnersWelcome { get; init; }
    public bool OnePlayerPerJob { get; init; }
    public bool EveryoneForVacancies { get; init; }
    public bool UnselectClasses { get; init; }
    public ulong[] SlotMasks { get; init; } = [];
}

internal sealed unsafe partial class NativeRecruitment
{
    private static readonly ulong KnownJobs = Enum.GetValues<JobFlags>().Aggregate(0UL, (mask, job) => mask | (ulong)job);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal bool TryCapturePreset(ushort editorId, out RecruitmentPreset? preset, out string status)
    {
        preset = null;
        if (!TryGetTemplateEditor(editorId, capture: true, out var agent, out var editor, out status))
            return false;

        var stored = &agent->StoredRecruitmentInfo;
        var categoryIndex = Array.FindIndex(RecruitmentCategories.InGameOrder,
            entry => NativeCategory(entry.Category) == stored->SelectedCategory);
        if (categoryIndex < 0)
        {
            status = "无法识别当前游戏的招募分类。";
            return false;
        }
        if (!TryReadTemplateComment(editor->CommentTextInput, out var comment, out var simplified, out var emptyComment))
        {
            status = emptyComment ? "当前招募留言为空，请先输入留言后再保存到预设。" : "无法读取当前招募留言，请检查留言格式。";
            return false;
        }
        if (!CheckNativeComment(comment, out status))
            return false;

        var scope = editor->LimitToWorldServerCheckbox->IsChecked ? RecruitmentScope.World : RecruitmentScope.CrossWorld;
        var itemLevelCheckbox = editor->AvgItemLevelCheckbox;
        var itemLevelInput = editor->AvgItemLevelNumericInput;
        int? minimum = itemLevelCheckbox == null ? null : !itemLevelCheckbox->IsChecked ? 0 :
            itemLevelInput == null ? agent->AvgItemLv : itemLevelInput->Value;
        if (minimum is < 0 or > Plan.MaxItemLevel)
            minimum = null;

        var slots = stored->SlotFlags;
        var beastmaster = stored->NumberOfGroups == 1 && stored->NumberOfSlotsInMainParty == FullPartySlots &&
            slots.Length >= FullPartySlots && slots[ReservedSlot] == BeastmasterOnly;
        preset = new(Guid.Empty, "", new ReadOnlySeStringSpan(comment).ExtractText(),
            RecruitmentCategories.InGameOrder[categoryIndex].Category, scope, minimum, beastmaster,
            NativeCommentBytes: comment);
        status = simplified ? "已保留可见留言，并简化无法恢复的格式。" : "";
        return true;
    }

    private bool TryApplyCapturedPreset(RecruitmentPreset preset, AgentLookingForGroup* agent,
        AddonLookingForGroupCondition* editor, out int? pendingItemLevel, out string status)
    {
        pendingItemLevel = null;
        if (preset.NativeCommentBytes is not { } comment || !IsSafeTemplateComment(comment) ||
            !Enum.IsDefined(preset.Scope) || preset.MinimumItemLevel is < 0 or > Plan.MaxItemLevel)
        {
            status = "预设留言、范围或平均品级无效。";
            return false;
        }
        if (!CheckNativeComment(comment, out status))
            return false;
        var previousCategory = agent->StoredRecruitmentInfo.SelectedCategory;
        if (!CanCheckDraft(editor) || !ApplyCategory(preset.Category, agent, editor))
        {
            status = "当前游戏招募模式不支持预设的分类。";
            return false;
        }
        var categoryChanged = agent->StoredRecruitmentInfo.SelectedCategory != previousCategory;
        if (preset.MinimumItemLevel is { } minimum && !ApplyItemLevel(agent, editor, minimum))
        {
            if (categoryChanged)
                pendingItemLevel = minimum;
            else
            {
                status = "当前游戏招募无法应用预设的平均品级。";
                return false;
            }
        }
        if (!ApplyPresetSlots(preset.LockBeastmaster, agent, editor))
        {
            status = "锁位需要单队八人招募，且最后一格空闲。";
            return false;
        }

        SetOption(agent, 22, preset.Scope == RecruitmentScope.World ? 0u : 1u);
        SetDraftComment(agent, editor, comment);
        status = "";
        return true;
    }

    private static bool MatchesCapturedPreset(RecruitmentPreset preset, AgentLookingForGroup* agent,
        AddonLookingForGroupCondition* editor)
    {
        if (agent == null || !CanCheckDraft(editor) || preset.NativeCommentBytes is not { } comment)
            return false;
        var stored = &agent->StoredRecruitmentInfo;
        var worldOnly = preset.Scope == RecruitmentScope.World;
        return stored->SelectedCategory == NativeCategory(preset.Category) &&
            stored->LimitRecruitingToWorld == (worldOnly ? 0 : 1) &&
            editor->LimitToWorldServerCheckbox->IsChecked == worldOnly &&
            (preset.MinimumItemLevel is not { } minimum || MatchesItemLevel(agent, editor, minimum)) &&
            MatchesPresetSlots(preset.LockBeastmaster, stored->NumberOfGroups, stored->NumberOfSlotsInMainParty,
                stored->SlotFlags, stored->MemberContentIds) &&
            MatchesManualComment(comment, stored, editor->CommentTextInput);
    }

    internal bool TryCaptureTemplate(ushort editorId, out NativeRecruitmentTemplate? template, out string status)
    {
        template = null;
        if (!TryGetTemplateEditor(editorId, capture: true, out var agent, out var editor, out status))
            return false;

        var stored = &agent->StoredRecruitmentInfo;
        if (editor->FormPrivatePartyCheckbox == null || editor->FormPrivatePartyCheckbox->IsChecked || stored->Password != 10000)
        {
            status = "请先取消密码招募，再保存为预设。";
            return false;
        }

        var categoryIndex = Array.FindIndex(RecruitmentCategories.InGameOrder,
            entry => NativeCategory(entry.Category) == stored->SelectedCategory);
        var mode = SelectedTemplateMode(editor);
        var dutyList = editor->DutyDropDown == null ? null : editor->DutyDropDown->List;
        int? dutyIndex = stored->SelectedDutyId == 0 ? null : dutyList == null ? null : dutyList->SelectedItemIndex;
        if (categoryIndex < 0 || mode < 0 || (stored->SelectedDutyId != 0 && dutyIndex is null or < 0))
        {
            status = "当前招募的类别、任务或模式尚未就绪。";
            return false;
        }

        if (!TryReadTemplateComment(editor->CommentTextInput, out var comment, out var simplified, out var emptyComment))
        {
            status = emptyComment ? "当前招募留言为空，请先输入留言后再保存为预设。" : "这条招募留言含有无法安全保存的游戏链接或格式。";
            return false;
        }
        if (!CheckNativeComment(comment, out status))
            return false;

        var scope = editor->LimitToWorldServerCheckbox->IsChecked ? RecruitmentScope.World : RecruitmentScope.CrossWorld;
        if (stored->LimitRecruitingToWorld != (scope == RecruitmentScope.World ? 0 : 1) ||
            editor->AvgItemLevelCheckbox == null || editor->RemoveRoleRestrictionsCheckBox == null ||
            editor->UnselectClassesCheckbox == null ||
            !MatchesItemLevel(agent, editor, editor->AvgItemLevelCheckbox->IsChecked ? agent->AvgItemLv : 0))
        {
            status = "原生招募设置尚未同步，请等待窗口刷新后再保存。";
            return false;
        }

        ulong[] slotMasks = [];
        var count = stored->NumberOfSlotsInMainParty;
        var slots = stored->SlotFlags;
        var members = stored->MemberContentIds;
        if (stored->NumberOfGroups == 1 && count is >= 2 and <= FullPartySlots && slots.Length >= count && members.Length >= count)
        {
            slotMasks = new ulong[count];
            for (var slot = 1; slot < count; slot++)
                slotMasks[slot] = members[slot] == 0 || slots[slot] == BeastmasterOnly ? slots[slot] : AnyJob;
        }

        var captured = new NativeRecruitmentTemplate
        {
            Comment = new ReadOnlySeStringSpan(comment).ExtractText(),
            CommentBytes = comment,
            Category = RecruitmentCategories.InGameOrder[categoryIndex].Category,
            Scope = scope,
            MinimumItemLevel = editor->AvgItemLevelCheckbox->IsChecked ? agent->AvgItemLv : 0,
            LockBeastmaster = slotMasks.Length == FullPartySlots && slotMasks[ReservedSlot] == BeastmasterOnly,
            DutyId = stored->SelectedDutyId,
            DutyIndex = dutyIndex,
            Mode = mode,
            Objective = (byte)stored->Objective,
            CompletionStatus = (byte)stored->CompletionStatus,
            DutyFinderSettings = (byte)stored->DutyFinderSettingFlags,
            LootRule = (byte)stored->LootRule,
            BeginnersWelcome = stored->BeginnerFriendly != 0,
            OnePlayerPerJob = stored->OnePlayerPerJob != 0,
            EveryoneForVacancies = editor->RemoveRoleRestrictionsCheckBox->IsChecked,
            UnselectClasses = editor->UnselectClassesCheckbox->IsChecked,
            SlotMasks = slotMasks,
        };
        if (!IsValidTemplate(captured))
        {
            status = "当前游戏招募设置含有这个版本无法保存的条件。";
            return false;
        }

        template = captured;
        status = simplified ? "已保留可见留言，并简化无法恢复的格式。" : "";
        return true;
    }

    internal bool TryApplyTemplate(ushort editorId, NativeRecruitmentTemplate template, out string status)
    {
        if (!TryGetTemplateEditor(editorId, capture: false, out var agent, out var editor, out status))
            return false;
        if (!IsValidTemplate(template))
        {
            status = "保存的原生招募设置无效。";
            return false;
        }
        if (!CheckNativeComment(template.CommentBytes, out status))
            return false;

        var stored = &agent->StoredRecruitmentInfo;
        var category = NativeCategory(template.Category);
        if (SelectedTemplateMode(editor) != template.Mode)
            SetOption(agent, 35, (uint)template.Mode);
        if (stored->SelectedCategory != category || (template.DutyId == 0 && stored->SelectedDutyId != 0))
            SetOption(agent, 12, (uint)RecruitmentCategories.Index(template.Category));
        if (stored->SelectedCategory != category)
        {
            status = "当前游戏招募模式不支持预设的分类。";
            return false;
        }
        if (template.DutyIndex is { } dutyIndex && stored->SelectedDutyId != template.DutyId)
        {
            var dutyList = editor->DutyDropDown == null ? null : editor->DutyDropDown->List;
            if (dutyList == null || dutyIndex >= dutyList->ListLength)
            {
                status = "当前招募任务列表不包含预设里的任务，请重新选择任务后更新预设。";
                return false;
            }
            SetOption(agent, 13, (uint)dutyIndex);
        }
        if (stored->SelectedDutyId != template.DutyId)
        {
            status = "预设里的任务在当前游戏招募中不可选。";
            return false;
        }

        SetOption(agent, 22, template.Scope == RecruitmentScope.World ? 0u : 1u);
        SetOption(agent, 21, 0);
        if (template.MinimumItemLevel is { } minimum && !ApplyItemLevel(agent, editor, minimum))
        {
            status = "当前游戏招募无法应用预设的平均品级。";
            return false;
        }

        SetTemplateEvent(agent, 20, TemplateOption(template.Objective), 0);
        SetTemplateEvent(agent, 20, TemplateOption(template.CompletionStatus), 2);
        SetTemplateEvent(agent, 20, TemplateOption(template.LootRule), 4);
        SetTemplateEvent(agent, template.BeginnersWelcome ? 18 : 19, 0, 1);
        for (var flag = 0; flag < 3; flag++)
            SetTemplateEvent(agent, (template.DutyFinderSettings & (1 << flag)) != 0 ? 18 : 19, (uint)flag, 3);
        SetOption(agent, 23, template.OnePlayerPerJob ? 1u : 0u);
        SetBooleanOption(agent, 33, template.EveryoneForVacancies);
        SetBooleanOption(agent, 34, template.UnselectClasses);

        if (!TryApplyTemplateSlots(stored, template.SlotMasks))
        {
            status = "当前游戏队伍的槽位布局与预设不一致。";
            return false;
        }

        SetDraftComment(agent, editor, template.CommentBytes);

        if (stored->LimitRecruitingToWorld != (template.Scope == RecruitmentScope.World ? 0 : 1) ||
            stored->Password != 10000 || (byte)stored->Objective != template.Objective ||
            (byte)stored->CompletionStatus != template.CompletionStatus || (byte)stored->LootRule != template.LootRule ||
            (byte)stored->DutyFinderSettingFlags != template.DutyFinderSettings ||
            (stored->BeginnerFriendly != 0) != template.BeginnersWelcome ||
            (stored->OnePlayerPerJob != 0) != template.OnePlayerPerJob ||
            !MatchesManualComment(template.CommentBytes, stored, editor->CommentTextInput))
        {
            status = "原生编辑器未接受全部预设条件。";
            return false;
        }

        status = "已应用原生招募预设。";
        return true;
    }

    private bool TryGetTemplateEditor(ushort editorId, bool capture, out AgentLookingForGroup* agent,
        out AddonLookingForGroupCondition* editor, out string status)
    {
        agent = AgentLookingForGroup.Instance();
        editor = gui.GetAddonByName<AddonLookingForGroupCondition>("LookingForGroupCondition");
        if (editorId == 0 || agent == null || (!capture && HasRecruitment) || !Ready((AtkUnitBase*)editor) ||
            editor->Id != editorId || ((AtkUnitBase*)editor)->NumBlockingAddons != 0 || !CanCheckDraft(editor) ||
            (!HasStartLabel(editor->RecruitMembersButton) && !(capture && HasLabel(editor->RecruitMembersButton, "更新招募内容"))))
        {
            status = "请打开可编辑的游戏队员招募窗口。";
            return false;
        }
        status = "";
        return true;
    }

    private static void SetDraftComment(AgentLookingForGroup* agent, AddonLookingForGroupCondition* editor,
        ReadOnlySpan<byte> comment)
    {
        Span<byte> terminated = stackalloc byte[comment.Length + 1];
        comment.CopyTo(terminated);
        terminated[^1] = 0;
        fixed (byte* raw = terminated)
        {
            SetComment(agent, raw);
            editor->CommentTextInput->SetText(raw);
        }
    }

    private static int SelectedTemplateMode(AddonLookingForGroupCondition* editor)
    {
        var radios = editor->RecruitmentType;
        for (var index = 0; index < radios.Length; index++)
        {
            var radio = radios[index].Value;
            if (radio != null && radio->IsSelected)
                return index;
        }
        return -1;
    }

    private static bool IsValidTemplate(NativeRecruitmentTemplate template) =>
        Enum.IsDefined(template.Category) && Enum.IsDefined(template.Scope) && template.Mode is >= 0 and <= 2 &&
        template.MinimumItemLevel is null or >= 0 and <= 999 &&
        (template.DutyId == 0 ? template.DutyIndex is null : template.DutyIndex is >= 0 and <= ushort.MaxValue) &&
        template.Objective is 0 or 1 or 2 or 4 or 8 && template.CompletionStatus is 0 or 1 or 2 or 4 or 8 &&
        template.DutyFinderSettings <= 7 && template.LootRule is 0 or 1 or 2 or 4 &&
        template.CommentBytes is not null && IsSafeTemplateComment(template.CommentBytes) &&
        template.SlotMasks is not null && (template.SlotMasks.Length == 0 ||
            (template.SlotMasks.Length is >= 2 and <= FullPartySlots && template.SlotMasks[0] == 0 &&
             template.SlotMasks.All(mask => mask == AnyJob || (mask & ~KnownJobs) == 0)));

    private bool CheckNativeComment(ReadOnlySpan<byte> bytes, out string status)
    {
        status = NativeComment.Validate(bytes, commentLayout) ?? "";
        return status.Length == 0;
    }

    private static bool IsSafeTemplateComment(ReadOnlySpan<byte> bytes) => NativeComment.CanStore(bytes);

    private static bool TryReadTemplateComment(AtkComponentTextInput* input, out byte[] comment, out bool simplified,
        out bool empty)
    {
        var raw = CStr(input->RawString.AsSpan());
        var evaluated = CStr(input->EvaluatedString.AsSpan());
        var current = raw.IsEmpty ? evaluated : raw;
        simplified = false;
        empty = current.IsEmpty;
        if (empty)
        {
            comment = [];
            return false;
        }
        if (IsSafeTemplateComment(current))
        {
            comment = current.ToArray();
            return true;
        }
        if (!evaluated.IsEmpty && IsSafeTemplateComment(evaluated))
        {
            comment = evaluated.ToArray();
            return true;
        }
        simplified = true;
        return TryPlainTemplateComment(evaluated, out comment) || TryPlainTemplateComment(current, out comment);
    }

    private static bool TryPlainTemplateComment(ReadOnlySpan<byte> source, out byte[] comment)
    {
        comment = [];
        if (source.IsEmpty)
            return false;
        string visible;
        if (!source.Contains((byte)2) && !source.Contains((byte)3))
        {
            try { visible = StrictUtf8.GetString(source); }
            catch (DecoderFallbackException) { return false; }
        }
        else
        {
            var gameText = new ReadOnlySeStringSpan(source);
            foreach (var payload in gameText)
            {
                if (payload.Type == ReadOnlySePayloadType.Invalid ||
                    (payload.Type == ReadOnlySePayloadType.Macro && !payload.Validate()))
                    return false;
            }
            visible = gameText.ExtractText();
        }
        var text = new StringBuilder(visible.Length);
        foreach (var character in visible)
        {
            if (character is '\r' or '\n' or '\t')
            {
                if (text.Length > 0 && text[^1] != ' ')
                    text.Append(' ');
            }
            else if (!char.IsControl(character))
                text.Append(character);
        }
        var plain = text.ToString().Trim();
        if (plain.Length == 0)
            return false;
        var bytes = Encoding.UTF8.GetBytes(plain);
        if (!IsSafeTemplateComment(bytes))
            return false;
        comment = bytes;
        return true;
    }

    private static bool TryApplyTemplateSlots(AgentLookingForGroup.RecruitmentSub* recruitment, ulong[] saved)
    {
        if (saved.Length == 0)
            return true;
        var slots = recruitment->SlotFlags;
        var members = recruitment->MemberContentIds;
        if (recruitment->NumberOfGroups != 1 || recruitment->NumberOfSlotsInMainParty != saved.Length ||
            slots.Length < saved.Length || members.Length < saved.Length)
            return false;
        for (var index = 1; index < saved.Length; index++)
            if (members[index] == 0)
                slots[index] = saved[index];
        return true;
    }

    private static uint TemplateOption(byte selection) => selection == 0 ? 0 : (uint)BitOperations.TrailingZeroCount((uint)selection) + 1;

    private static void SetTemplateEvent(AgentLookingForGroup* agent, int eventCase, uint option, uint group)
    {
        AtkValue* values = stackalloc AtkValue[3];
        values[1] = new() { Type = AtkValueType.UInt, UInt = option };
        values[2] = new() { Type = AtkValueType.UInt, UInt = group };
        SendEditorEvent(agent, eventCase, values);
    }
}
