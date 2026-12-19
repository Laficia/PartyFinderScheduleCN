namespace PartyFinderScheduleCN;

internal readonly record struct RecruitmentState(ulong Character, ulong ListingId, bool Recruiting, bool CanOperate,
    uint? SecondsRemaining = null, string? WaitReason = null, uint NativeKey = 0)
{
    public string WaitingFor(string action) => WaitReason is null
        ? $"等待游戏允许{action}。"
        : $"{WaitReason} · 等待{action}";
}
internal enum ActionKind { Publish, Renew, Stop, Preview, Reconcile, ReadManual, RenewManual, Repair, StopMismatched }
internal enum Progress { Waiting, Done, Blocked, SettingsMismatch, InvalidComment, ManualDue }
// Only issued after verifying the owner's detail and successfully clicking "更改".
// It never grants permission to start a new recruitment or confirm a dialog.
internal sealed record ManualEdit(ulong Character, ulong ListingId, uint NativeKey, DateTimeOffset OpenedAt,
    uint Seconds = 0)
{
    internal bool KeyChanged(uint key) =>
        NativeKey is not (0 or uint.MaxValue) && key is not (0 or uint.MaxValue) && key != NativeKey;

    // Board packets are asynchronous, rounded to whole seconds and can predate the detail.
    // Only tolerate a small difference from the expiry just read in the owner's detail.
    internal bool NearVerifiedExpiry(uint seconds, DateTimeOffset at, int threshold) =>
        Seconds > 0 && Seconds <= threshold &&
        (at.AddSeconds(seconds) - OpenedAt.AddSeconds(Seconds)).Duration() <= TimeSpan.FromSeconds(3);
}

internal interface IRecruitmentGame
{
    RecruitmentState Read();
    Progress Advance(ActionKind action, Plan plan, ulong character, ulong listingId, bool maySubmit);
    string Detail { get; }
    bool Submitted { get; }
    ManualEdit? PendingManualEdit => null;
    bool VerifiedManualDetail => false;
    void TraceManualEdit(string message) { }
    bool AwaitingRequestedDetail => false;
    ulong ObservedReconcileListingId => 0;
    // May correct or forget a verified timer, never authorize a new listing ID.
    void UpdateReceiptTimer(ulong character, ulong listingId, uint? seconds);
    void Reset();
}

internal sealed class RecruitmentRunner(IRecruitmentGame game, IReadOnlySet<char>? gameGlyphs = null,
    List<InterruptedOccurrence>? savedInterruptions = null, ulong restoreCharacter = 0)
{
    private sealed class Listing(Occurrence occurrence, ulong character, ulong id, DateTimeOffset? expiresAt)
    {
        public Occurrence Occurrence { get; set; } = occurrence;
        public ulong Character { get; } = character;
        public ulong Id { get; } = id;
        public DateTimeOffset? ExpiresAt { get; set; } = expiresAt;
        public DateTimeOffset? RenewAt => ExpiresAt?.AddMinutes(-Occurrence.Plan.RenewWhenRemainingMinutes);
        public DateTimeOffset? MissingIdSince { get; set; }
        public bool NeedsRepair { get; set; }
        public bool RepairAttempted { get; set; }
    }
    private const int ManualRenewalMinutes = 5;
    private static readonly Plan ManualRenewalSettings = new() { RenewWhenRemainingMinutes = ManualRenewalMinutes };
    private sealed record Operation(ActionKind Kind, Occurrence? Occurrence, ulong Character, ulong ListingId,
        DateTimeOffset Deadline, Plan? Preset = null, bool InspectOnly = false);
    private sealed record EnableRequest(ulong Character, Occurrence? Occurrence = null, ulong ListingId = 0, bool InspectOnly = false);
    private sealed record ManualListing(ulong Character, ulong Id, DateTimeOffset RenewAt, string? SkipReason = null,
        bool Estimated = false, ulong ObservedId = 0)
    {
        public string Status { get; } = SkipReason ?? (Estimated
            ? $"当前招募 · 预计 {RenewAt.ToOffset(Schedule.Beijing):HH:mm} 核对续期"
            : $"当前招募 · {RenewAt.ToOffset(Schedule.Beijing):HH:mm} 续期（剩余 {ManualRenewalMinutes} 分钟时）");
    }
    private sealed record ListingNotice(ulong Character, ulong Id, uint Seconds, DateTimeOffset At);
    private sealed record ManualSignal(ulong Character, DateTimeOffset At, uint Row = 0)
    {
        public bool Updated => Row is 991 or 992;
    }
    private ListingNotice? latestNotice;
    private ManualSignal? restartSignal;
    private ManualSignal? withdrawalSignal;
    private ManualSignal? fiveMinuteSignal;
    private ulong retiredManualId;
    private uint lastNativeKey;
    private ulong idleCharacter;
    private DateTimeOffset lastIdle;

    // This event can arrive off the framework thread. Never treat a list entry
    // as authority to edit a listing. Only the verified detail can supply that ID.
    public void ObserveListing(ulong character, ulong id, uint seconds, DateTimeOffset at)
    {
        if (character != 0 && id != 0 && seconds is > 0 and <= 3600)
            Interlocked.Exchange(ref latestNotice, new(character, id, seconds, at));
    }

    // CN LogMessage rows. Messages do not include a listing ID and are hints only.
    // Keep restart and expiry separate so a delayed warning cannot erase a restart.
    public void ObserveRecruitmentMessage(ulong character, uint row, DateTimeOffset at)
    {
        if (character == 0)
            return;
        if (row is 995 or 996)
            Interlocked.Exchange(ref fiveMinuteSignal, new(character, at));
        else if (row is 987 or 988)
            Interlocked.Exchange(ref withdrawalSignal, new(character, at, row));
        else if (row is >= 979 and <= 994 or 7398 or 7451 or 7452)
            Interlocked.Exchange(ref restartSignal, new(character, at, row));
    }

    public void ObserveRecruitmentEnd(ulong character, DateTimeOffset at)
    {
        if (character != 0)
            Interlocked.Exchange(ref withdrawalSignal, new(character, at));
    }

    private void ForgetManualListing(bool clearNotice = true)
    {
        manual = null;
        idleCharacter = 0;
        lastIdle = default;
        lastNativeKey = 0;
        retiredManualId = 0;
        Interlocked.Exchange(ref restartSignal, null);
        Interlocked.Exchange(ref withdrawalSignal, null);
        Interlocked.Exchange(ref fiveMinuteSignal, null);
        if (clearNotice)
            Interlocked.Exchange(ref latestNotice, null);
    }

    private sealed record UnverifiedPublication(InterruptedOccurrence Marker, string Reason);

    private Listing? owned;
    private ManualListing? manual;
    private Operation? pending;
    private EnableRequest? enableRequest;
    private ulong pendingRestoreCharacter = restoreCharacter;
    private readonly List<InterruptedOccurrence> interruptions = savedInterruptions ?? [];
    private UnverifiedPublication? unverifiedPublication;
    private DateTimeOffset retryAt;
    private Operation? failedOperation;
    public bool HasListing => owned is not null;
    public Guid? OwnedPlanId => owned?.Occurrence.Plan.Id;
    public DateTimeOffset? OwnedStart => owned?.Occurrence.Start;
    public bool IsBusy => pending is not null;
    public int InterruptionRevision { get; private set; }
    public string Status { get; private set; } = "招募已暂停。";
    public string? PreviewStatus { get; private set; }
    public string? PresetStatus { get; private set; }
    public Occurrence? CurrentOccurrence { get; private set; }

    public void RequestReconciliation(ulong character, Occurrence? occurrence = null)
    {
        pendingRestoreCharacter = 0;
        if (character == 0)
        {
            enableRequest = null;
            unverifiedPublication = null;
            return;
        }
        if (failedOperation is { Kind: ActionKind.Reconcile, InspectOnly: true })
            failedOperation = null;
        enableRequest = new(character, occurrence);
    }

    public bool IsInterrupted(Plan plan, ulong character, DateTimeOffset now)
    {
        if (character == 0 || interruptions.Count == 0)
            return false;
        return Schedule.CurrentFor(plan, now) is { } occurrence && IsInterrupted(occurrence, character);
    }

    public bool Interrupt(Occurrence occurrence, ulong character)
    {
        if (character == 0 || IsInterrupted(occurrence, character))
            return false;
        interruptions.Add(Marker(occurrence, character));
        InterruptionRevision++;
        return true;
    }

    public bool Resume(Occurrence occurrence, ulong character)
    {
        if (interruptions.RemoveAll(marker => Matches(marker, occurrence, character)) == 0)
            return false;
        InterruptionRevision++;
        return true;
    }

    public bool IsInterrupted(Occurrence occurrence, ulong character)
    {
        foreach (var interruption in interruptions)
            if (Matches(interruption, occurrence, character))
                return true;
        return false;
    }

    private static bool Matches(InterruptedOccurrence marker, Occurrence occurrence, ulong character) =>
        marker.Character == character && marker.PlanId == occurrence.Plan.Id &&
        marker.CycleStart.ToOffset(Schedule.Beijing).Date == occurrence.Start.Date;

    private static InterruptedOccurrence Marker(Occurrence occurrence, ulong character) =>
        new(character, occurrence.Plan.Id, occurrence.Start);

    private static bool SameScheduledRecruitment(Occurrence previous, Occurrence current) =>
        previous.Start.Date == current.Start.Date && previous.Plan.Id == current.Plan.Id &&
        previous.Plan.Comment == current.Plan.Comment && previous.Plan.Category == current.Plan.Category &&
        previous.Plan.Scope == current.Plan.Scope && previous.Plan.MinimumItemLevel == current.Plan.MinimumItemLevel &&
        previous.Plan.LockBeastmaster == current.Plan.LockBeastmaster;

    public void Preview(Plan plan, DateTimeOffset now, bool automationEnabled = false)
    {
        if (pending is { } operation)
        {
            if (operation.Kind != ActionKind.Preview)
                PreviewStatus = "正在处理招募，请等当前操作完成后再预填。";
            return;
        }
        if (plan.Validate(gameGlyphs) is { } error)
        {
            PreviewStatus = error;
            return;
        }
        var state = game.Read();
        if (HasListing || state.ListingId != 0 || state.Recruiting)
        {
            PreviewStatus = "当前已有招募。结束招募后可预填。";
            return;
        }
        if (automationEnabled)
        {
            PreviewStatus = "招募已启动。暂停招募后可预填。";
            return;
        }
        if (!state.CanOperate)
        {
            PreviewStatus = state.WaitReason is null ? "游戏当前无法打开招募编辑，请退出当前操作后再试。" :
                $"{state.WaitReason}，请稍后重新预填。";
            return;
        }
        PreviewStatus = "正在打开游戏招募编辑窗口…";
        pending = new(ActionKind.Preview, new(plan, now, now.AddMinutes(1)), state.Character, 0, now.AddSeconds(6));
    }

    public void PublishPreset(Plan plan, DateTimeOffset now, bool automationEnabled = false)
    {
        if (pending is not null)
        {
            PresetStatus = "正在处理招募，请稍后再发布预设。";
            return;
        }
        if (automationEnabled)
        {
            PresetStatus = "当前有定时招募班次，请待班次结束或暂停后再发布预设。";
            return;
        }
        if (plan.Validate(gameGlyphs) is { } error)
        {
            PresetStatus = error;
            return;
        }
        var state = game.Read();
        if (HasListing || state.ListingId != 0 || state.Recruiting)
        {
            PresetStatus = "当前已有招募，请先结束后再发布预设。";
            return;
        }
        if (state.Character == 0 || !state.CanOperate)
        {
            PresetStatus = "游戏当前无法发布招募，请稍后再试。";
            return;
        }
        PresetStatus = "正在发布预设招募…";
        pending = new(ActionKind.Publish, null, state.Character, 0, now.AddSeconds(20), Preset: plan);
    }

    public void Tick(IReadOnlyList<Plan> plans, bool enabled, DateTimeOffset now, bool autoRenewManual = false)
    {
        if (pending is null && owned is null && !enabled && !autoRenewManual && pendingRestoreCharacter == 0)
        {
            CurrentOccurrence = null;
            enableRequest = null;
            ForgetManualListing();
            Status = "招募已暂停。";
            return;
        }

        var state = game.Read();
        var target = enabled ? Schedule.Current(plans, now, gameGlyphs) : null;
        CurrentOccurrence = target;
        // A failed launch should not delay the next shift or a corrected template.
        if (failedOperation is { } failed && (failed.Character != state.Character ||
            (failed.Kind is ActionKind.Publish or ActionKind.Reconcile && !IsOwnedInspection(failed) &&
             failed.Occurrence is { } previous &&
             (target is null || !SameScheduledRecruitment(previous, target)))))
        {
            failedOperation = null;
            retryAt = now;
        }
        if (interruptions.RemoveAll(interruption => now - interruption.CycleStart >= TimeSpan.FromDays(2)) != 0)
            InterruptionRevision++;
        var interrupted = target is { } current && IsInterrupted(current, state.Character);
        var eligible = interrupted ? null : target;
        // During login and zoning the recruitment flag can still be unavailable.
        if (pendingRestoreCharacter != 0 && state.Character != 0)
        {
            if (state.Character != pendingRestoreCharacter || !enabled)
                pendingRestoreCharacter = 0;
            else if (state.CanOperate)
            {
                pendingRestoreCharacter = 0;
                if (eligible is not null && state.Recruiting)
                    enableRequest = new(state.Character, eligible, state.ListingId, InspectOnly: true);
            }
        }
        if (enableRequest is { } request &&
            (request.Character != state.Character || eligible is null ||
             (request.InspectOnly && !state.Recruiting) ||
             (request.Occurrence is { } requested && !SameScheduledRecruitment(requested, eligible)) ||
             (request.ListingId != 0 && state.ListingId != 0 && request.ListingId != state.ListingId)))
            enableRequest = null;
        var allowManual = autoRenewManual && target is null && owned is null;
        var editingManual = false;
        var notice = Interlocked.Exchange(ref latestNotice, null);
        if (notice is not null && (notice.Character != state.Character ||
            (!state.Recruiting && game.PendingManualEdit is null) || game.Submitted ||
            now - notice.At >= TimeSpan.FromSeconds(5) || notice.At < lastIdle))
            notice = null;
        if (!allowManual || state.Character == 0)
        {
            if (notice is not null && owned?.Id == notice.Id && state.ListingId == notice.Id)
                state = CorrectTimer(state, notice.Seconds);
            ForgetManualListing(clearNotice: false);
        }
        else if (!game.Submitted && (pending is null || pending.Kind is ActionKind.ReadManual or ActionKind.RenewManual))
            state = TrackManual(state, now, notice, out editingManual);
        else
        {
            // A publication/renewal in progress will use its own verified receipt.
            Interlocked.Exchange(ref restartSignal, null);
            Interlocked.Exchange(ref withdrawalSignal, null);
            Interlocked.Exchange(ref fiveMinuteSignal, null);
        }
        if (pending is { } operation)
        {
            if (operation.Kind is ActionKind.ReadManual or ActionKind.RenewManual)
                StepManual(operation, state, now, allowManual, editingManual);
            else
                Step(operation, state, operation.Preset is null ? eligible : target, now);
            return;
        }

        if (state.Character == 0)
        {
            Status = "等待登录角色。";
            return;
        }

        if (owned is { } listing)
        {
            enableRequest = null;
            if (listing.Character == state.Character && state.Recruiting && state.ListingId == 0)
            {
                CheckMissingId(listing, state, now);
                return;
            }
            listing.MissingIdSince = null;
            if (listing.Character != state.Character || state.ListingId != listing.Id)
            {
                if (listing.Character == state.Character && !state.CanOperate)
                {
                    Status = state.WaitingFor(eligible is null ? "结束招募" : "核对当前招募");
                    return;
                }
                var sameCharacter = listing.Character == state.Character;
                var disappeared = sameCharacter && state.ListingId == 0 && !state.Recruiting;
                var expired = disappeared && listing.ExpiresAt is { } expires && now.AddSeconds(1) >= expires;
                owned = null;
                if (!sameCharacter)
                {
                    Status = enabled ? "等待下一场招募。" : "招募已暂停。";
                }
                else if (disappeared && !expired && now < listing.Occurrence.End)
                {
                    Interrupt(listing.Occurrence, state.Character);
                    Status = InterruptedStatus(plans, now);
                }
                else if (!disappeared)
                {
                    ReleaseUnverifiedListing(listing, "原招募已变更。等待下一场招募。");
                }
                return;
            }

            if (eligible is not null && SameScheduledRecruitment(listing.Occurrence, eligible))
                listing.Occurrence = eligible;
            var shouldStop = listing.Occurrence != eligible;
            if (!state.CanOperate)
            {
                if (shouldStop)
                    Status = state.WaitingFor("结束招募");
                else if (!listing.NeedsRepair && listing.RenewAt is { } due && now >= due)
                    Status = state.WaitingFor("续期");
                return;
            }
            if (shouldStop)
            {
                var stop = listing.NeedsRepair ? ActionKind.StopMismatched : ActionKind.Stop;
                if (CanTry(stop, now))
                    Begin(stop, listing.Occurrence, state, now);
                return;
            }
            if (state.SecondsRemaining is { } remaining)
                listing.ExpiresAt = now.AddSeconds(remaining);
            if (listing.NeedsRepair)
            {
                if (!listing.RepairAttempted)
                {
                    listing.RepairAttempted = true;
                    Begin(ActionKind.Repair, listing.Occurrence, state, now);
                }
                return;
            }
            if (listing.RenewAt is { } renewAt && now >= renewAt)
            {
                if (CanTry(ActionKind.Renew, now))
                    Begin(ActionKind.Renew, listing.Occurrence, state, now);
            }
            else if (listing.RenewAt is not { } nextRenewal)
                Status = $"正在招募 · 等待游戏倒计时 · {listing.Occurrence.End:HH:mm} 结束";
            else if (nextRenewal >= listing.Occurrence.End)
                Status = $"正在招募 · {listing.Occurrence.End:HH:mm} 结束";
            else
                Status = $"正在招募 · {nextRenewal.ToOffset(Schedule.Beijing):HH:mm} 续期 · {listing.Occurrence.End:HH:mm} 结束";
            return;
        }

        if (target is null)
        {
            if (allowManual)
                TickManual(state, now);
            else if (now >= retryAt)
                Status = enabled ? "等待下一场招募。" : "招募已暂停。";
            return;
        }
        if (interrupted)
        {
            Status = InterruptedStatus(plans, now);
            return;
        }
        if (enableRequest is { } enable)
        {
            if (state.Recruiting || state.ListingId != 0)
            {
                if (!state.CanOperate)
                {
                    enableRequest = enable with
                    {
                        Occurrence = target,
                        ListingId = enable.ListingId == 0 ? state.ListingId : enable.ListingId
                    };
                    Status = state.WaitingFor("核对当前招募");
                    return;
                }
                if (!CanTry(ActionKind.Reconcile, now))
                    return;
                enableRequest = null;
                Begin(ActionKind.Reconcile, target, state, now, enable.ListingId == 0 ? state.ListingId : enable.ListingId,
                    inspectOnly: enable.InspectOnly);
                return;
            }
            enableRequest = null;
        }
        if (unverifiedPublication is { } unverified && Matches(unverified.Marker, target, state.Character))
        {
            Status = unverified.Reason;
            return;
        }
        if (state.ListingId != 0 || state.Recruiting)
        {
            if (failedOperation?.Kind != ActionKind.Reconcile)
                Status = "等待已有招募结束。";
            return;
        }
        if (!state.CanOperate)
        {
            Status = state.WaitingFor("发布招募");
            return;
        }
        if (CanTry(ActionKind.Publish, now))
            Begin(ActionKind.Publish, target, state, now);
    }

    public void Fail(string reason, DateTimeOffset now)
    {
        var operation = pending;
        if (operation is { Kind: ActionKind.Publish, Occurrence: { } occurrence } publishing && game.Submitted)
            unverifiedPublication = new(Marker(occurrence, publishing.Character), reason);
        var kind = operation?.Kind;
        if (kind is ActionKind.ReadManual or ActionKind.RenewManual)
            manual = null;
        game.Reset();
        if (operation?.Preset is null)
        {
            failedOperation = operation;
            retryAt = now.AddSeconds(15);
        }
        pending = null;
        Report(operation, reason);
    }

    private void Report(Operation? operation, string message)
    {
        if (operation?.Preset is not null)
            PresetStatus = message;
        else if (operation?.Kind == ActionKind.Preview)
            PreviewStatus = message;
        else
            Status = message;
    }

    private bool CanTry(ActionKind action, DateTimeOffset now) => failedOperation?.Kind != action || now >= retryAt;

    private bool IsOwnedInspection(Operation operation) =>
        operation is { Kind: ActionKind.Reconcile, InspectOnly: true } && owned is { } listing &&
        operation.Character == listing.Character && operation.ListingId == listing.Id;

    private void CheckMissingId(Listing listing, RecruitmentState state, DateTimeOffset now)
    {
        listing.MissingIdSince ??= now;
        if (!state.CanOperate || now - listing.MissingIdSince.Value < TimeSpan.FromSeconds(2))
        {
            Status = "等待游戏同步当前招募编号。";
            return;
        }
        if (!CanTry(ActionKind.Reconcile, now))
            return;
        // A pending, unsubmitted edit/stop must yield to the original ID check, even after cutoff.
        if (pending is not null)
            Finish(now);
        Begin(ActionKind.Reconcile, listing.Occurrence, state, now, listing.Id, inspectOnly: true);
    }

    private void ReleaseUnverifiedListing(Listing listing, string reason)
    {
        owned = null;
        unverifiedPublication = new(Marker(listing.Occurrence, listing.Character), reason);
        Status = reason;
    }

    private string InterruptedStatus(IReadOnlyList<Plan> plans, DateTimeOffset now) =>
        Schedule.NextStart(plans, now, gameGlyphs) is { } next
            ? $"本次招募已手动中断 · 下次招募 {next:MM-dd HH:mm}"
            : "本次招募已手动中断。";

    private void Begin(ActionKind kind, Occurrence occurrence, RecruitmentState state, DateTimeOffset now, ulong? listingId = null,
        bool inspectOnly = false)
    {
        pending = new(kind, occurrence, state.Character, listingId ?? state.ListingId, now.AddSeconds(20), InspectOnly: inspectOnly);
        Status = kind switch
        {
            ActionKind.Publish => "正在准备招募。",
            ActionKind.Renew => "正在续期。",
            ActionKind.Reconcile => "正在核对当前招募与预定内容。",
            ActionKind.Repair => "正在按班次更改当前招募设置。",
            _ => "正在结束招募。"
        };
    }

    private void Step(Operation operation, RecruitmentState state, Occurrence? target, DateTimeOffset now)
    {
        if (operation is { Kind: ActionKind.Reconcile, ListingId: 0 } &&
            game.ObservedReconcileListingId is > 0 and var observedId)
            pending = operation = operation with { ListingId = observedId };

        var occurrence = operation.Occurrence;
        var preset = operation.Preset;
        var modifiesListing = operation.Kind is ActionKind.Publish or ActionKind.Renew or ActionKind.Reconcile or ActionKind.Repair;
        var continuesInSlot = occurrence is not null && target is not null && SameScheduledRecruitment(occurrence, target);
        var maySubmit = preset is not null ? target is null : modifiesListing && continuesInSlot;
        var checkingOwned = IsOwnedInspection(operation);
        if (now >= operation.Deadline || state.Character != operation.Character)
        {
            if (operation.Kind == ActionKind.Reconcile && !checkingOwned && maySubmit && !game.Submitted &&
                state.Character == operation.Character && state.Recruiting &&
                (operation.ListingId == 0 || state.ListingId == 0 || state.ListingId == operation.ListingId))
                enableRequest = new(operation.Character, occurrence, operation.ListingId,
                    InspectOnly: operation.InspectOnly || operation.ListingId == 0);

            var reason = operation.Kind == ActionKind.Preview
                ? "游戏未及时打开招募编辑窗口。可以重新预填。"
                : $"招募操作中止。{game.Detail}";
            Fail(reason, now);
            return;
        }
        if ((operation.Kind is ActionKind.Stop or ActionKind.StopMismatched) && !game.Submitted && continuesInSlot)
        {
            Finish(now);
            return;
        }
        // Moving the threshold closer to expiry can make a queued renewal premature.
        if (operation.Kind == ActionKind.Renew && !game.Submitted && continuesInSlot &&
            (target!.Plan.RenewWhenRemainingMinutes < occurrence!.Plan.RenewWhenRemainingMinutes ||
             (state.ListingId == operation.ListingId && state.SecondsRemaining is > 0 and <= 3600 &&
              state.SecondsRemaining > target.Plan.RenewWhenRemainingMinutes * 60)))
        {
            Finish(now);
            return;
        }
        if (!maySubmit && modifiesListing && !checkingOwned &&
            !game.Submitted && (preset is not null || state.CanOperate))
        {
            Fail(preset is null ? "当前招募班次已切换。" : "定时招募班次已开始，已取消发布预设。", now);
            if (preset is null)
                retryAt = now;
            return;
        }
        if (!state.CanOperate)
        {
            if (operation.Kind == ActionKind.Preview)
                Fail("游戏当前无法操作招募编辑窗口。", now);
            return;
        }
        if (operation is { Kind: ActionKind.Reconcile, ListingId: not 0 } &&
            !game.Submitted && state.ListingId != 0 && state.ListingId != operation.ListingId)
        {
            if (checkingOwned)
                ReleaseUnverifiedListing(owned!, "当前招募已经变化，已取消核对。");
            Fail("当前招募已经变化，已取消核对。", now);
            return;
        }
        if (!game.Submitted && (operation.Kind is ActionKind.Renew or ActionKind.Repair or ActionKind.Stop or ActionKind.StopMismatched) &&
            (!state.Recruiting || state.ListingId != operation.ListingId))
        {
            if (state.Recruiting && state.ListingId == 0 && owned is { } listing)
            {
                CheckMissingId(listing, state, now);
                return;
            }
            Fail("当前招募已经变化，已取消操作。", now);
            return;
        }

        var plan = preset ?? (continuesInSlot ? target! : occurrence!).Plan;
        var progress = game.Advance(operation.Kind, plan, operation.Character, operation.ListingId,
            maySubmit && !operation.InspectOnly);
        if (progress == Progress.Waiting)
        {
            Report(operation, game.Detail);
            return;
        }
        if (progress == Progress.Blocked || (checkingOwned && progress == Progress.SettingsMismatch))
        {
            if (checkingOwned)
                ReleaseUnverifiedListing(owned!, game.Detail);
            Fail(game.Detail, now);
            if (preset is null && !maySubmit && modifiesListing)
                retryAt = now;
            return;
        }
        if (progress == Progress.SettingsMismatch)
        {
            HandleSettingsMismatch(operation, now);
            return;
        }

        if (modifiesListing)
        {
            var updated = game.Read();
            if (checkingOwned && updated.ListingId != 0 && updated.ListingId != operation.ListingId)
            {
                ReleaseUnverifiedListing(owned!, "原招募已变更。等待下一场招募。");
                Finish(now);
                return;
            }
            if (updated.Character != operation.Character || (updated.Recruiting && updated.ListingId == 0) ||
                (operation.InspectOnly && updated.ListingId != 0 &&
                 (!updated.Recruiting || updated.SecondsRemaining is null or 0 or > 3600)) ||
                (operation.Kind != ActionKind.Reconcile && updated.ListingId == 0) || (preset is not null && !updated.Recruiting) ||
                (operation is { Kind: ActionKind.Reconcile, ListingId: not 0 } &&
                 updated.ListingId != 0 && updated.ListingId != operation.ListingId) ||
                (operation.Kind == ActionKind.Repair && (!updated.Recruiting || updated.ListingId != operation.ListingId)))
            {
                Fail("游戏未返回有效的招募编号。", now);
                return;
            }
            if (preset is not null)
            {
                if (updated.ListingId != 0 && updated.SecondsRemaining is > 0 and <= 3600)
                    AcceptVerifiedManual(updated, updated.SecondsRemaining.Value, now);
                PresetStatus = "预设招募已发布。";
                Finish(now);
                return;
            }
            if (operation.Kind == ActionKind.Reconcile && unverifiedPublication is { } unverified && Matches(unverified.Marker, occurrence!, operation.Character))
                unverifiedPublication = null;
            if (updated.ListingId == 0)
                Status = "旧招募已结束，准备发布预定招募。";
            else
            {
                owned = new(continuesInSlot ? target! : occurrence!, updated.Character, updated.ListingId,
                    updated.SecondsRemaining is { } remaining ? now.AddSeconds(remaining) : null);
                Status = operation.Kind switch
                {
                    ActionKind.Reconcile => "已接管当前招募。",
                    ActionKind.Repair => "已核对当前招募设置，与班次一致。",
                    ActionKind.Renew when game.Submitted => "已续期。",
                    ActionKind.Renew => "已核对当前招募剩余时间。",
                    _ => "已发布招募。"
                };
            }
        }
        else if (operation.Kind is ActionKind.Stop or ActionKind.StopMismatched)
        {
            owned = null;
            Status = "已结束招募。";
        }
        else
            PreviewStatus = "已预填到游戏招募窗口，请核对分类、范围和留言。";

        Finish(now);
    }

    private void HandleSettingsMismatch(Operation operation, DateTimeOffset now)
    {
        if (operation.Preset is not null || operation.Occurrence is not { } occurrence ||
            operation.Kind is not (ActionKind.Publish or ActionKind.Renew or ActionKind.Repair))
        {
            Fail(game.Detail, now);
            return;
        }

        var updated = game.Read();
        if (!updated.Recruiting || updated.Character != operation.Character || updated.ListingId == 0 ||
            updated.SecondsRemaining is not { } seconds || seconds is 0 or > 3600 ||
            (operation.Kind == ActionKind.Publish ? !game.Submitted : updated.ListingId != operation.ListingId))
        {
            Fail("无法确认设置不一致的是本次招募。", now);
            return;
        }

        owned = new(occurrence, updated.Character, updated.ListingId, now.AddSeconds(seconds))
        {
            NeedsRepair = true,
            RepairAttempted = operation.Kind == ActionKind.Repair
        };
        Status = operation.Kind == ActionKind.Repair
            ? $"自动更改失败。{game.Detail} 到点仍会结束本次招募。"
            : "游戏返回的招募设置与班次不同，准备自动更改。";
        Finish(now);
    }

    private void AcceptVerifiedManual(RecruitmentState state, uint seconds, DateTimeOffset now)
    {
        idleCharacter = 0;
        lastIdle = now;
        lastNativeKey = game.Submitted || state.NativeKey == uint.MaxValue ? 0 : state.NativeKey;
        if (retiredManualId == state.ListingId)
            retiredManualId = 0;
        manual = new(state.Character, state.ListingId, now.AddSeconds(seconds).AddMinutes(-ManualRenewalMinutes));
    }

    private RecruitmentState CorrectTimer(RecruitmentState state, uint? seconds)
    {
        if (state.ListingId != 0)
            game.UpdateReceiptTimer(state.Character, state.ListingId, seconds);
        return state with { ListingId = seconds is null ? 0 : state.ListingId, SecondsRemaining = seconds };
    }

    private bool CheckManualEdit(ManualEdit edit, Operation operation, RecruitmentState state, DateTimeOffset now,
        ulong knownId, ManualSignal? restart, ManualSignal? withdrawal, ListingNotice? notice)
    {
        var elapsed = now - edit.OpenedAt;
        var keyChanged = edit.KeyChanged(state.NativeKey);
        var verified = game.VerifiedManualDetail;
        const int threshold = ManualRenewalMinutes * 60;
        string? stop = null;
        if (edit.Character == 0 || operation.Character != state.Character || edit.Character != state.Character)
            stop = "角色变化";
        else if (edit.ListingId == 0 || edit.ListingId != operation.ListingId || knownId != edit.ListingId ||
                 (state.ListingId != 0 && state.ListingId != edit.ListingId))
            stop = "招募编号变化";
        else if (elapsed < TimeSpan.Zero || elapsed > TimeSpan.FromSeconds(5))
            stop = "编辑过渡超时";
        else if (restart?.Character == state.Character && restart.At >= lastIdle)
            stop = "收到停止、重开或更新消息";
        else if (withdrawal?.Character == state.Character && withdrawal.At < edit.OpenedAt)
            stop = "更改前已撤销";
        else if (notice != null && notice.Id != edit.ListingId)
            stop = "列表编号变化";
        else if (notice is { Seconds: > threshold } && !edit.NearVerifiedExpiry(notice.Seconds, notice.At, threshold))
            stop = "列表倒计时已刷新";
        else if (keyChanged && !verified)
            stop = "短编号变化且无法核实原详情";

        game.TraceManualEdit($"{stop ?? "继续核对"}，间隔 {elapsed.TotalMilliseconds:F0} ms，招募标记 {state.Recruiting}，" +
            $"可操作 {state.CanOperate}，本人完整详情 {verified}，短编号变化 {keyChanged}，" +
            $"缓存编号一致 {knownId == edit.ListingId}，回执编号一致 {state.ListingId == edit.ListingId}，" +
            $"撤销 {withdrawal?.Row.ToString() ?? "无"}，状态消息 {restart?.Row.ToString() ?? "无"}，" +
            $"详情 {edit.Seconds} 秒，列表 {notice?.Seconds.ToString() ?? "无"}。");
        return stop == null;
    }

    // Run before advancing a queued read or edit. The previous timer is not evidence
    // that the current listing is due, even when no idle frame was sampled.
    private RecruitmentState TrackManual(RecruitmentState state, DateTimeOffset now, ListingNotice? notice,
        out bool editingManual)
    {
        editingManual = false;
        var restart = Interlocked.Exchange(ref restartSignal, null);
        var withdrawal = Interlocked.Exchange(ref withdrawalSignal, null);
        var warning = Interlocked.Exchange(ref fiveMinuteSignal, null);
        if (manual is not null && manual.Character != state.Character)
            ForgetManualListing();

        var knownId = manual is { Id: > 0 } verified ? verified.Id : manual?.ObservedId ?? 0;
        if (notice?.Id == retiredManualId)
            notice = null;
        // CN withdraws the listing on entering the editor, before "更新招募内容".
        // A real stop/start/update must win even if a flag drop arrives in the same frame.
        if (pending is { Kind: ActionKind.RenewManual } operation && game.PendingManualEdit is { } edit &&
            CheckManualEdit(edit, operation, state, now, knownId, restart, withdrawal, notice))
        {
            editingManual = true;
            return state;
        }
        if (withdrawal?.Character == state.Character && (restart?.Character != state.Character || restart.At < lastIdle))
            restart = withdrawal;
        var restarted = restart is not null && restart.Character == state.Character && restart.At >= lastIdle;
        if (!state.Recruiting)
        {
            if (state.CanOperate || restarted)
            {
                if (knownId != 0)
                    retiredManualId = knownId;
                manual = null;
                idleCharacter = state.Character;
                lastIdle = now;
                lastNativeKey = 0;
            }
            return state;
        }

        var justOpened = idleCharacter == state.Character && now >= lastIdle && now - lastIdle < TimeSpan.FromSeconds(3);
        idleCharacter = 0;
        var keyChanged = false;
        if (state.NativeKey is not (0 or uint.MaxValue))
        {
            // The native key is narrower than the listing ID. Only use it to detect a change.
            keyChanged = lastNativeKey != 0 && state.NativeKey != lastNativeKey;
            lastNativeKey = state.NativeKey;
        }
        if (notice is not null && restarted && notice.At < restart!.At)
            notice = null;
        var replacement = knownId != 0 && notice is not null && notice.Id != knownId;
        var changedReceipt = knownId != 0 && state.ListingId != 0 && knownId != state.ListingId;
        if (restarted || justOpened || keyChanged || replacement || changedReceipt)
        {
            // The 32-bit agent field can update a frame after the full listing packet.
            // Establish its new baseline on a later tick, without retiring the new ID.
            if (restarted || replacement || changedReceipt)
                lastNativeKey = 0;
            if (knownId != 0 && (replacement || changedReceipt || (restarted && !restart!.Updated)))
                retiredManualId = knownId;
            if (notice?.Id == retiredManualId)
                notice = null;
            if (pending is not null)
                Finish(now);
            if (failedOperation?.Kind is ActionKind.ReadManual or ActionKind.RenewManual)
                failedOperation = null;
            if (!changedReceipt && state.ListingId != 0)
                state = CorrectTimer(state, null);
            var started = restarted ? restart!.At : now;
            lastIdle = started;
            // This fallback only schedules a verification. It cannot submit an edit.
            manual = new(state.Character, state.ListingId, started.AddMinutes(60 - ManualRenewalMinutes), Estimated: true);
        }

        if (manual?.SkipReason is not null)
            return state;
        if (notice is not null && (state.ListingId == 0 || state.ListingId == notice.Id))
        {
            var seconds = (uint)Math.Max(1, notice.Seconds - Math.Max(0, Math.Floor((now - notice.At).TotalSeconds)));
            state = CorrectTimer(state, seconds);
            manual = new(state.Character, state.ListingId, now.AddSeconds(seconds).AddMinutes(-ManualRenewalMinutes),
                ObservedId: notice.Id);
        }
        else if (warning is not null && warning.Character == state.Character && warning.At > lastIdle.AddSeconds(5) &&
                 now - warning.At < TimeSpan.FromMinutes(5) && pending is null &&
                 !restarted && !replacement && !keyChanged && !changedReceipt)
        {
            // A system warning has no ID. Require a fresh detail before editing.
            state = CorrectTimer(state, null);
            manual = new(state.Character, 0, now, ObservedId: knownId);
        }
        else if (manual is { } tracked && tracked.Id != 0 && tracked.Id == state.ListingId &&
                 state.SecondsRemaining is uint remaining && remaining is > 0 and <= 3600)
        {
            var due = now.AddSeconds(remaining).AddMinutes(-ManualRenewalMinutes);
            if (tracked.Estimated || (due - tracked.RenewAt).Duration() >= TimeSpan.FromSeconds(1) ||
                (due <= now) != (tracked.RenewAt <= now))
                manual = new(state.Character, state.ListingId, due);
        }

        if (changedReceipt && (state.SecondsRemaining is null or <= ManualRenewalMinutes * 60 or > 3600))
            manual = null; // A near-expiry replacement needs its own verified detail.
        // A list packet can arrive as soon as the board begins opening. Finish
        // our query so both windows can be verified and dismissed.
        if (pending is { Kind: ActionKind.ReadManual, ListingId: 0 } read && game.AwaitingRequestedDetail &&
            notice is { Id: > 0 } observed)
            pending = read with { ListingId = observed.Id };
        if (pending is not null && manual is { } current && current.Id == state.ListingId && current.RenewAt > now &&
            !(pending.Kind == ActionKind.ReadManual && game.AwaitingRequestedDetail))
            Finish(now);
        return state;
    }

    private void TickManual(RecruitmentState state, DateTimeOffset now)
    {
        if (!state.Recruiting)
        {
            Status = "自动续期已开启，等待当前角色发起招募。";
            return;
        }
        if ((failedOperation?.Kind is ActionKind.ReadManual or ActionKind.RenewManual) && now < retryAt)
            return;
        if (!state.CanOperate)
        {
            Status = state.WaitingFor("读取或续期当前招募");
            return;
        }

        if (manual is not { } listing || listing.Character != state.Character || listing.Id != state.ListingId ||
            (listing.Id == 0 && now >= listing.RenewAt))
        {
            pending = new(ActionKind.ReadManual, null, state.Character, manual?.ObservedId ?? 0, now.AddSeconds(20));
            Status = "正在读取当前招募剩余时间。";
            return;
        }
        if (listing.Id != 0 && listing.SkipReason is null && now >= listing.RenewAt)
        {
            pending = new(ActionKind.RenewManual, null, listing.Character, listing.Id, now.AddSeconds(20));
            Status = "正在续期当前招募。";
            return;
        }
        Status = listing.Status;
    }

    private void StepManual(Operation operation, RecruitmentState state, DateTimeOffset now, bool allowManual, bool editingManual)
    {
        var listingChanged = operation.Kind == ActionKind.RenewManual && operation.ListingId != state.ListingId;
        var lostListing = !state.Recruiting || listingChanged || game.PendingManualEdit != null;
        if (state.Character != operation.Character || (!game.Submitted && (!allowManual || (!editingManual && lostListing))))
        {
            if (game.PendingManualEdit != null && (!allowManual || state.Character != operation.Character))
                game.TraceManualEdit(!allowManual ? "当前自动续期已关闭或已进入定时班次。" : "当前角色已切换或不可用。");
            manual = null;
            Finish(now);
            return;
        }
        if (now >= operation.Deadline)
        {
            if (game.PendingManualEdit != null)
                game.TraceManualEdit("已超过续期操作时限。");
            Fail($"当前招募续期操作超时。{game.Detail}", now);
            return;
        }
        if (!state.CanOperate)
            return;

        var progress = game.Advance(operation.Kind, ManualRenewalSettings, operation.Character, operation.ListingId, allowManual);
        if (progress == Progress.Waiting)
        {
            // A slow detail query must not consume the time needed to finish an edit
            // already opened on the server. Never extend a waiting or submitted edit.
            if (!editingManual && operation.Kind == ActionKind.RenewManual && game.PendingManualEdit is { } opened)
                pending = operation with { Deadline = opened.OpenedAt.AddSeconds(20) };
            Status = game.Detail;
            return;
        }
        if (progress == Progress.InvalidComment && operation.Kind == ActionKind.RenewManual)
        {
            // Reopening the same listing every 15 seconds cannot shorten its message.
            manual = new(operation.Character, operation.ListingId, now, game.Detail);
            Status = manual.Status;
            Finish(now);
            return;
        }
        var reuseDetail = progress == Progress.ManualDue && operation.Kind == ActionKind.ReadManual;
        if (progress != Progress.Done && !reuseDetail)
        {
            Fail(game.Detail, now);
            return;
        }

        var updated = game.Read();
        if (updated.Character != operation.Character || !updated.Recruiting || updated.ListingId == 0 ||
            (operation.Kind == ActionKind.ReadManual && operation.ListingId != 0 && operation.ListingId != updated.ListingId) ||
            updated.SecondsRemaining is not { } seconds || seconds is 0 or > 3600)
        {
            Fail("游戏未返回有效的当前招募或倒计时。", now);
            return;
        }
        if (allowManual)
        {
            if (operation.ListingId != 0 && updated.ListingId != operation.ListingId)
                retiredManualId = operation.ListingId;
            AcceptVerifiedManual(updated, seconds, now);
            if (reuseDetail && seconds <= ManualRenewalMinutes * 60)
            {
                pending = new(ActionKind.RenewManual, null, updated.Character, updated.ListingId, now.AddSeconds(20));
                Status = "已确认剩余时间，正在续期当前招募。";
                return;
            }
            Status = game.Submitted ? "已续期当前招募。" : "已读取当前招募剩余时间。";
        }
        Finish(now);
    }

    private void Finish(DateTimeOffset now)
    {
        pending = null;
        failedOperation = null;
        retryAt = now;
        game.Reset();
    }
}
