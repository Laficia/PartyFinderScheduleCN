using PartyFinderScheduleCN;

var checks = new (string Name, Action Run)[]
{
    ("plain Chinese text and strict invalid input", CheckPlainComment),
    ("game font glyphs survive scheduling, config, and native preview", CheckGameGlyphs),
    ("comment filtering preserves literal stars and game glyphs outside highlighted text", CheckCommentFilterSpans),
    ("comment filtering respects the game text budget and reports unavailable or rejected results", CheckCommentFilterLimits),
    ("comment filtering only inserts verified visible punctuation", CheckPunctuationOnly),
    ("failed and overlong rewrites do not replace the original with stars", CheckFailedRewrite),
    ("exact cross-world hunt confirmation", CheckPrompt),
    ("a late hunt confirmation is only authorized once for the submitted operation", CheckLateConfirmation),
    ("a confirmed renewal can change ID only with a fresh identical hunt and reset timer", CheckHuntRenumbering),
    ("all native recruitment categories in game order", CheckCategories),
    ("new schedules default to cross-world and keep explicit world scope", CheckDefaultScope),
    ("minimum item level round-trips without changing legacy native defaults", CheckMinimumItemLevelConfig),
    ("minimum item level follows the template through native recruitment actions", CheckMinimumItemLevelActions),
    ("Beastmaster slot preference round-trips without changing legacy role settings", CheckBeastmasterLockConfig),
    ("scheduled recruitment keeps its saved Beastmaster preference through renewal and stop", CheckScheduledBeastmasterLock),
    ("anti-lock opens only active, vacant slots without a Beastmaster-only restriction", CheckUnlockRecruitmentVacancies),
    ("anti-lock skips invalid layouts and leaves slot storage outside the active party untouched", CheckUnlockRecruitmentLayout),
    ("Beijing start/end boundaries", CheckScheduleTime),
    ("single-digit hours and fullwidth colon normalize and schedule correctly", CheckFlexibleTimes),
    ("daily midnight rollover and repetition", CheckMidnight),
    ("overnight recruitment ends at the next-day boundary", CheckOvernightStop),
    ("overnight stop resumes after the game becomes available", CheckOvernightStopWhenAvailable),
    ("failed renewal never delays a scheduled stop", CheckStopAfterFailedRenewal),
    ("a failed launch backs off only for the same scheduled recruitment", CheckPublishBackoffBoundary),
    ("overlap priority and invalid entries", CheckOverlap),
    ("publish, renew, stop, then switch", CheckLifecycle),
    ("renewal uses the reported remaining time and threshold", CheckRemainingTime),
    ("the next renewal is displayed only when it precedes the scheduled cutoff", CheckRenewalStatusAtCutoff),
    ("disabled or blocked scheduling avoids publication", CheckOwnership),
    ("a queued renewal or stop cannot operate on a replacement listing", CheckScheduledReplacement),
    ("enabling scheduling keeps a matching recruitment and manages its lifetime", CheckAdoptMatchingRecruitment),
    ("reload inspects a matching current listing before resuming renewal and cutoff", CheckReloadRecovery),
    ("reload waits for login and zoning and respects pause, alt and explicit start", CheckDeferredReload),
    ("reload leaves mismatched, interrupted and other characters' listings untouched", CheckReloadGuards),
    ("reload inspection cannot transfer to a later shift or replacement ID", CheckReloadBoundaries),
    ("a temporary missing ID cannot interrupt a live listing or authorize a queued action", CheckMissingListingId),
    ("a lost receipt is inspected under its original ID without replacing another listing", CheckLostReceipt),
    ("a missing ID backs off after timeout and never authorizes replacement on retry", CheckMissingIdBackoff),
    ("a lost ID at cutoff or pause requires a pinned read before the stop", CheckMissingIdAtStop),
    ("an outstanding ID check can finish and retry across the scheduled cutoff", CheckMissingIdAcrossCutoff),
    ("enabling scheduling replaces a different recruitment after its stop receipt", CheckReplaceDifferentRecruitment),
    ("timed-out reconciliation retries only the known recruitment", CheckRetryKnownReconciliation),
    ("unknown recruitment is only inspected after a reconciliation timeout", CheckInspectUnknownReconciliation),
    ("timed-out reconciliation leaves a changed listing or submitted action alone", CheckReconcileRetryGuards),
    ("enabling outside a scheduled slot leaves existing recruitment alone", CheckEnableOutsideSchedule),
    ("preset publishes independently and remains eligible for manual renewal", CheckPresetPublication),
    ("preset respects a current schedule and leaves existing listings alone", CheckPresetGuards),
    ("an unsubmitted preset yields immediately to a new scheduled slot", CheckPresetBeforeScheduledSlot),
    ("a submitted preset is acknowledged without claiming a new scheduled slot", CheckPresetReceiptAtScheduledSlot),
    ("manual renewal works without a schedule at exactly five minutes remaining", CheckManualAutoRenew),
    ("a fresh manual listing never opens a second window until the renewal check", CheckSilentManualStart),
    ("manual publishing while both switches are off never opens the board or editor", CheckManualFullyDisabled),
    ("a delayed countdown from the previous listing cannot reopen the board", CheckPreviousManualNotice),
    ("a passive notice updates the manual timer but cannot authorize a renewal", CheckManualNotice),
    ("a list packet cannot abandon a requested manual detail", CheckManualNoticeDuringQuery),
    ("a due manual check reuses its detail and rechecks the listing before renewal", CheckDueDetailReuse),
    ("ending a manual listing or turning renewal off clears the quiet timer", CheckManualQuietCancellation),
    ("a freshly replaced listing cancels a pending old renewal without opening the board", CheckManualReplacement),
    ("a submitted manual renewal allows delayed confirmation during withdrawal and accepts a new ID", CheckSubmittedManualWithdrawal),
    ("the plugin's own edit may temporarily withdraw the listing before submission", CheckManualEditorWithdrawal),
    ("a verified short-key change can precede the CN withdrawal message", CheckLiveShortKeyBeforeWithdrawal),
    ("a verified short-key change and withdrawal can arrive together", CheckLiveShortKeyWithWithdrawal),
    ("a real stop or replacement still supersedes a plugin-opened edit", CheckManualEditorGuards),
    ("replay the 299-second edit through withdrawal, delayed packets and a late editor", CheckManualEditReplay),
    ("a verified detail cannot override a different listing, owner, fresh timer or real end", CheckManualEditReplayGuards),
    ("a slow manual detail query does not cut off an edit or its receipt", CheckLateManualEditor),
    ("a requested manual receipt can load the owner, button and timer after the window", CheckManualReceiptLoading),
    ("manual timers are checked against the live CN minute label before use", CheckManualTimerDisplay),
    ("a manual withdrawal before submission cancels the open renewal", CheckUnsubmittedManualWithdrawal),
    ("a quick stop and restart between ticks invalidates both the old ID and its timer", CheckBetweenTickRestart),
    ("restarting at minute 30 leaves the original minute 55 deadline silent", CheckOriginalDeadline),
    ("a changed native key alone invalidates a queued edit even without an idle frame", CheckNativeKeyChange),
    ("a new notice supersedes a stale receipt and delayed previous IDs", CheckReplacementNotice),
    ("a late native key or pre-preset idle frame cannot erase a fresh server countdown", CheckLateNativeKey),
    ("a rising manual timer cancels queued and in-progress edits", CheckManualTimerRefresh),
    ("a five-minute signal checks the live detail before editing", CheckFiveMinuteSignal),
    ("an updated timer cancels pending scheduled renewal but preserves cutoff", CheckScheduledTimerRefresh),
    ("an overlong manual comment skips only its own renewal without repeated editor opens", CheckManualCommentOverflow),
    ("invalid manual countdowns cause a bounded retry instead of renewal", CheckManualInvalidCountdown),
    ("turning off manual renewal leaves the original recruitment running", CheckManualAutoRenewOptOut),
    ("a due schedule takes priority after a submitted manual renewal is acknowledged", CheckManualAutoRenewSchedulePriority),
    ("manual termination marks only the current occurrence", CheckManualEnd),
    ("overlapping manual interruptions block their own occurrences", CheckOverlappingManualEnds),
    ("manual interruption survives reload and edits across midnight", CheckManualEndAfterReload),
    ("explicit interrupt and resume control only the current slot", CheckInterruptAndResume),
    ("explicit interruption cancels an unsubmitted draft", CheckInterruptDraft),
    ("natural expiration resumes after an unavailable period", CheckNaturalExpiration),
    ("unrelated row removal keeps the active recruitment", CheckRowRemoval),
    ("schedule-only edits update renewal and cutoff without republishing", CheckScheduleMetadataEdit),
    ("a new cutoff preserves a pending publication and its pending repair", CheckPendingCutoffEdit),
    ("a lower threshold defers a queued renewal until the new threshold", CheckPendingThresholdEdit),
    ("extending a schedule cancels its unsubmitted stop", CheckExtendDuringStop),
    ("changing publication settings still replaces the current recruitment", CheckListingSettingsEdit),
    ("preview never requests publication", CheckPreview),
    ("preview immediately reports active recruitment and enabled automation", CheckPreviewGuards),
    ("native preview stops promptly when blocked or timed out", CheckPreviewWait),
    ("waiting draft expires without submission", CheckDraftBoundary),
    ("a definitively cancelled publish can resume while an unknown result stays guarded", CheckCancelledPublication),
    ("late acknowledgement is tracked and stopped", CheckPendingReceipt),
    ("stale recruitment detail must close before the next receipt query", CheckReceiptWaitsForClose),
    ("receipt mismatch reads are bounded and reset with the operation", CheckReceiptRetryLimit),
    ("a published scheduled recruitment repairs its confirmed listing in place", CheckRepairPublication),
    ("the same repair waits for fresh settings without another submission", CheckRepairWaitsForFreshReceipt),
    ("a mismatched scheduled renewal repairs the listing it already owns", CheckRepairRenewal),
    ("a failed repair is not retried and the exact mismatched listing stops at cutoff", CheckRepairFailure),
    ("an unsubmitted repair is cancelled at cutoff and the original listing is stopped", CheckRepairCutoff),
    ("a mismatch acknowledged after cutoff is stopped without repair", CheckLateMismatch),
    ("a repair never edits or stops a replacement listing", CheckRepairReplacement),
    ("a direct preset mismatch stays outside automatic repair", CheckPresetMismatch),
    ("switching characters and returning republishes the active slot instead of stalling", CheckSwitchCharacterDoesNotStallSlot),
    ("unverified publication preserves its reason across relog and clears when paused", CheckUnverifiedPublicationRetainsReasonAndClearsOnPause),
    ("selective comment rewrite minimizes edits across mixed blocked words", CheckSelectiveCommentFilterRewrite),
    ("schedule duration formatting handles same-day and overnight windows", CheckPlanDurationFormatting),
};

var failures = 0;
foreach (var (name, run) in checks)
{
    try
    {
        run();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failures++;
        Console.WriteLine($"FAIL {name}: {error.Message}");
    }
}
Console.WriteLine($"{checks.Length - failures}/{checks.Length} checks passed.");
return failures == 0 ? 0 : 1;

static void CheckPlainComment()
{
    True(PlainComment.IsValid("狩猎组队！S 级 / 22:00"), "Ordinary Chinese, punctuation, and spaces should pass unchanged.");
    True(PlainComment.IsValid(new string('猎', 64)), "Exactly 192 UTF-8 bytes should fit.");
    True(PlainComment.IsValid(new string('猎', 27) + new string('1', 40)), "A 67-character mixed Chinese/ASCII comment at 121 UTF-8 bytes should fit.");
    True(PlainComment.IsValid(new string('A', 192)), "A plaintext ASCII comment may fill the byte budget.");
    foreach (var input in new[] { "", "　", new string('猎', 64) + "A", new string('A', 193), "队\0伍", "队\n伍", "队\u0002伍",
                 "队\u202E伍", "队\u200B伍", "队\uE012伍", "队\uFFFD伍", "队\uD800伍", "组队🐈" })
        True(!PlainComment.IsValid(input), $"Unexpected accepted input: {Convert.ToHexString(System.Text.Encoding.Unicode.GetBytes(input))}");

    True(new Plan { Comment = "组队", RenewWhenRemainingMinutes = 0 }.Validate() is not null, "Zero remaining-time threshold should be rejected.");
    True(new Plan { Comment = "组队", RenewWhenRemainingMinutes = 60 }.Validate() is not null, "Remaining-time threshold outside the game budget should be rejected.");
    True(new Plan { Comment = "组队", Start = "7:0" }.Validate() is not null, "Minutes must have two digits.");
}

static void CheckGameGlyphs()
{
    const string text = "银泪湖\uE036发车，\uE036下一站水晶塔";
    HashSet<char> supported = ['\uE036', '\uE815'];
    True(PlainComment.IsValid(text, supported), "The native paw glyph should be accepted.");
    True(PlainComment.IsValid("狩猎 \uE815", supported), "A loaded CN-only native glyph should be accepted.");
    True(!PlainComment.IsValid("狩猎 \uE012", supported), "An unknown private-use symbol should be rejected.");
    True(!PlainComment.IsValid("狩猎\uE036\u0002", supported), "A native symbol must not allow a control payload alongside it.");
    True(PlainComment.IsValid(new string('\uE036', 64), supported), "Sixty-four native three-byte icons should fit exactly.");
    True(!PlainComment.IsValid(new string('\uE036', 64) + "X", supported), "The native glyphs count toward the UTF-8 byte limit.");

    var saved = Window("20:00", "21:00", text);
    var restored = System.Text.Json.JsonSerializer.Deserialize<Plan>(System.Text.Json.JsonSerializer.Serialize(saved));
    Equal(text, restored?.Comment, "The config roundtrip must preserve the Unicode codepoints.");
    Equal(text, Schedule.Current([saved], Beijing(20, 0), supported)?.Plan.Comment, "The scheduler must use the same allowlist as the editor.");
    True(Schedule.Current([saved], Beijing(20, 0)) is null, "A missing native font should not authorize an unverified private-use glyph.");

    var game = new TestGame();
    var runner = new RecruitmentRunner(game, supported);
    runner.Preview(saved, Beijing(20, 0));
    runner.Tick([saved], false, Beijing(20, 0));
    var preview = game.Calls.Single();
    Equal(text, preview.Plan.Comment, "Native preview must receive the original glyphs.");
    True(preview.Kind == ActionKind.Preview && !preview.MaySubmit, "Preview must not publish the sample.");
}

static void CheckCommentFilterSpans()
{
    const string original = "*开敏感和测试尾\uE036";
    HashSet<char> allowed = ['\uE036'];
    foreach (var maskReplacement in new[] { "*", "**", "******" })
    {
        string Mask(string text) => text.Replace("敏感", maskReplacement).Replace("测试", maskReplacement);
        var result = RecruitmentCommentFilter.Analyze(original, allowed, Mask);
        True(result.Available && result.Error is null, "A recognized game masking result should be available.");
        True(result.Highlights.Select(span => (span.Start, span.Length)).SequenceEqual([(2, 2), (5, 2)]),
            "Highlight only blocked words, even when the game's asterisk count differs from their lengths.");
        var published = result.PublishText!;
        True(published.StartsWith("*开") && published.Contains('和') && published.EndsWith("尾\uE036"),
            "Preserve the player's literal asterisk, unfiltered text, and allowed glyph outside the affected segments.");
        Equal(published, Mask(published), "Any replacement must pass the same game check again.");
    }
}

static void CheckCommentFilterLimits()
{
    const string rejectedWord = "敏感";
    HashSet<char> allowed = [];
    var prefix = new string('甲', 62);
    var original = prefix + rejectedWord;
    string Mask(string text) => text.Replace(rejectedWord, "**");
    Equal(PlainComment.MaxBytes, PlainComment.ByteCount(original), "The original covers the full native UTF-8 budget.");
    var result = RecruitmentCommentFilter.Analyze(original, allowed, Mask);
    True(result.PublishText is null && result.Error?.Contains("192") == true && result.Highlights.Single().Start == 62,
        "Never replace a blocked word with stars when inserting punctuation exceeds the byte budget.");

    var unavailable = RecruitmentCommentFilter.Analyze(original, allowed, _ => null);
    True(!unavailable.Available && unavailable.Highlights.Count == 0, "Unavailable checks must not invent matches.");
    Equal(original, unavailable.PublishText, "Preserve the original when the client filter is unavailable.");

    const string unfixable = "开敏感尾";
    var rejected = RecruitmentCommentFilter.Analyze(unfixable, allowed, text => text == unfixable ? "开**尾" : "仍被拒绝");
    True(rejected.Available && rejected.PublishText is null && rejected.Error is not null && rejected.Highlights.Count == 1,
        "Keep the highlight and report the error if every replacement still fails native verification.");
}

static void CheckPunctuationOnly()
{
    HashSet<char> glyphs = ['\uE036'];
    const string input = "*模拟\uE036测试19:00";
    static string Mask(string text) => text.Replace("模拟", "**").Replace("测试", "**").Replace("测.试", "***");
    var result = RecruitmentCommentFilter.Analyze(input, glyphs, Mask);
    Equal("*模·拟\uE036测·试19:00", result.PublishText, "Fall back to another visible symbol and preserve all other text.");
    Equal(2, result.Highlights.Count, "Both original words should be red.");
    var again = RecruitmentCommentFilter.Analyze(result.PublishText!, glyphs, Mask);
    True(again.PublishText == result.PublishText && again.Highlights.Count == 0, "Do not add punctuation twice.");
    var limited = RecruitmentCommentFilter.Analyze(input, glyphs, Mask, t => !t.Contains('·'));
    Equal("*模-拟\uE036测-试19:00", limited.PublishText, "A different separator can fit when one wraps.");
    var mixed = RecruitmentCommentFilter.Analyze("模拟和测试", glyphs,
        text => Mask(text).Replace("模·拟", "***").Replace("模-拟", "***"));
    Equal("模.拟和测·试", mixed.PublishText, "Different words can require different separators.");
}

static void CheckFailedRewrite()
{
    HashSet<char> allowed = [];
    var single = RecruitmentCommentFilter.Analyze("集合", allowed, text => text.Replace("集", "*"));
    True(single.Highlights.Single() == new CommentHighlight(0,1) && single.PublishText is null && single.Error is not null,
        "A single blocked character cannot be split.");
    var tooLong = RecruitmentCommentFilter.Analyze("测试", allowed, text => text.Replace("测试", "**"), _ => false);
    True(tooLong.PublishText is null && tooLong.Error!.Contains("2 行"), "Reject every candidate that wraps to three lines.");
    var lost = RecruitmentCommentFilter.Analyze("测试", allowed, text => text == "测试" ? "**" : null);
    True(lost.PublishText is null && !lost.Available && lost.Highlights.Count == 1, "A lost verification must not publish.");
    var calls = 0;
    var reject = RecruitmentCommentFilter.Analyze("测试和测试和测试和测试", allowed, text =>
    {
        calls++;
        return text.Replace("测试", "**").Replace("测.试", "***").Replace("测·试", "***").Replace("测-试", "***");
    });
    True(reject.PublishText is null && calls <= 17, "No unbounded native work or asterisk substitution.");
}

static void CheckPrompt()
{
    const string example = "确定要以“跨服小队”形式进行下列任务的招募吗？\n·怪物狩猎\n\n此类任务无法使用跨服小队参加，\n建议在任务开始前将队伍转换为“服务器内小队”。\n※可以在快捷指令“小队”的“小队队员”中将小队变为服务器内小队。";
    True(RecruitmentPrompt.IsCrossWorldHunt(example), "The game's complete rendered hunt warning should match.");
    True(!RecruitmentPrompt.IsCrossWorldHunt(example.Replace("怪物狩猎", "危命任务")), "Other categories must never be auto-confirmed.");
    True(!RecruitmentPrompt.IsCrossWorldHunt(example + "\n确定要解散队伍吗？"), "An extra action in the prompt must prevent auto-confirmation.");
    True(!RecruitmentPrompt.IsCrossWorldHunt("确定要解散队伍吗？"), "Unrelated game dialogs must be ignored.");
}

static void CheckLateConfirmation()
{
    const string prompt = "确定要以“跨服小队”形式进行下列任务的招募吗？\r\n·怪物狩猎\r\n\r\n此类任务无法使用跨服小队参加，\r\n建议在任务开始前将队伍转换为“服务器内小队”。\r\n※可以在快捷指令“小队”的“小队队员”中将小队变为服务器内小队。";
    foreach (var stage in Enum.GetValues<RecruitmentStage>())
    {
        var waiting = stage is RecruitmentStage.Result or RecruitmentStage.ReceiptBoard or RecruitmentStage.ReceiptDetail;
        var pending = RecruitmentConfirmation.Pending(stage, true, true, false);
        Equal(waiting, pending, $"Unexpected confirmation eligibility during {stage}.");
        True(!RecruitmentConfirmation.Pending(stage, false, true, false), "Do not touch user-opened prompts.");
        True(!RecruitmentConfirmation.Pending(stage, true, false, false), "Local parties cannot confirm a hunt.");
        True(!RecruitmentConfirmation.Pending(stage, true, true, true), "Never send the same answer twice.");
        foreach (var action in Enum.GetValues<ActionKind>())
        {
            var allowed = waiting && action is ActionKind.RenewManual or ActionKind.Renew or ActionKind.Publish or ActionKind.Repair;
            Equal(allowed ? DialogResponse.Confirm : DialogResponse.Wait,
                RecruitmentConfirmation.Decide(action, pending, true, false, prompt, true), $"Prompt during {stage}/{action}.");
            Equal(allowed ? DialogResponse.Cancel : DialogResponse.Wait,
                RecruitmentConfirmation.Decide(action, pending, true, false, prompt, false), "A stopped shift must not submit.");
        }
    }
    Equal(DialogResponse.Wait, RecruitmentConfirmation.Decide(ActionKind.RenewManual, true, false, false, prompt, true),
        "Changing character invalidates confirmation.");
    Equal(DialogResponse.Wait, RecruitmentConfirmation.Decide(ActionKind.RenewManual, true, true, true, prompt, true),
        "Never choose between simultaneous dialogs.");
    foreach (var text in new[] { null, "", prompt.Replace("怪物狩猎", "危命任务"), prompt + "确定要解散队伍吗？" })
        Equal(DialogResponse.Wait, RecruitmentConfirmation.Decide(ActionKind.RenewManual, true, true, false, text, true),
            "Only the complete rendered warning is accepted.");
}

static void CheckHuntRenumbering()
{
    var before = new HuntRenewal(5, 81, 0, 999, 1, "招募\uE036"u8.ToArray(), 300);
    var after = before with { Listing = 0x1_0000_0051, Seconds = 3590, Comment = before.Comment.ToArray() };
    foreach (var kind in Enum.GetValues<ActionKind>())
        Equal(kind is ActionKind.Renew or ActionKind.RenewManual, before.MatchesReplacement(kind, true, true, 81, after),
            "Only submitted renewals can change numbers.");
    True(!before.MatchesReplacement(ActionKind.RenewManual, false, true, 81, after), "Missing confirmation.");
    True(!before.MatchesReplacement(ActionKind.RenewManual, true, false, 81, after), "Pre-confirmation snapshot.");
    True(!before.MatchesReplacement(ActionKind.RenewManual, true, true, 82, after), "Different original number.");
    HuntRenewal?[] invalid = [null, after with { Character = 6 }, after with { Listing = 0 }, after with { Listing = 81 },
        after with { Seconds = 0 }, after with { Seconds = 310 }, after with { Seconds = 3601 }, after with { Duty = 2 },
        after with { JoinFlags = 3 }, after with { ItemLevel = 888 }, after with { Comment = "招募"u8.ToArray() }];
    foreach (var other in invalid)
        True(!before.MatchesReplacement(ActionKind.RenewManual, true, true, 81, other), "Do not take over another listing.");
}

static void CheckCategories()
{
    string[] expected = ["无", "随机任务", "迷宫挑战", "行会令", "讨伐歼灭战", "大型任务", "高难度任务", "对战",
        "金碟游乐场", "危命任务", "寻宝", "怪物狩猎", "采集活动", "深层迷宫", "特殊场景探索", "特殊迷宫探索"];
    True(RecruitmentCategories.InGameOrder.Select(entry => entry.Name).SequenceEqual(expected), "The native CN editor should supply all sixteen labels in order.");
    Equal(Enum.GetValues<RecruitmentCategory>().Length, RecruitmentCategories.InGameOrder.Select(entry => entry.Category).Distinct().Count(),
        "The native list should include every supported category exactly once.");
    Equal(11, RecruitmentCategories.Index(RecruitmentCategory.Hunt), "The 0.1.0 hunt configuration must still write native category index 11.");
}

static void CheckDefaultScope()
{
    Equal(RecruitmentScope.CrossWorld, new Plan().Scope, "A new schedule should default to Cross-world Party.");
    var existing = System.Text.Json.JsonSerializer.Deserialize<Plan>("""{"Scope":0}""");
    Equal(RecruitmentScope.World, existing?.Scope, "The old saved value 0 should still mean World only.");
}

static void CheckMinimumItemLevelConfig()
{
    var existing = System.Text.Json.JsonSerializer.Deserialize<Plan>("""{"Comment":"狩猎组队"}""")!;
    Equal<int?>(null, existing.MinimumItemLevel, "A saved plan without the setting should keep the game's native default.");
    Equal<int?>(null, new Plan().MinimumItemLevel, "A new plan should follow the native setting by default.");

    foreach (var minimum in new int?[] { null, 0, 1, 750, 999 })
    {
        var plan = existing with { MinimumItemLevel = minimum };
        True(plan.Validate() is null, $"The item-level setting {minimum} should pass validation.");
        var saved = System.Text.Json.JsonSerializer.Serialize(plan);
        var restored = System.Text.Json.JsonSerializer.Deserialize<Plan>(saved)!;
        Equal(minimum, restored.MinimumItemLevel, "Saving must distinguish a native default from an explicit no-minimum value.");
        Equal(plan, Schedule.Current([restored], Beijing(20, 0))?.Plan, "The scheduler must keep the saved item-level setting.");
    }

    foreach (var minimum in new[] { -1, 1000 })
    {
        var plan = existing with { MinimumItemLevel = minimum };
        True(plan.Validate() is not null, $"The item-level setting {minimum} should be rejected.");
        True(Schedule.Current([plan], Beijing(20, 0)) is null, "An invalid item-level setting must prevent scheduling.");
    }
}

static void CheckMinimumItemLevelActions()
{
    var restricted = Window("20:00", "21:00") with { MinimumItemLevel = 750 };
    var unrestricted = Window("21:00", "22:00") with { MinimumItemLevel = 0 };
    Plan[] plans = [restricted, unrestricted];
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var start = Beijing(20, 0);

    runner.Preview(restricted, start);
    runner.Tick(plans, false, start);
    Equal((ActionKind.Preview, (int?)750), (game.Calls[0].Kind, game.Calls[0].Plan.MinimumItemLevel),
        "The preview must pass the positive minimum to the native editor.");

    TickTwice(runner, plans, true, start.AddSeconds(1));
    Equal((ActionKind.Publish, (int?)750), (game.Calls[1].Kind, game.Calls[1].Plan.MinimumItemLevel),
        "Scheduled publication must use the same minimum.");
    game.State = game.State with { SecondsRemaining = 600 };
    TickTwice(runner, plans, true, Beijing(20, 50));
    Equal((ActionKind.Renew, (int?)750), (game.Calls[2].Kind, game.Calls[2].Plan.MinimumItemLevel),
        "Scheduled renewal must carry the restriction forward.");

    var cutoff = Beijing(21, 0);
    TickTwice(runner, plans, true, cutoff);
    TickTwice(runner, plans, true, cutoff.AddSeconds(1));
    Equal((ActionKind.Publish, (int?)0), (game.Calls[^1].Kind, game.Calls[^1].Plan.MinimumItemLevel),
        "The next template must explicitly clear the preceding minimum.");
}

static void CheckBeastmasterLockConfig()
{
    var legacy = System.Text.Json.JsonSerializer.Deserialize<Plan>("""{"Comment":"狩猎组队"}""")!;
    Equal<bool?>(null, legacy.LockBeastmaster, "Legacy templates without the option should defer to native role settings.");
    Equal<bool?>(null, new Plan().LockBeastmaster, "An ordinary new plan should also defer to native role settings.");

    foreach (var locked in new bool?[] { null, false, true })
    {
        var plan = legacy with { LockBeastmaster = locked };
        var restored = System.Text.Json.JsonSerializer.Deserialize<Plan>(System.Text.Json.JsonSerializer.Serialize(plan))!;
        Equal(locked, restored.LockBeastmaster, "Saved templates must distinguish inherited role settings, explicit unlock, and Beastmaster lock.");
        True(restored.Validate() is null, "The role preference must not invalidate a correctly configured template.");
    }
}

static void CheckScheduledBeastmasterLock()
{
    var configured = Window("20:00", "21:00") with { LockBeastmaster = true };
    var locked = System.Text.Json.JsonSerializer.Deserialize<Plan>(System.Text.Json.JsonSerializer.Serialize(configured))!;
    var unlocked = Window("21:00", "22:00") with { LockBeastmaster = false };
    Plan[] plans = [locked, unlocked];
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var start = Beijing(20, 0);

    runner.Preview(locked, start);
    runner.Tick(plans, false, start);
    TickTwice(runner, plans, true, start.AddSeconds(1));
    game.State = game.State with { SecondsRemaining = 600 };
    TickTwice(runner, plans, true, Beijing(20, 50));
    TickTwice(runner, plans, true, Beijing(21, 0));
    TickTwice(runner, plans, true, Beijing(21, 0, seconds: 1));

    (ActionKind, bool?)[] expected =
    [
        (ActionKind.Preview, true),
        (ActionKind.Publish, true),
        (ActionKind.Renew, true),
        (ActionKind.Stop, true),
        (ActionKind.Publish, false)
    ];
    True(game.Calls.Select(call => (call.Kind, call.Plan.LockBeastmaster)).SequenceEqual(expected),
        "A saved schedule must keep the checked lock through preview, publication, renewal and stop, then honor the next schedule's unchecked setting.");
}

static void CheckUnlockRecruitmentVacancies()
{
    const ulong beastmasterOnly = 1UL << 32;
    ulong[] slots = [4, 8, 16, 0, ulong.MaxValue, beastmasterOnly, beastmasterOnly | 2, 32];
    ulong[] members = [100, 101, 0, 0, 0, 0, 0, 0];
    ulong[] expected = [4, 8, ulong.MaxValue, 0, ulong.MaxValue, beastmasterOnly, ulong.MaxValue, ulong.MaxValue];

    True(RecruitmentSlotPolicy.UnlockVacancies(slots, members, 1, 8, beastmasterOnly), "Restricted, vacant slots should be opened.");
    True(slots.SequenceEqual(expected), "Preserve the leader, occupied slot, disabled slot, existing unrestricted slot and Beastmaster-only slot.");
    True(!RecruitmentSlotPolicy.UnlockVacancies(slots, members, 1, 8, beastmasterOnly), "A second pass should change nothing.");
}

static void CheckUnlockRecruitmentLayout()
{
    const ulong beastmasterOnly = 1UL << 32;
    ulong[] initial = [4, 8, 16, 32, 64, 128, 256, 512, 1024];
    ulong[] members = new ulong[initial.Length];
    var slots = initial.ToArray();

    True(!RecruitmentSlotPolicy.UnlockVacancies(slots, members, 3, 8, beastmasterOnly), "Alliance slot storage must be left alone.");
    True(!RecruitmentSlotPolicy.UnlockVacancies(slots, members, 1, 1, beastmasterOnly), "A group of one cannot have vacant recruitment slots.");
    True(!RecruitmentSlotPolicy.UnlockVacancies(slots, members, 1, 9, beastmasterOnly), "Reject a layout wider than a normal party.");
    True(!RecruitmentSlotPolicy.UnlockVacancies(slots.AsSpan(0, 3), members, 1, 4, beastmasterOnly), "A truncated slot span must not be partially changed.");
    True(!RecruitmentSlotPolicy.UnlockVacancies(slots, members.AsSpan(0, 3), 1, 4, beastmasterOnly), "A truncated owner span must not be partially changed.");
    True(slots.SequenceEqual(initial), "Rejected layouts must keep every original mask.");

    True(RecruitmentSlotPolicy.UnlockVacancies(slots, members, 1, 2, beastmasterOnly), "A valid shorter party may still have a restricted vacancy.");
    Equal(ulong.MaxValue, slots[1], "Open the only active vacancy in a two-person layout.");
    Equal(initial[0], slots[0], "Preserve the leader even when no content ID is yet populated.");
    True(slots.Skip(2).SequenceEqual(initial.Skip(2)), "Do not change masks reserved for slots outside the active party.");
}

static void CheckScheduleTime()
{
    var plan = Window("20:00", "21:00");
    True(Schedule.Current([plan], Beijing(19, 59)) is null, "Should not begin early.");
    Equal(plan, Schedule.Current([plan], Beijing(20, 0).ToUniversalTime())?.Plan, "The UTC timestamp must be interpreted in Beijing time.");
    True(Schedule.Current([plan], Beijing(21, 0)) is null, "End time must be exclusive.");
}

static void CheckFlexibleTimes()
{
    foreach (var start in new[] { "4:00", "04:00", "4：00", "04：00" })
    {
        var plan = Window(start, "5：30");
        True(plan.Validate() is null, $"{start} should pass the editor validation.");
        Equal("04:00", plan.NormalizeTimes().Start, "Saving should store a two-digit hour and an ASCII colon.");
        Equal("05:30", plan.NormalizeTimes().End, "The end time should be normalized as well.");
        Equal(plan, Schedule.Current([plan], Beijing(4, 0))?.Plan, "Stored flexible times should start at the same minute.");
        True(Schedule.Current([plan], Beijing(5, 30)) is null, "The exact end minute should remain exclusive.");
    }

    var overnight = Window("22：00", "4:00");
    True(overnight.EndsNextDay(), "Flexible times should still detect overnight recruitment.");
    Equal(overnight, Schedule.Current([overnight], Beijing(3, 59, day: 6))?.Plan, "Recruitment should continue across midnight.");
    True(Schedule.Current([overnight], Beijing(4, 0, day: 6)) is null, "Recruitment should end at 04:00 the next day.");
    True(Window("4：00", "04:00").Validate() is not null, "Equivalent start and end inputs still describe an invalid window.");
}

static void CheckMidnight()
{
    var recurring = Window("23:45", "00:15");
    True(Schedule.Current([recurring], Beijing(23, 44, seconds: 59)) is null, "An overnight schedule must not start before its evening start.");
    var beforeMidnight = Schedule.Current([recurring], Beijing(23, 59));
    var afterMidnight = Schedule.Current([recurring], Beijing(0, 0, day: 6));
    Equal(beforeMidnight, afterMidnight, "Midnight must preserve the current occurrence.");
    Equal(Beijing(23, 45), afterMidnight?.Start, "The early-morning occurrence should retain the previous day's start.");
    Equal(Beijing(0, 15, day: 6), afterMidnight?.End, "The end should be on the following calendar day.");
    Equal(afterMidnight, Schedule.Current([recurring], Beijing(0, 14, day: 6, seconds: 59)), "The plan should still be active just before its next-day end.");
    True(Schedule.Current([recurring], Beijing(0, 15, day: 6)) is null, "Exact midnight-spanning end must remain exclusive.");
    var nextDay = Schedule.Current([recurring], Beijing(23, 45, day: 6));
    Equal(recurring, nextDay?.Plan, "The plan should repeat at the same start time the following evening.");
    Equal(Beijing(0, 15, day: 7), nextDay?.End, "The repeated occurrence should get a new next-day end.");
}

static void CheckOvernightStop()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("23:45", "00:15");
    TickTwice(runner, [plan], true, Beijing(23, 45));
    Equal(ActionKind.Publish, game.Calls.Single().Kind, "The evening occurrence should publish at its start time.");
    var listingId = game.State.ListingId;

    TickTwice(runner, [plan], true, Beijing(0, 0, day: 6));
    TickTwice(runner, [plan], true, Beijing(0, 14, day: 6, seconds: 59));
    Equal(1, game.Calls.Count, "Crossing midnight should leave the same recruitment active until the scheduled end.");
    Equal(listingId, game.State.ListingId, "The original evening listing should remain in place.");

    game.State = game.State with { SecondsRemaining = 5 };
    var cutoff = Beijing(0, 15, day: 6);
    runner.Tick([plan], true, cutoff);
    True(runner.IsBusy, "Stopping should be queued on the first tick at the exact scheduled end.");
    runner.Tick([plan], true, cutoff.AddMilliseconds(250));
    Equal((ActionKind.Stop, listingId), (game.Calls[1].Kind, game.Calls[1].ListingId), "The cutoff must stop the original listing even when renewal is due.");
    True(!runner.HasListing && !runner.IsBusy && !game.State.Recruiting, "The stop receipt must clear the tracked listing.");

    TickTwice(runner, [plan], true, cutoff.AddSeconds(1));
    Equal(2, game.Calls.Count, "The ended occurrence must remain closed for the rest of its window.");
}

static void CheckOvernightStopWhenAvailable()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("23:50", "00:10");
    TickTwice(runner, [plan], true, Beijing(23, 50));
    var listingId = game.State.ListingId;

    game.State = game.State with { CanOperate = false, SecondsRemaining = 15, WaitReason = "正在切换区域" };
    var cutoff = Beijing(0, 10, day: 6);
    TickTwice(runner, [plan], true, cutoff);
    True(runner.HasListing, "A temporary game restriction must retain ownership of the overdue listing.");
    True(runner.Status.Contains("正在切换区域") && runner.Status.Contains("结束招募"), "An overdue stop should show the actual restriction and the pending action.");
    Equal(1, game.Calls.Count, "The game should receive no request while it cannot operate.");

    game.State = game.State with { CanOperate = true };
    TickTwice(runner, [plan], true, cutoff.AddSeconds(3));
    Equal((ActionKind.Stop, listingId), (game.Calls[1].Kind, game.Calls[1].ListingId), "The first available operation after cutoff must stop the overdue listing.");
    True(!runner.HasListing && !game.State.Recruiting, "Ending should complete once the game becomes available.");
}

static void CheckStopAfterFailedRenewal()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("23:45", "00:15");
    TickTwice(runner, [plan], true, Beijing(23, 45));
    var listingId = game.State.ListingId;
    var cutoff = Beijing(0, 15, day: 6);

    game.State = game.State with { SecondsRemaining = 20 };
    game.OnAdvance = (_, _) => Progress.Blocked;
    TickTwice(runner, [plan], true, cutoff.AddSeconds(-5));
    Equal(ActionKind.Renew, game.Calls[1].Kind, "The simulated failure should be a renewal attempted before the cutoff.");
    True(runner.HasListing && !runner.IsBusy, "A failed renewal should leave the original listing under management.");
    game.OnAdvance = null;

    runner.Tick([plan], true, cutoff);
    True(runner.IsBusy, "The exact cutoff should queue a stop despite the renewal retry delay.");
    runner.Tick([plan], true, cutoff.AddMilliseconds(250));
    Equal((ActionKind.Stop, listingId), (game.Calls[2].Kind, game.Calls[2].ListingId), "Ending the original listing takes precedence over any renewal retry.");
    True(!runner.HasListing && !game.State.Recruiting, "The overdue listing should be gone after the stop completes.");
}

static void CheckPublishBackoffBoundary()
{
    var game = new TestGame { OnAdvance = (_, _) => Progress.Blocked };
    var runner = new RecruitmentRunner(game);
    var first = Window("23:00", "00:00");
    var second = Window("00:00", "01:00");
    Plan[] plans = [first, second];
    var cutoff = Beijing(0, 0, day: 6);

    TickTwice(runner, plans, true, cutoff.AddSeconds(-5));
    game.OnAdvance = null;
    TickTwice(runner, plans, true, cutoff.AddSeconds(-1));
    Equal(first, game.Calls.Single().Plan, "The failed slot must observe its own retry delay.");
    TickTwice(runner, plans, true, cutoff);
    Equal(2, game.Calls.Count, "The next slot must not inherit the previous failure's delay.");
    Equal((ActionKind.Publish, second), (game.Calls[^1].Kind, game.Calls[^1].Plan),
        "Consecutive slots with identical text still have separate launch attempts.");
}

static void CheckOverlap()
{
    var early = Window("20:00", "21:30", "较早");
    var latest = Window("20:30", "21:00", "较晚");
    var same = latest with { Comment = "同时间" };
    var disabled = Window("20:45", "22:00", "已停用") with { Enabled = false };
    var invalid = latest with { Comment = "\n" };
    Equal(latest, Schedule.Current([early, latest, same, disabled, invalid], Beijing(20, 50))?.Plan, "Latest start wins, then list order breaks ties.");
    Equal(early, Schedule.Current([early, latest], Beijing(21, 0))?.Plan, "An overlapping older valid period should resume once the later one ends.");
}

static void CheckLifecycle()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var first = Window("20:00", "21:00", "狩猎一");
    var second = Window("21:00", "22:00", "狩猎二") with { Scope = RecruitmentScope.CrossWorld };
    Plan[] plans = [first, second];
    runner.Tick(plans, true, Beijing(19, 59));
    True(!runner.IsBusy, "Before the plan begins, no native action should start.");
    TickTwice(runner, plans, true, Beijing(20, 0));
    True(runner.HasListing, "A returned listing should be tracked.");
    game.State = game.State with { SecondsRemaining = 601 };
    TickTwice(runner, plans, true, Beijing(20, 52));
    Equal(1, game.Calls.Count, "The reported duration over ten minutes must defer renewal.");
    game.State = game.State with { SecondsRemaining = 600 };
    TickTwice(runner, plans, true, Beijing(20, 53));
    Equal(ActionKind.Renew, game.Calls[1].Kind, "Renew via the existing listing.");
    Equal(game.Calls[0].Plan, game.Calls[1].Plan, "Renewal must use the same template.");
    True(game.Calls[1].ListingId > uint.MaxValue, "Renewal must preserve the native 64-bit ID of the listing being edited.");
    game.State = game.State with { SecondsRemaining = 15 };
    TickTwice(runner, plans, true, Beijing(21, 0));
    True(!runner.HasListing, "Previous listing must be closed at the shared boundary.");
    Equal(ActionKind.Stop, game.Calls[2].Kind, "End the current listing before starting the next one.");
    TickTwice(runner, plans, true, Beijing(21, 0, seconds: 1));
    Equal((ActionKind.Publish, second), (game.Calls[3].Kind, game.Calls[3].Plan), "Publish with the next template and scope.");
}

static void CheckRemainingTime()
{
    var game = new TestGame { NextSecondsRemaining = null };
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "23:00") with { RenewWhenRemainingMinutes = 5 };
    TickTwice(runner, [plan], true, Beijing(20, 0));
    game.State = game.State with { SecondsRemaining = null };
    TickTwice(runner, [plan], true, Beijing(20, 58));
    Equal(1, game.Calls.Count, "Unknown native duration must not trigger renewal based on an assumed countdown.");
    game.State = game.State with { SecondsRemaining = 301 };
    TickTwice(runner, [plan], true, Beijing(20, 59));
    Equal(1, game.Calls.Count, "301 seconds is above the custom five-minute limit.");
    game.NextSecondsRemaining = 3600;
    game.State = game.State with { SecondsRemaining = 300 };
    TickTwice(runner, [plan], true, Beijing(21, 0));
    Equal(ActionKind.Renew, game.Calls[^1].Kind, "The exact custom threshold triggers renewal.");
    Equal((uint?)3600, game.State.SecondsRemaining, "The mock game returned a fresh countdown.");
    TickTwice(runner, [plan], true, Beijing(21, 1));
    Equal(2, game.Calls.Count, "The refreshed expiration must not trigger an immediate second renewal.");
}

static void CheckRenewalStatusAtCutoff()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("23:00", "00:10");
    TickTwice(runner, [plan], true, Beijing(23, 20));
    var now = Beijing(23, 40);
    foreach (var seconds in new uint[] { 2401, 2400, 2399 })
    {
        game.State = game.State with { SecondsRemaining = seconds };
        runner.Tick([plan], true, now);
        True(runner.Status.Contains("00:10"), "The next-day cutoff must remain visible.");
        Equal(seconds < 2400, runner.Status.Contains("续期"), "Only a renewal strictly before cutoff should be shown.");
    }
    Equal(1, game.Calls.Count, "Reading the status must leave the live listing alone.");
}

static void CheckOwnership()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:30");
    var now = Beijing(20, 0);
    TickTwice(runner, [plan], false, now);
    True(!runner.IsBusy && game.Calls.Count == 0, "A disabled schedule cannot start.");
    game.State = game.State with { Recruiting = true, ListingId = 808 };
    TickTwice(runner, [plan], true, now);
    True(!runner.IsBusy && game.Calls.Count == 0, "Ordinary enabled ticks must not stop or edit an external listing.");
    game.State = game.State with { ListingId = 0 };
    TickTwice(runner, [plan], true, now);
    True(!runner.IsBusy && game.Calls.Count == 0, "The live recruiting flag also protects before a listing ID exists.");
    game.State = game.State with { Recruiting = false, CanOperate = false };
    TickTwice(runner, [plan], true, now);
    True(!runner.IsBusy && game.Calls.Count == 0, "Blocked client state must defer the request.");
    game.State = game.State with { CanOperate = true };
    TickTwice(runner, [plan], true, now);
    TickTwice(runner, [plan], false, now.AddSeconds(1));
    Equal(ActionKind.Stop, game.Calls[^1].Kind, "Pausing scheduling still stops a tracked listing.");
}

static void CheckScheduledReplacement()
{
    foreach (var due in new[] { Beijing(20, 50), Beijing(21, 0) })
    {
        var game = new TestGame();
        var runner = new RecruitmentRunner(game);
        var plan = Window("20:00", "21:00");
        TickTwice(runner, [plan], true, Beijing(20, 0));
        game.State = game.State with { SecondsRemaining = 600 };
        runner.Tick([plan], true, due);
        True(runner.IsBusy, "The threshold or cutoff must queue an action for the owned listing.");
        game.State = game.State with { ListingId = 999, SecondsRemaining = 3600 };
        TickTwice(runner, [plan], true, due.AddSeconds(1));
        Equal(ActionKind.Publish, game.Calls.Single().Kind, "Never dispatch an old listing's action after the ID changes.");
        True(!runner.HasListing && !runner.IsBusy && game.State is { Recruiting: true, ListingId: 999 },
            "The replacement must keep running independently.");
    }
}

static void CheckAdoptMatchingRecruitment()
{
    const ulong existingListingId = 0x1_0000_0080;
    var game = new TestGame();
    game.State = game.State with { Recruiting = true };
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00") with { RenewWhenRemainingMinutes = 5 };
    var now = Beijing(20, 0);

    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.Reconcile, plan, mock.State.Character), (call.Kind, call.Plan, call.Character),
            "Explicit enable should inspect the existing recruitment against the current plan.");
        mock.State = mock.State with { ListingId = existingListingId, SecondsRemaining = 301 };
        return Progress.Done;
    };
    runner.RequestReconciliation(game.State.Character);
    TickTwice(runner, [plan], true, now);
    True(runner.HasListing && !runner.IsBusy, "A matching recruitment should become tracked after the verification receipt.");
    Equal(ActionKind.Reconcile, game.Calls.Single().Kind, "A matching recruitment must stay live without another publication.");
    Equal(existingListingId, game.State.ListingId, "Adoption must preserve the existing native 64-bit listing ID.");

    game.OnAdvance = null;
    game.State = game.State with { SecondsRemaining = null };
    TickTwice(runner, [plan], true, now.AddMilliseconds(500));
    Equal(1, game.Calls.Count, "The adopted countdown is still above the five-minute renewal threshold.");

    TickTwice(runner, [plan], true, now.AddSeconds(2));
    Equal((ActionKind.Renew, plan, existingListingId), (game.Calls[1].Kind, game.Calls[1].Plan, game.Calls[1].ListingId),
        "Renewal must use the verified ID and countdown even if a later native read has no timer.");
    var renewedListingId = game.State.ListingId;

    TickTwice(runner, [plan], true, Beijing(21, 0));
    Equal((ActionKind.Stop, renewedListingId), (game.Calls[2].Kind, game.Calls[2].ListingId),
        "The adopted recruitment must end at the scheduled cutoff using the renewed ID.");
    True(!runner.HasListing && !game.State.Recruiting, "The plan and native recruitment should both be closed at cutoff.");
}

static void CheckReloadRecovery()
{
    const ulong listingId = 0x1_0000_0888;
    var game = new TestGame { State = new(5, 0, true, true) };
    var plan = Window("23:00", "01:00", "跨夜狩猎") with { MinimumItemLevel = 888, LockBeastmaster = true };
    var runner = new RecruitmentRunner(game, restoreCharacter: 5);
    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.Reconcile, plan, false), (call.Kind, call.Plan, call.MaySubmit),
            "Reload must only inspect the current character's complete scheduled settings.");
        mock.State = mock.State with { ListingId = listingId, SecondsRemaining = 601 };
        return Progress.Done;
    };
    TickTwice(runner, [plan], true, Beijing(0, 15));
    True(runner.HasListing && game.Calls.Count == 1, "Adopt the verified listing without republishing.");
    game.OnAdvance = null;
    game.State = game.State with { SecondsRemaining = 600 };
    TickTwice(runner, [plan], true, Beijing(0, 15, seconds: 1));
    Equal((ActionKind.Renew, listingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId), "Renew the adopted listing.");
    var renewedId = game.State.ListingId;
    TickTwice(runner, [plan], true, Beijing(1, 0));
    Equal((ActionKind.Stop, renewedId), (game.Calls[^1].Kind, game.Calls[^1].ListingId), "Stop it at the overnight cutoff.");
}

static void CheckDeferredReload()
{
    var plan = Window("20:00", "21:00");
    var now = Beijing(20, 0);
    foreach (var scenario in new[] { "login", "zoning", "pause", "alternate", "start" })
    {
        var game = new TestGame { State = default };
        var runner = new RecruitmentRunner(game, restoreCharacter: 5);
        TickTwice(runner, [plan], false, now);
        if (scenario == "pause")
            runner.RequestReconciliation(0);
        if (scenario == "alternate")
        {
            game.State = new(6, 0, false, true);
            runner.Tick([plan], false, now.AddSeconds(1));
        }
        if (scenario == "zoning")
        {
            game.State = new(5, 0, false, false);
            TickTwice(runner, [plan], true, now.AddSeconds(2));
        }
        if (scenario == "start")
            runner.RequestReconciliation(5, Schedule.Current([plan], now));
        game.State = new(5, 89, true, true, 1234);
        TickTwice(runner, [plan], true, now.AddSeconds(4));
        if (scenario is "pause" or "alternate")
        {
            True(game.Calls.Count == 0 && !runner.HasListing, $"Do not defer a recovery past {scenario}.");
            continue;
        }
        var call = game.Calls.Single();
        Equal((ActionKind.Reconcile, 89UL, scenario == "start"), (call.Kind, call.ListingId, call.MaySubmit),
            $"Only explicit start can replace a listing after {scenario}.");
        True(runner.HasListing, $"An existing verified listing should be adopted after {scenario}.");
    }
}

static void CheckReloadGuards()
{
    var plan = Window("20:00", "21:00");
    var start = Beijing(20, 0);
    foreach (var scenario in new[] { "mismatch", "bad timer", "interrupted", "different character", "paused", "outside slot" })
    {
        var game = new TestGame { State = new(5, 491, true, true, 1800) };
        var runner = new RecruitmentRunner(game, restoreCharacter: scenario == "different character" ? 99UL : 5UL);
        if (scenario == "interrupted")
            runner.Interrupt(Schedule.Current([plan], start)!, 5);
        game.OnAdvance = (mock, call) =>
        {
            Equal((ActionKind.Reconcile, false), (call.Kind, call.MaySubmit), "Reload must never request a game change.");
            if (scenario == "bad timer")
            {
                mock.State = mock.State with { SecondsRemaining = 0 };
                return Progress.Done;
            }
            return Progress.Blocked;
        };
        TickTwice(runner, [plan], scenario != "paused", scenario == "outside slot" ? start.AddMinutes(-1) : start);
        TickTwice(runner, [plan], true, start.AddMinutes(1));
        TickTwice(runner, [plan], true, Beijing(21, 0));
        Equal(scenario is "mismatch" or "bad timer" ? 1 : 0, game.Calls.Count, $"Unexpected recovery in {scenario}.");
        True(!runner.HasListing && game.State.Recruiting, $"Leave the unverified listing running in {scenario}.");
    }
}

static void CheckReloadBoundaries()
{
    Plan[] plans = [Window("20:00", "21:00"), Window("21:00", "22:00")];
    foreach (var change in new[] { "shift", "replacement", "interruption" })
    {
        var game = new TestGame { State = new(5, 88, true, true, 900), OnAdvance = (_, _) => Progress.Waiting };
        var runner = new RecruitmentRunner(game, restoreCharacter: 5);
        var now = Beijing(20, 59, seconds: 55);
        TickTwice(runner, plans, true, now);
        Equal((ActionKind.Reconcile, 88UL, false), (game.Calls[0].Kind, game.Calls[0].ListingId, game.Calls[0].MaySubmit),
            "The first read must pin the known listing.");
        if (change == "replacement")
            game.State = game.State with { ListingId = 89 };
        if (change == "interruption")
            runner.Interrupt(Schedule.Current(plans, now)!, 5);
        TickTwice(runner, plans, true, change == "shift" ? Beijing(21, 0) : now.AddSeconds(1));
        TickTwice(runner, plans, true, Beijing(21, 1));
        True(game.Calls.Count == 1 && !runner.HasListing && !runner.IsBusy, $"Discard recovery after {change}.");
    }
}

static void CheckMissingListingId()
{
    var game = new TestGame();
    var plan = Window("20:00", "21:00");
    var runner = new RecruitmentRunner(game);
    TickTwice(runner, [plan], true, Beijing(20, 0));
    var original = game.State;
    game.State = original with { ListingId = 0 };
    TickTwice(runner, [plan], true, Beijing(20, 20));
    True(runner.HasListing && runner.InterruptionRevision == 0, "A missing ID is not a manual termination.");
    game.State = original;
    runner.Tick([plan], true, Beijing(21, 0));
    game.State = original with { ListingId = 0 };
    runner.Tick([plan], true, Beijing(21, 0, seconds: 1));
    True(runner.IsBusy && game.Calls.Count == 1, "Wait for the original ID before sending the queued stop.");
    game.State = original;
    runner.Tick([plan], true, Beijing(21, 0, seconds: 2));
    Equal((ActionKind.Stop, original.ListingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "Stop the same listing as soon as its ID is available.");
}

static void CheckLostReceipt()
{
    var plan = Window("20:00", "21:00");
    foreach (var sameId in new[] { true, false })
    {
        var game = new TestGame();
        var runner = new RecruitmentRunner(game);
        TickTwice(runner, [plan], true, Beijing(20, 0));
        var original = game.State;
        game.State = original with { ListingId = 0 };
        var now = Beijing(20, 20);
        runner.Tick([plan], true, now);
        game.OnAdvance = (mock, call) =>
        {
            Equal((ActionKind.Reconcile, original.ListingId, false), (call.Kind, call.ListingId, call.MaySubmit),
                "A lost receipt can only be checked against the previously owned ID.");
            mock.State = original with { ListingId = sameId ? original.ListingId : original.ListingId + 1 };
            return Progress.Done;
        };
        TickTwice(runner, [plan], true, now.AddSeconds(3));
        Equal(sameId, runner.HasListing, "Only the same confirmed ID can be managed after recovering a lost receipt.");
        game.OnAdvance = null;
        TickTwice(runner, [plan], true, Beijing(21, 0));
        Equal(!sameId, game.State.Recruiting, "The cutoff must leave a different listing alone.");
    }
}

static void CheckMissingIdBackoff()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    TickTwice(runner, [plan], true, Beijing(20, 0));
    var listingId = game.State.ListingId;
    game.State = game.State with { ListingId = 0 };
    var now = Beijing(20, 20);
    game.OnAdvance = (_, call) =>
    {
        Equal((ActionKind.Reconcile, listingId, false), (call.Kind, call.ListingId, call.MaySubmit),
            "Keep every retry read-only and pinned to the verified ID.");
        return Progress.Waiting;
    };
    runner.Tick([plan], true, now);
    TickTwice(runner, [plan], true, now.AddSeconds(2));
    runner.Tick([plan], true, now.AddSeconds(22));
    TickTwice(runner, [plan], true, now.AddSeconds(36));
    Equal(2, game.Calls.Count, "Do not retry during the fifteen-second backoff after timeout.");
    TickTwice(runner, [plan], true, now.AddSeconds(37));
    Equal(3, game.Calls.Count, "A missing ID can be checked again after backoff.");
    game.State = game.State with { ListingId = listingId + 1 };
    TickTwice(runner, [plan], true, now.AddSeconds(38));
    TickTwice(runner, [plan], true, Beijing(21, 0));
    True(game.Calls.Count == 3 && !runner.IsBusy && !runner.HasListing && game.State.Recruiting,
        "A new ID cancels the pending lookup before any further call, including at cutoff.");
}

static void CheckMissingIdAtStop()
{
    var plan = Window("20:00", "21:00");
    foreach (var reason in new[] { "cutoff", "pause", "queued stop" })
    foreach (var result in new[] { "verified", "replacement", "blocked", "mismatch" })
    {
        var game = new TestGame();
        var runner = new RecruitmentRunner(game);
        TickTwice(runner, [plan], true, Beijing(20, 0));
        var original = game.State;
        var enabled = reason != "pause";
        var now = enabled ? Beijing(21, 0) : Beijing(20, 30);
        if (!enabled)
            runner.RequestReconciliation(0);
        if (reason == "queued stop")
            runner.Tick([plan], true, now);
        game.State = original with { ListingId = 0 };
        TickTwice(runner, [plan], enabled, now);
        game.OnAdvance = (mock, call) =>
        {
            Equal((ActionKind.Reconcile, original.ListingId, false), (call.Kind, call.ListingId, call.MaySubmit),
                "A missing receipt at stop time requires a pinned read without submission.");
            if (result == "blocked")
                return Progress.Blocked;
            if (result == "mismatch")
                return Progress.SettingsMismatch;
            mock.State = result == "verified" ? original : original with { ListingId = original.ListingId + 1 };
            return Progress.Done;
        };
        TickTwice(runner, [plan], enabled, now.AddSeconds(2));
        Equal(2, game.Calls.Count, $"Exactly one lookup for {reason} with {result}.");
        game.OnAdvance = null;
        TickTwice(runner, [plan], enabled, now.AddSeconds(3));
        TickTwice(runner, [plan], enabled, now.AddSeconds(50));
        if (result == "verified")
        {
            Equal((ActionKind.Stop, original.ListingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
                $"Stop only the verified original listing after {reason}.");
            True(game.Calls.Count == 3 && !game.State.Recruiting, "Stop the original listing exactly once.");
        }
        else
            True(game.Calls.Count == 2 && game.State.Recruiting, $"No further action on a {result} receipt.");
    }
}

static void CheckMissingIdAcrossCutoff()
{
    var plan = Window("20:00", "21:00");
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    TickTwice(runner, [plan], true, Beijing(20, 0));
    var original = game.State;
    var cutoff = Beijing(21, 0);
    game.State = original with { ListingId = 0 };
    runner.Tick([plan], true, cutoff.AddSeconds(-3));
    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.Reconcile, original.ListingId, false), (call.Kind, call.ListingId, call.MaySubmit),
            "Every check must target the original ID without permission to submit.");
        if (mock.Calls.Count < 4)
            return Progress.Waiting;
        mock.State = original;
        return Progress.Done;
    };
    TickTwice(runner, [plan], true, cutoff.AddSeconds(-1));
    runner.Tick([plan], true, cutoff);
    True(runner.IsBusy && runner.HasListing, "Preserve the pinned check across the end of the active shift.");
    runner.Tick([plan], true, cutoff.AddSeconds(19));
    TickTwice(runner, [plan], true, cutoff.AddSeconds(33));
    Equal(3, game.Calls.Count, "During backoff the end of the shift must not cause extra queries.");
    TickTwice(runner, [plan], true, cutoff.AddSeconds(34));
    game.OnAdvance = null;
    TickTwice(runner, [plan], true, cutoff.AddSeconds(35));
    Equal((ActionKind.Stop, original.ListingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "Stop the original listing once it has been verified after cutoff.");
}

static void CheckReplaceDifferentRecruitment()
{
    var game = new TestGame();
    game.State = game.State with { Recruiting = true };
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00", "正确的留言") with { Scope = RecruitmentScope.World };
    var now = Beijing(20, 0);

    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.Reconcile, plan, true), (call.Kind, call.Plan, call.MaySubmit),
            "Only the reconciliation may request a native stop while the old recruitment is live.");
        mock.Submitted = true;
        return Progress.Waiting;
    };
    runner.RequestReconciliation(game.State.Character);
    TickTwice(runner, [plan], true, now);
    runner.Tick([plan], true, now.AddSeconds(1));
    True(runner.IsBusy && !runner.HasListing && game.State.Recruiting, "Wait for the game to end the old recruitment before switching.");
    Equal(2, game.Calls.Count, "The pending stop should be checked again without starting a publication.");

    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.Reconcile, call.Kind, "The stop receipt must still belong to the reconciliation.");
        mock.State = mock.State with { Recruiting = false };
        return Progress.Done;
    };
    runner.Tick([plan], true, now.AddSeconds(2));
    True(!runner.HasListing && !game.State.Recruiting, "The mismatched listing must be gone and must never be adopted.");

    game.OnAdvance = null;
    TickTwice(runner, [plan], true, now.AddSeconds(3));
    Equal((ActionKind.Publish, plan, 0UL), (game.Calls[3].Kind, game.Calls[3].Plan, game.Calls[3].ListingId),
        "Only after the stop receipt can the newly selected plan publish its own full template.");
    True(runner.HasListing && game.State.Recruiting, "The replacement should be tracked normally.");
}

static void CheckEnableOutsideSchedule()
{
    var game = new TestGame();
    game.State = game.State with { Recruiting = true };
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");

    runner.RequestReconciliation(game.State.Character);
    TickTwice(runner, [plan], true, Beijing(19, 59));
    True(!runner.IsBusy && game.Calls.Count == 0, "There is no plan to compare against when enabled outside a scheduled slot.");

    TickTwice(runner, [plan], true, Beijing(20, 0));
    True(!runner.HasListing && game.State.Recruiting && game.Calls.Count == 0,
        "The explicit enable must not grant deferred permission to replace an existing recruitment at a later slot.");
}

static void CheckRetryKnownReconciliation()
{
    const ulong listing = 0x1_0000_0123;
    foreach (var knownAtStart in new[] { true, false })
    {
        var game = new TestGame();
        game.State = game.State with { Recruiting = true, ListingId = knownAtStart ? listing : 0 };
        var runner = new RecruitmentRunner(game);
        var plan = Window("20:00", "21:00");
        var start = Beijing(20, 0);
        game.OnAdvance = (mock, call) =>
        {
            if (mock.Calls.Count == 1)
            {
                mock.ObservedReconcileListingId = listing;
                return Progress.Waiting;
            }
            Equal((ActionKind.Reconcile, listing, true), (call.Kind, call.ListingId, call.MaySubmit),
                "Only the same previously identified recruitment may be compared and replaced on retry.");
            mock.State = mock.State with { ListingId = listing, SecondsRemaining = 3600 };
            return Progress.Done;
        };

        runner.RequestReconciliation(game.State.Character, Schedule.Current([plan], start));
        TickTwice(runner, [plan], true, start);
        runner.Tick([plan], true, start.AddSeconds(21));
        TickTwice(runner, [plan], true, start.AddSeconds(28));
        Equal(1, game.Calls.Count, "A temporary timeout should wait through the retry backoff.");
        TickTwice(runner, [plan], true, start.AddSeconds(36));
        True(runner.HasListing && !runner.IsBusy, "Closing the old editor should allow exact-ID adoption without toggling scheduling.");
    }
}

static void CheckInspectUnknownReconciliation()
{
    foreach (var settingsMatch in new[] { true, false })
    {
        const ulong listing = 0x1_0000_0124;
        var game = new TestGame();
        game.State = game.State with { Recruiting = true };
        var runner = new RecruitmentRunner(game);
        var plan = Window("20:00", "21:00");
        var start = Beijing(20, 0);
        game.OnAdvance = (mock, call) =>
        {
            Equal(ActionKind.Reconcile, call.Kind, "Startup should use reconciliation.");
            Equal(mock.Calls.Count == 1, call.MaySubmit, "An unknown ID permits initial explicit reconciliation and read-only retries.");
            if (mock.Calls.Count == 1)
                return Progress.Waiting;
            if (mock.Calls.Count == 2)
            {
                Equal(0UL, call.ListingId, "A retry without an observed ID must not claim a listing in advance.");
                mock.ObservedReconcileListingId = listing;
                return Progress.Waiting;
            }
            Equal(listing, call.ListingId, "Observing an ID during read-only inspection should pin it without allowing replacement.");
            if (!settingsMatch)
                return Progress.Blocked;
            mock.State = mock.State with { ListingId = listing, SecondsRemaining = 3600 };
            return Progress.Done;
        };

        runner.RequestReconciliation(game.State.Character);
        TickTwice(runner, [plan], true, start);
        runner.Tick([plan], true, start.AddSeconds(21));
        TickTwice(runner, [plan], true, start.AddSeconds(36));
        runner.Tick([plan], true, start.AddSeconds(57));
        TickTwice(runner, [plan], true, start.AddSeconds(72));
        Equal(3, game.Calls.Count, "A long editor delay should still recover after the window closes.");
        Equal(settingsMatch, runner.HasListing, "Only a verified match may be adopted on an inspection-only retry.");
        if (!settingsMatch)
        {
            TickTwice(runner, [plan], true, start.AddMinutes(4));
            Equal(3, game.Calls.Count, "An unknown mismatched recruitment must not be stopped, replaced or retried indefinitely.");
            True(game.State.Recruiting, "The potentially unrelated recruitment remains active.");
        }
    }
}

static void CheckReconcileRetryGuards()
{
    const ulong listing = 0x1_0000_0125;
    foreach (var submitted in new[] { true, false })
    {
        var game = new TestGame();
        game.State = game.State with { Recruiting = true, ListingId = listing };
        var runner = new RecruitmentRunner(game);
        var plan = Window("20:00", "21:00");
        var start = Beijing(20, 0);
        game.OnAdvance = (mock, _) =>
        {
            mock.Submitted = submitted;
            return Progress.Waiting;
        };

        runner.RequestReconciliation(game.State.Character);
        TickTwice(runner, [plan], true, start);
        runner.Tick([plan], true, start.AddSeconds(21));
        if (!submitted)
            game.State = game.State with { ListingId = listing + 1 };
        TickTwice(runner, [plan], true, start.AddSeconds(36));
        Equal(1, game.Calls.Count, "A submitted operation or a replacement ID must prevent another reconciliation.");
        True(!runner.HasListing && game.State.Recruiting, "Automation must leave the unverified recruitment alone.");
    }
}

static void CheckPresetPublication()
{
    var game = new TestGame { NextSecondsRemaining = 300 };
    var runner = new RecruitmentRunner(game);
    var preset = Window("20:00", "21:00", "预设狩猎") with
    {
        Category = RecruitmentCategory.Hunt,
        Scope = RecruitmentScope.World,
        MinimumItemLevel = 750,
        LockBeastmaster = true
    };
    var now = Beijing(20, 0);

    runner.PublishPreset(preset, now);
    TickTwice(runner, [], false, now);
    Equal((ActionKind.Publish, preset, true), (game.Calls[0].Kind, game.Calls[0].Plan, game.Calls[0].MaySubmit),
        "The preset must use native publication with the full configured template.");
    Equal((RecruitmentScope.World, (int?)750, (bool?)true),
        (game.Calls[0].Plan.Scope, game.Calls[0].Plan.MinimumItemLevel, game.Calls[0].Plan.LockBeastmaster),
        "Direct preset publication must pass the saved scope, item level, and Beastmaster slot restriction to the native workflow.");
    True(game.State.Recruiting && !runner.HasListing && !runner.IsBusy, "A confirmed preset must remain an independent manual listing.");
    True(runner.PresetStatus?.Contains("已发布") == true, "Report the successful native receipt to the preset UI.");

    TickTwice(runner, [], false, now.AddMinutes(2));
    Equal(1, game.Calls.Count, "A preset must not have an artificial end time.");

    var listingId = game.State.ListingId;
    TickTwice(runner, [], false, now.AddMinutes(3), autoRenewManual: true);
    game.NextSecondsRemaining = 3600;
    TickTwice(runner, [], false, now.AddMinutes(3).AddSeconds(1), autoRenewManual: true);
    Equal((ActionKind.RenewManual, listingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "The existing manual renewal option should renew the verified preset listing.");
    Equal<bool?>(null, game.Calls[^1].Plan.LockBeastmaster, "Manual renewal should leave the listing's role settings in place.");
}

static void CheckPresetGuards()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var preset = Window("20:00", "21:00");
    var now = Beijing(20, 0);

    runner.PublishPreset(preset, now, automationEnabled: true);
    True(!runner.IsBusy && runner.PresetStatus?.Contains("班次") == true, "A currently due slot must take priority.");
    game.State = game.State with { ListingId = 164, Recruiting = true };
    runner.PublishPreset(preset, now);
    TickTwice(runner, [], false, now);
    True(!runner.IsBusy && runner.PresetStatus?.Contains("已有招募") == true, "Decline to replace or end the current recruitment.");
    Equal(0, game.Calls.Count, "A declined preset must not call the native workflow.");
    Equal(164UL, game.State.ListingId, "Keep the live listing in place.");

    game.State = game.State with { ListingId = 0, Recruiting = false, CanOperate = false };
    runner.PublishPreset(preset, now);
    True(!runner.IsBusy && runner.PresetStatus?.Contains("无法发布") == true, "A blocked game must reject the request immediately.");
}

static void CheckPresetBeforeScheduledSlot()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var preset = Window("19:30", "21:00", "预设留言") with { LockBeastmaster = true };
    var scheduled = Window("20:00", "21:00", "定时留言");
    var start = Beijing(20, 0);
    var before = start.AddSeconds(-1);
    game.OnAdvance = (_, _) => Progress.Waiting;

    runner.PublishPreset(preset, before);
    runner.Tick([scheduled], true, before);
    True(runner.IsBusy && !game.Submitted, "The native draft is still awaiting submission.");
    runner.Tick([scheduled], true, start);
    True(!runner.IsBusy && runner.PresetStatus?.Contains("已取消") == true, "Cancel the draft as soon as the scheduled slot begins.");
    Equal(1, game.Calls.Count, "Do not dispatch the preset at or past the planned start.");

    game.OnAdvance = null;
    TickTwice(runner, [scheduled], true, start.AddSeconds(1));
    Equal((ActionKind.Publish, scheduled), (game.Calls[^1].Kind, game.Calls[^1].Plan),
        "A cancelled preset must not retry or suppress the scheduled publication.");
    Equal<bool?>(null, game.Calls[^1].Plan.LockBeastmaster, "Scheduled publication must use its native defaults after the locked preset is cancelled.");
}

static void CheckPresetReceiptAtScheduledSlot()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var preset = Window("19:30", "21:00", "预设留言");
    var scheduled = Window("20:00", "21:00", "定时留言");
    var start = Beijing(20, 0);
    var before = start.AddSeconds(-1);
    game.OnAdvance = (mock, call) =>
    {
        True(call.MaySubmit, "The preset may submit while scheduling has no due slot.");
        mock.Submitted = true;
        return Progress.Waiting;
    };
    runner.PublishPreset(preset, before);
    runner.Tick([scheduled], true, before);

    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.Publish, preset, false), (call.Kind, call.Plan, call.MaySubmit),
            "Read the existing request's receipt without permitting another submission.");
        mock.State = mock.State with { ListingId = 165, Recruiting = true, SecondsRemaining = 3600 };
        return Progress.Done;
    };
    runner.Tick([scheduled], true, start);
    True(!runner.IsBusy && !runner.HasListing, "Do not adopt the preset into the scheduled slot.");
    game.OnAdvance = null;
    TickTwice(runner, [scheduled], true, start.AddSeconds(1));
    Equal(2, game.Calls.Count, "A newly due slot must leave the verified preset listing running.");

    game.State = game.State with { ListingId = 0, Recruiting = false, SecondsRemaining = null };
    TickTwice(runner, [scheduled], true, start.AddSeconds(2));
    Equal((ActionKind.Publish, scheduled), (game.Calls[^1].Kind, game.Calls[^1].Plan),
        "Once the preset ends, the due slot can publish without an artificial interruption marker.");
}

static void CheckManualAutoRenew()
{
    const ulong listingId = 0x1_0000_0083;
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);

    TickTwice(runner, [], false, now, autoRenewManual: true);
    Equal(0, game.Calls.Count, "Manual renewal should never publish a recruitment on its own.");

    game.State = game.State with { Recruiting = true };
    runner.ObserveListing(5, listingId, 301, now.AddSeconds(1));
    runner.Tick([], false, now.AddSeconds(1), autoRenewManual: true);
    Equal(0, game.Calls.Count, "The observed countdown must not open the board on publication.");
    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.ReadManual, call.Kind, "Discover the current character's recruitment before renewing it.");
        mock.State = mock.State with { ListingId = listingId, SecondsRemaining = 300 };
        return Progress.Done;
    };
    TickTwice(runner, [], false, now.AddSeconds(2), autoRenewManual: true);
    Equal(ActionKind.ReadManual, game.Calls.Single().Kind, "Verify at five minutes before queuing a renewal.");
    True(!runner.HasListing, "Tracking a manual timer does not transfer ownership to scheduling.");

    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.RenewManual, listingId), (call.Kind, call.ListingId),
            "At the old threshold, inspect the verified 64-bit listing ID again.");
        mock.State = mock.State with { SecondsRemaining = 301 };
        return Progress.Done;
    };
    TickTwice(runner, [], false, now.AddSeconds(3), autoRenewManual: true);
    True(runner.Status.Contains("已读取"), "A newer countdown without submission should be reported as a read.");
    TickTwice(runner, [], false, now.AddMilliseconds(3500), autoRenewManual: true);
    Equal(2, game.Calls.Count, "A freshly verified timer above the threshold defers submission.");

    game.OnAdvance = null;
    game.State = game.State with { SecondsRemaining = 300 };
    TickTwice(runner, [], false, now.AddMilliseconds(4250), autoRenewManual: true);
    Equal((ActionKind.RenewManual, listingId), (game.Calls[2].Kind, game.Calls[2].ListingId),
        "Manual renewal at 300 seconds must update the verified 64-bit ID.");
    Equal((uint?)3600, game.State.SecondsRemaining, "Keep the refreshed native countdown.");

    TickTwice(runner, [], false, now.AddSeconds(5), autoRenewManual: true);
    Equal(3, game.Calls.Count, "A refreshed timer must not immediately renew again.");
    True(!runner.HasListing && game.State.Recruiting, "The manual recruitment should still be live and unmanaged by scheduling.");
}

static void CheckSilentManualStart()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);
    runner.Tick([], false, now.AddSeconds(-1), autoRenewManual: true);
    game.State = game.State with { Recruiting = true };
    TickTwice(runner, [], false, now, autoRenewManual: true);
    TickTwice(runner, [], false, now.AddMinutes(54).AddSeconds(59), autoRenewManual: true);
    True(game.Calls.Count == 0 && !runner.IsBusy && runner.Status.Contains("预计"),
        "With no list event, a new manual recruitment should be tracked without an editor or board.");
    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.ReadManual, call.Kind, "An estimate can only trigger verification.");
        mock.State = mock.State with { ListingId = 99, SecondsRemaining = 900 };
        return Progress.Done;
    };
    TickTwice(runner, [], false, now.AddMinutes(55), autoRenewManual: true);
    TickTwice(runner, [], false, now.AddMinutes(56), autoRenewManual: true);
    Equal(1, game.Calls.Count, "The current server countdown supersedes the estimate.");
}

static void CheckManualFullyDisabled()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);
    runner.Tick([], false, now);
    game.State = game.State with { Recruiting = true };
    runner.ObserveListing(5, 17, 45, now);
    TickTwice(runner, [], false, now.AddSeconds(1));
    TickTwice(runner, [], false, now.AddMinutes(55));
    True(game.Calls.Count == 0 && game.Resets == 0 && !runner.IsBusy && !runner.HasListing,
        "A disabled plugin must not interact with a manual listing, even if a timer arrives.");
}

static void CheckPreviousManualNotice()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);
    runner.Tick([], false, now, autoRenewManual: true);
    game.State = game.State with { Recruiting = true };
    runner.ObserveListing(5, 17, 45, now.AddMilliseconds(-500));
    TickTwice(runner, [], false, now.AddMilliseconds(250), autoRenewManual: true);
    True(game.Calls.Count == 0 && !runner.IsBusy && runner.Status.Contains("预计"),
        "The previous listing's countdown predates the idle transition and must be ignored.");
}

static void CheckManualNotice()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);
    runner.Tick([], false, now.AddSeconds(-1), autoRenewManual: true);
    game.State = game.State with { Recruiting = true };
    runner.ObserveListing(9, 17, 20, now);
    TickTwice(runner, [], false, now, autoRenewManual: true);
    runner.ObserveListing(5, 17, 120, now.AddMinutes(-2));
    TickTwice(runner, [], false, now.AddMinutes(2), autoRenewManual: true);
    Equal(0, game.Calls.Count, "Other players and stale notices are ignored.");
    runner.ObserveListing(5, 0x1_0000_0064, 600, now.AddMinutes(3));
    TickTwice(runner, [], false, now.AddMinutes(3), autoRenewManual: true);
    True(!runner.Status.Contains("预计") && runner.Status.Contains("20:08"), "Use the fresh server timer.");
    TickTwice(runner, [], false, now.AddMinutes(8), autoRenewManual: true);
    Equal(ActionKind.ReadManual, game.Calls.Single().Kind, "Never submit from a passive event alone.");
}

static void CheckManualNoticeDuringQuery()
{
    var game = new TestGame { State = new(5, 0, true, true) };
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);
    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.ReadManual, call.Kind, "Only query the listing.");
        mock.AwaitingRequestedDetail = true;
        return Progress.Waiting;
    };
    TickTwice(runner, [], false, now, true);
    runner.ObserveListing(5, 81, 3100, now.AddMilliseconds(400));
    runner.Tick([], false, now.AddMilliseconds(500), true);
    True(runner.IsBusy && game.Resets == 0, "Do not abandon our board as it opens.");
    runner.ObserveListing(5, 81, 3099, now.AddMilliseconds(600));
    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.ReadManual, 81UL), (call.Kind, call.ListingId), "Verify the ID before dismissing the window.");
        mock.State = new(5, 81, true, true, 3050);
        return Progress.Done;
    };
    runner.Tick([], false, now.AddMilliseconds(750), true);
    True(game.Calls.Count == 3 && game.Resets == 1 && !runner.IsBusy && !game.Submitted &&
         game.State.ListingId == 81 && game.State.SecondsRemaining == 3050,
         "Use the fresh verified detail, not the earlier list packet.");
}

static void CheckDueDetailReuse()
{
    foreach (var replaced in new[] { true, false })
    {
        var game = new TestGame { State = new(5, 0, true, true) };
        var runner = new RecruitmentRunner(game);
        var now = Beijing(20, 0);
        game.OnAdvance = (mock, call) =>
        {
            Equal(ActionKind.ReadManual, call.Kind, "Read once.");
            mock.State = mock.State with { ListingId = 12, SecondsRemaining = 290 };
            return Progress.ManualDue;
        };
        TickTwice(runner, [], false, now, true);
        True(runner.IsBusy && game.Resets == 0, "Keep the detail open until the verified next step.");
        if (replaced)
            game.State = game.State with { ListingId = 13 };
        game.OnAdvance = null;
        runner.Tick([], false, now.AddSeconds(1), true);
        Equal(1, game.Resets, "Close the owned window only once.");
        if (replaced)
            Equal(1, game.Calls.Count, "A replacement cancels renewal.");
        else
            Equal((ActionKind.RenewManual, 12UL), (game.Calls[^1].Kind, game.Calls[^1].ListingId), "Reuse the verified ID.");
    }
}

static void CheckManualQuietCancellation()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);
    runner.Tick([], false, now.AddSeconds(-1), autoRenewManual: true);
    game.State = game.State with { Recruiting = true };
    TickTwice(runner, [], false, now, autoRenewManual: true);
    game.State = game.State with { Recruiting = false };
    runner.Tick([], false, now.AddMinutes(2), autoRenewManual: true);
    game.State = game.State with { Recruiting = true };
    TickTwice(runner, [], false, now.AddMinutes(2).AddSeconds(1), autoRenewManual: true);
    TickTwice(runner, [], false, now.AddMinutes(55), autoRenewManual: true);
    TickTwice(runner, [], false, now.AddMinutes(57).AddSeconds(1));
    True(game.Calls.Count == 0 && !runner.IsBusy, "No old timer may open a window for a replacement or after opt-out.");
}

static void CheckManualReplacement()
{
    var game = new TestGame { State = new(5, 81, true, true, 300) };
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);
    TickTwice(runner, [], false, now, autoRenewManual: true);
    runner.Tick([], false, now.AddSeconds(1), autoRenewManual: true);
    True(runner.IsBusy, "The first listing is due for a five-minute renewal.");

    game.State = game.State with { ListingId = 82, SecondsRemaining = 3600 };
    runner.Tick([], false, now.AddSeconds(2), autoRenewManual: true);
    TickTwice(runner, [], false, now.AddSeconds(3), autoRenewManual: true);
    TickTwice(runner, [], false, now.AddSeconds(4), autoRenewManual: true);
    Equal(1, game.Calls.Count, "A replacement with 3600 seconds left must not trigger any window.");
    True(game.Calls.All(call => call.Kind == ActionKind.ReadManual), "An old renewal must never be sent for the replacement.");
    Equal(82UL, game.State.ListingId, "The new listing must be left intact.");
    game.State = game.State with { SecondsRemaining = 300 };
    TickTwice(runner, [], false, now.AddMinutes(55).AddSeconds(2), autoRenewManual: true);
    Equal((ActionKind.RenewManual, 82UL), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "Only the replacement may be renewed once its actual timer reaches the threshold.");
}

static (TestGame Game, RecruitmentRunner Runner, DateTimeOffset Now) ManualDue()
{
    var now = Beijing(20, 0);
    var game = new TestGame { State = new(5, 81, true, true, 300, NativeKey: 81) };
    var runner = new RecruitmentRunner(game);
    TickTwice(runner, [], false, now, true);
    runner.Tick([], false, now.AddSeconds(1), true);
    True(runner.IsBusy && game.Calls.Count == 1, "One verified, due manual renewal is queued.");
    return (game, runner, now.AddSeconds(1));
}

static void CheckSubmittedManualWithdrawal()
{
    var (game, runner, now) = ManualDue();
    var submittedAt = now.AddMilliseconds(250);
    var original = game.State.ListingId;
    const ulong renewed = 0x1_0000_0052;
    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.RenewManual, original, true), (call.Kind, call.ListingId, call.MaySubmit),
            "Submit the verified five-minute renewal once.");
        mock.Submitted = true;
        return Progress.Waiting;
    };
    runner.Tick([], false, submittedAt, true);
    True(game.Submitted && runner.IsBusy, "The renewal must be awaiting confirmation.");

    runner.ObserveRecruitmentMessage(5, 987, submittedAt.AddMilliseconds(50));
    game.State = new(5, 0, false, true);
    var before = game.Calls.Count;
    game.OnAdvance = (mock, call) =>
    {
        True(mock.Submitted, "Continue the submitted operation without reopening the editor.");
        Equal((ActionKind.RenewManual, original, true), (call.Kind, call.ListingId, call.MaySubmit),
            "Keep permission to confirm a delayed cross-world prompt while the original listing is absent.");
        return Progress.Waiting;
    };
    for (var second = 1; second <= 5; second++)
    {
        runner.Tick([], false, submittedAt.AddSeconds(second), true);
        True(runner.IsBusy && game.Calls.Count == before + second, "Keep advancing while the listing is withdrawn.");
    }

    var updatedAt = submittedAt.AddSeconds(6);
    runner.ObserveRecruitmentMessage(5, 991, updatedAt);
    game.OnAdvance = (mock, call) =>
    {
        True(mock.Submitted && call.Kind == ActionKind.RenewManual && call.ListingId == original,
            "Read the receipt for the original renewal.");
        mock.State = new(5, renewed, true, true, 3590, NativeKey: 82);
        return Progress.Done;
    };
    runner.Tick([], false, updatedAt, true);
    True(!runner.IsBusy && !runner.HasListing && runner.Status.Contains("已续期"),
        "The new full ID and timer must complete the independent renewal.");

    var completedCalls = game.Calls.Count;
    game.OnAdvance = null;
    runner.ObserveListing(5, original, 290, updatedAt.AddMilliseconds(50));
    TickTwice(runner, [], false, updatedAt.AddMilliseconds(100), true);
    game.State = game.State with { SecondsRemaining = 3290 };
    TickTwice(runner, [], false, updatedAt.AddMinutes(5), true);
    True(!runner.IsBusy && game.Calls.Count == completedCalls && game.State.ListingId == renewed &&
         runner.Status.Contains("20:54") && !runner.Status.Contains("预计"),
        "Discard the withdrawn ID and use only the new server countdown without a second renewal.");
}

static (TestGame Game, RecruitmentRunner Runner, DateTimeOffset OpenedAt) ManualEditorOpened()
{
    var (game, runner, now) = ManualDue();
    var openedAt = now.AddMilliseconds(250);
    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.RenewManual, 5UL, 81UL, true), (call.Kind, call.Character, call.ListingId, call.MaySubmit),
            "Open the editor from the verified detail of the due listing.");
        mock.PendingManualEdit = new(call.Character, call.ListingId, mock.State.NativeKey, openedAt);
        return Progress.Waiting;
    };
    runner.Tick([], false, openedAt, true);
    True(game.PendingManualEdit != null && !game.Submitted && runner.IsBusy, "The verified edit is awaiting its window.");
    game.OnAdvance = null;
    return (game, runner, openedAt);
}

static void CheckManualEditorWithdrawal()
{
    foreach (var row in new uint[] { 987, 988 })
    foreach (var recruiting in new[] { true, false })
    foreach (var endOrder in new[] { -1, 0, 1 })
    {
        var (game, runner, openedAt) = ManualEditorOpened();
        // The server withdrew the listing 177 ms after Change, before the next 225 ms tick.
        var withdrawnAt = openedAt.AddMilliseconds(177);
        if (endOrder < 0)
            runner.ObserveRecruitmentEnd(5, withdrawnAt);
        runner.ObserveRecruitmentMessage(5, row, withdrawnAt);
        if (endOrder > 0)
            runner.ObserveRecruitmentEnd(5, withdrawnAt);
        if (!recruiting)
            game.State = new(5, 0, false, true);

        var before = game.Calls.Count;
        game.OnAdvance = (mock, call) =>
        {
            True(mock.PendingManualEdit != null && !mock.Submitted, "Continue the same editor exactly once.");
            Equal((ActionKind.RenewManual, 81UL, true), (call.Kind, call.ListingId, call.MaySubmit),
                "Only the original listing can be updated.");
            mock.Submitted = true;
            mock.PendingManualEdit = null;
            return Progress.Waiting;
        };
        runner.Tick([], false, openedAt.AddMilliseconds(225), true);
        True(game.Submitted && runner.IsBusy && game.Calls.Count == before + 1,
            $"The edit survived withdrawal row {row}, recruiting={recruiting}, endOrder={endOrder}.");

        var updated = openedAt.AddSeconds(1);
        runner.ObserveRecruitmentMessage(5, 991, updated);
        game.OnAdvance = (mock, call) =>
        {
            True(mock.Submitted && call.Kind == ActionKind.RenewManual, "Await the receipt after submission.");
            mock.State = new(5, 82, true, true, 3599, NativeKey: 82);
            return Progress.Done;
        };
        runner.Tick([], false, updated, true);
        True(!runner.IsBusy && runner.Status.Contains("已续期"), "The verified update completes the edit.");
        game.OnAdvance = null;
        runner.ObserveListing(5, 81, 295, updated.AddMilliseconds(50));
        TickTwice(runner, [], false, updated.AddMilliseconds(225), true);
        TickTwice(runner, [], false, updated.AddMinutes(5), true);
        Equal(before + 2, game.Calls.Count, "A delayed old countdown must not reopen the updated recruitment.");
    }
}

// Measured CN sequence: the full listing and owner stayed fixed while the agent
// changed its short key. No passive listing notification accompanied the change.
static void CheckLiveShortKeyBeforeWithdrawal() => ReplayLiveShortKey(false);
static void CheckLiveShortKeyWithWithdrawal() => ReplayLiveShortKey(true);

static void ReplayLiveShortKey(bool sameFrame)
{
    var (game, runner, opened) = ManualEditorOpened();
    game.VerifiedManualDetail = true;
    game.State = game.State with { NativeKey = 82 };
    var submissions = 0;
    var ready = false;
    game.OnAdvance = (mock, call) =>
    {
        True(call.Kind == ActionKind.RenewManual && call.MaySubmit && call.ListingId == 81,
            "Only the original listing may advance.");
        if (!ready)
            return Progress.Waiting;
        submissions++;
        mock.Submitted = true;
        mock.PendingManualEdit = null;
        return Progress.Waiting;
    };
    if (!sameFrame)
    {
        runner.Tick([], false, opened.AddMilliseconds(227), true);
        True(game.PendingManualEdit != null && runner.IsBusy && submissions == 0,
            "Reset at +227 ms before withdrawal while the editor was loading.");
    }
    runner.ObserveRecruitmentMessage(5, 987, opened.AddMilliseconds(sameFrame ? 133 : 289));
    ready = true;
    var frame = sameFrame ? 250 : 462;
    runner.Tick([], false, opened.AddMilliseconds(frame), true);
    True(submissions == 1 && game.Submitted && runner.IsBusy, $"Reset before submission at +{frame} ms.");
    runner.ObserveRecruitmentMessage(5, 991, opened.AddMilliseconds(878));
    game.OnAdvance = (mock, _) =>
    {
        True(mock.Submitted, "Do not resubmit.");
        mock.State = mock.State with { SecondsRemaining = 3600 };
        return Progress.Done;
    };
    runner.Tick([], false, opened.AddMilliseconds(1715), true);
    True(!runner.IsBusy && runner.Status.Contains("已续期"), "Accept the refreshed same-ID receipt.");
    var calls = game.Calls.Count;
    game.OnAdvance = null;
    TickTwice(runner, [], false, opened.AddSeconds(4), true);
    Equal(calls, game.Calls.Count, "The agent key must not schedule a duplicate.");
}

static void CheckManualEditorGuards()
{
    foreach (var row in new uint[] { 987, 988 })
    {
        var (game, runner, openedAt) = ManualEditorOpened();
        runner.ObserveRecruitmentMessage(5, row, openedAt.AddMilliseconds(-177));
        AssertCancelled(game, runner, openedAt, $"Withdrawal {row} predates the edit.");
    }
    foreach (var row in new uint[] { 979, 980, 981, 982, 983, 984, 985, 986, 989, 990, 991, 992, 7398, 7451, 7452 })
    foreach (var withdrawalFirst in new[] { true, false })
    {
        var (game, runner, openedAt) = ManualEditorOpened();
        runner.ObserveRecruitmentMessage(5, withdrawalFirst ? 987u : row, openedAt.AddMilliseconds(177));
        runner.ObserveRecruitmentMessage(5, withdrawalFirst ? row : 988u, openedAt.AddMilliseconds(180));
        AssertCancelled(game, runner, openedAt, $"Real change {row} takes priority over temporary withdrawal.");
    }
    foreach (var reason in new[] { "replacement ID", "native key", "replacement notice", "character", "switch off" })
    {
        var (game, runner, openedAt) = ManualEditorOpened();
        runner.ObserveRecruitmentMessage(5, 987, openedAt.AddMilliseconds(177));
        switch (reason)
        {
            case "replacement ID": game.State = game.State with { ListingId = 0x1_0000_0051 }; break;
            case "native key": game.State = game.State with { NativeKey = 82 }; break;
            case "replacement notice": runner.ObserveListing(5, 82, 3500, openedAt.AddMilliseconds(185)); break;
            case "character": game.State = game.State with { Character = 7 }; break;
        }
        AssertCancelled(game, runner, openedAt, reason, reason != "switch off");
    }

    foreach (var id in new ulong[] { 81, 82 })
    {
        var (game, runner, openedAt) = ManualEditorOpened();
        game.State = new(5, 0, false, true);
        runner.ObserveRecruitmentMessage(5, 987, openedAt.AddMilliseconds(177));
        runner.ObserveListing(5, id, 3500, openedAt.AddMilliseconds(185));
        AssertCancelled(game, runner, openedAt, "A fresh timer or replacement during the flag gap wins.");
    }
    {
        var (game, runner, openedAt) = ManualEditorOpened();
        game.State = new(5, 0, false, true);
        var calls = game.Calls.Count;
        runner.Tick([], false, openedAt.AddSeconds(6), true);
        True(game.PendingManualEdit == null && game.Calls.Count == calls && !game.Submitted,
            "An edit token cannot outlive the narrow transition window.");
    }

    static void AssertCancelled(TestGame game, RecruitmentRunner runner, DateTimeOffset openedAt, string reason,
        bool enabled = true)
    {
        var before = game.Calls.Count;
        runner.Tick([], false, openedAt.AddMilliseconds(225), enabled);
        True(game.PendingManualEdit == null && !game.Submitted && game.Calls.Count == before,
            $"Do not submit the old edit after {reason}");
    }
}

static (TestGame Game, RecruitmentRunner Runner, DateTimeOffset OpenedAt) ReplayUntilManualEdit(uint warning)
{
    const ulong id = 0x1_0000_0051;
    var verifiedAt = Beijing(0, 14, seconds: 51).AddMilliseconds(404);
    var game = new TestGame { State = new(5, 0, true, true, NativeKey: 81) };
    var runner = new RecruitmentRunner(game);
    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.ReadManual, call.Kind, "Read the existing listing upon loading.");
        mock.State = mock.State with { ListingId = id, SecondsRemaining = 2859 };
        return Progress.Done;
    };
    TickTwice(runner, [], false, verifiedAt.AddMilliseconds(-250), true);
    var due = verifiedAt.AddSeconds(2859 - 300);
    game.State = game.State with { SecondsRemaining = 301 };
    runner.Tick([], false, due.AddSeconds(-1), true);
    True(!runner.IsBusy && game.Calls.Count == 1, "Do not start early.");

    if (warning != 0)
        runner.ObserveRecruitmentMessage(5, warning, due);
    game.State = game.State with { SecondsRemaining = 300 };
    runner.Tick([], false, due, true);
    var openedAt = due.AddMilliseconds(1597); // 00:57:32.001 local
    game.OnAdvance = (mock, call) =>
    {
        // A warning invalidates the cached timer. Without one, RenewManual checks its own detail.
        Equal(warning == 0 ? ActionKind.RenewManual : ActionKind.ReadManual, call.Kind, "Check the due listing.");
        if (!mock.AwaitingRequestedDetail)
        {
            mock.AwaitingRequestedDetail = true;
            return Progress.Waiting;
        }
        mock.AwaitingRequestedDetail = false;
        mock.State = mock.State with { ListingId = id, SecondsRemaining = 299 };
        return warning == 0 ? Progress.Waiting : Progress.ManualDue;
    };
    runner.Tick([], false, due.AddMilliseconds(250), true);
    runner.Tick([], false, openedAt.AddMilliseconds(-250), true);
    True(runner.IsBusy && game.Calls.Count == 3, "Reuse the fresh detail without closing it.");
    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.RenewManual, 5UL, id, true), (call.Kind, call.Character, call.ListingId, call.MaySubmit),
            "Change must target the complete ID verified in the 299-second detail.");
        mock.PendingManualEdit = new(5, id, 81, openedAt.ToUniversalTime(), 299);
        mock.VerifiedManualDetail = true;
        return Progress.Waiting;
    };
    runner.Tick([], false, openedAt, true);
    True(game.PendingManualEdit != null && runner.IsBusy && !game.Submitted, "The game is opening the editor.");
    game.OnAdvance = null;
    return (game, runner, openedAt);
}

static void CheckManualEditReplay()
{
    foreach (var warning in new uint[] { 0, 995, 996 })
    foreach (var row in new uint[] { 987, 988 })
    foreach (var key in new uint[] { 0, uint.MaxValue, 82 })
    {
        var (game, runner, openedAt) = ReplayUntilManualEdit(warning);
        var edit = game.PendingManualEdit!;
        var resets = game.Resets;
        var withdrawn = openedAt.AddMilliseconds(133).ToUniversalTime();
        runner.ObserveRecruitmentMessage(5, row, withdrawn);
        if (key == 0)
        {
            runner.ObserveRecruitmentEnd(5, withdrawn);
            game.State = new(5, 0, false, true);
        }
        else
            game.State = game.State with { NativeKey = key };
        runner.ObserveListing(5, edit.ListingId, 301, openedAt.AddMilliseconds(180));
        var frames = 0;
        var submissions = 0;
        game.OnAdvance = (mock, call) =>
        {
            Equal((ActionKind.RenewManual, edit.ListingId, true), (call.Kind, call.ListingId, call.MaySubmit),
                "Advance only the editor opened from the verified detail.");
            True(!mock.Submitted && mock.PendingManualEdit == edit, "Keep ownership until submission.");
            if (++frames == 3)
            {
                submissions++;
                mock.Submitted = true;
                mock.PendingManualEdit = null;
                mock.VerifiedManualDetail = false;
            }
            return Progress.Waiting;
        };
        for (var frame = 1; frame <= 3; frame++)
        {
            runner.Tick([], false, openedAt.AddMilliseconds(250 * frame), true);
            True(runner.IsBusy && game.Resets == resets && frames == frame,
                $"Premature reset at +{frame * 250} ms, warning={warning}, withdrawal={row}, key={key}.");
        }
        Equal(1, submissions, "Submit exactly once when the editor becomes ready.");
        var receipt = openedAt.AddSeconds(1);
        runner.ObserveRecruitmentMessage(5, 991, receipt);
        game.OnAdvance = (mock, call) =>
        {
            True(mock.Submitted && call.Kind == ActionKind.RenewManual, "Read the renewal receipt.");
            mock.State = new(5, 0x2_0000_0052, true, true, 3599, NativeKey: 82);
            return Progress.Done;
        };
        runner.Tick([], false, receipt, true);
        True(!runner.IsBusy && runner.Status.Contains("已续期") && game.Resets == resets + 1, "Accept the new receipt.");
        var calls = game.Calls.Count;
        game.OnAdvance = null;
        runner.ObserveListing(5, edit.ListingId, 297, receipt.AddMilliseconds(50));
        TickTwice(runner, [], false, receipt.AddMilliseconds(250), true);
        game.State = game.State with { SecondsRemaining = 3299 };
        TickTwice(runner, [], false, receipt.AddMinutes(5), true);
        Equal(calls, game.Calls.Count, "Neither the old packet nor its expiry can reopen a renewed listing.");
    }
}

static void CheckManualEditReplayGuards()
{
    foreach (var reason in new[] { "expired 993", "expired 994", "new timer", "different packet ID",
                 "different full ID", "wrong owner", "wrong edit ID", "unverified key change" })
    {
        var (game, runner, openedAt) = ReplayUntilManualEdit(995);
        var edit = game.PendingManualEdit!;
        var otherId = edit.ListingId + 0x1_0000_0000UL; // Same low 32 bits.
        runner.ObserveRecruitmentMessage(5, 987, openedAt.AddMilliseconds(133));
        var at = openedAt.AddMilliseconds(180);
        switch (reason)
        {
            case "expired 993": runner.ObserveRecruitmentMessage(5, 993, at); break;
            case "expired 994": runner.ObserveRecruitmentMessage(5, 994, at); break;
            case "new timer": runner.ObserveListing(5, edit.ListingId, 3500, at); break;
            case "different packet ID": runner.ObserveListing(5, otherId, 299, at); break;
            case "different full ID": game.State = game.State with { ListingId = otherId }; break;
            case "wrong owner": game.PendingManualEdit = edit with { Character = 7 }; break;
            case "wrong edit ID": game.PendingManualEdit = edit with { ListingId = otherId }; break;
            case "unverified key change":
                game.VerifiedManualDetail = false;
                game.State = game.State with { NativeKey = 82 };
                break;
        }
        var calls = game.Calls.Count;
        runner.Tick([], false, openedAt.AddMilliseconds(250), true);
        True(game.Calls.Count == calls && game.PendingManualEdit == null && !game.Submitted,
            $"Never authorize the old edit with {reason}.");
    }
}

static void CheckLateManualEditor()
{
    var (game, runner, now) = ManualDue();
    var opened = now.AddMilliseconds(19900);
    game.OnAdvance = (mock, call) =>
    {
        mock.PendingManualEdit = new(call.Character, call.ListingId, mock.State.NativeKey, opened, 280);
        return Progress.Waiting;
    };
    runner.Tick([], false, opened, true);
    runner.ObserveRecruitmentMessage(5, 987, opened.AddMilliseconds(133));
    game.State = new(5, 0, false, true);
    game.OnAdvance = (mock, call) =>
    {
        True(call.Kind == ActionKind.RenewManual && call.ListingId == 81 && call.MaySubmit, "Submit only the original.");
        mock.PendingManualEdit = null;
        mock.Submitted = true;
        return Progress.Waiting;
    };
    runner.Tick([], false, opened.AddMilliseconds(250), true);
    True(game.Submitted && runner.IsBusy, "The query deadline must not interrupt an open edit.");
    game.OnAdvance = (mock, _) =>
    {
        mock.State = new(5, 81, true, true, 3597);
        return Progress.Done;
    };
    runner.Tick([], false, opened.AddSeconds(3), true);
    True(!runner.IsBusy && runner.Status.Contains("已续期"), "Wait for the server reply.");
}

static void CheckManualTimerDisplay()
{
    Equal(25, RecruitmentReceiptRefresh.VisibleMinutes("剩余25分"), "CN detail time label.");
    Equal(5, RecruitmentReceiptRefresh.VisibleMinutes(" 剩余5分 "), "The renewal threshold.");
    foreach (var text in new[] { "剩余7人", "", "剩余61分", "招募剩余5分", "剩余5分钟" })
        Equal(0, RecruitmentReceiptRefresh.VisibleMinutes(text), "Reject unknown labels.");
    True(RecruitmentReceiptRefresh.ConflictingTimer(25, 2771), "Reject the old 46-minute detail.");
    True(RecruitmentReceiptRefresh.ConflictingTimer(25, 299), "Never use a stale five-minute threshold.");
    True(!RecruitmentReceiptRefresh.ConflictingTimer(25, 1466), "The live timer agrees.");
    True(!RecruitmentReceiptRefresh.ConflictingTimer(5, 300), "Exactly five minutes remain.");
    True(RecruitmentReceiptRefresh.ConflictingTimer(6, 300), "Recheck before opening an early edit.");
    True(!RecruitmentReceiptRefresh.ConflictingTimer(60, 3599), "New confirmation.");
}

static void CheckManualReceiptLoading()
{
    RecruitmentReceiptRefresh refresh = default;
    True(!refresh.AwaitingManualReceipt(5, 0, 0, false, 0), "Do not wait on someone else's window.");
    refresh.RecordQuery(1);
    True(refresh.AwaitingManualReceipt(5, 0, 0, false, 0), "The detail may be empty on the first frame.");
    True(refresh.AwaitingManualReceipt(5, 5, 0, true, 3599), "Wait for the listing number.");
    True(refresh.AwaitingManualReceipt(5, 5, 82, false, 3599), "Wait for the owner button.");
    True(refresh.AwaitingManualReceipt(5, 5, 82, true, 0), "Wait for the new countdown.");
    True(!refresh.AwaitingManualReceipt(5, 7, 82, false, 0), "A different owner must be rejected immediately.");
    True(!refresh.AwaitingManualReceipt(5, 5, 82, true, 3599), "A loaded receipt must pass the normal identity checks.");
}

static void CheckUnsubmittedManualWithdrawal()
{
    var (game, runner, now) = ManualDue();
    game.OnAdvance = (_, _) => Progress.Waiting;
    runner.Tick([], false, now.AddMilliseconds(250), true);
    True(runner.IsBusy && !game.Submitted && game.Calls[^1].Kind == ActionKind.RenewManual,
        "The editor is open but no renewal has been submitted.");
    var before = game.Calls.Count;
    runner.ObserveRecruitmentMessage(5, 987, now.AddMilliseconds(300));
    game.State = new(5, 0, false, true);
    game.OnAdvance = null;
    runner.Tick([], false, now.AddMilliseconds(500), true);
    True(!runner.IsBusy && game.Calls.Count == before, "A real withdrawal must cancel the draft immediately.");
    TickTwice(runner, [], false, now.AddSeconds(6), true);
    True(!game.State.Recruiting && game.Calls.Count == before && !runner.IsBusy,
        "Do not confirm or restart a manually withdrawn listing.");
}

static void CheckBetweenTickRestart()
{
    foreach (var message in new uint[] { 0, 979, 980, 987, 988, 989, 990, 991, 992 })
    {
        var (game, runner, now) = ManualDue();
        if (message == 0)
            runner.ObserveRecruitmentEnd(5, now.AddMilliseconds(25));
        else
            runner.ObserveRecruitmentMessage(5, message, now.AddMilliseconds(25));
        runner.ObserveRecruitmentMessage(5, 995, now.AddMilliseconds(15));
        TickTwice(runner, [], false, now.AddMilliseconds(100), true);
        TickTwice(runner, [], false, now.AddMinutes(5), true);
        True(!runner.IsBusy && game.Calls.Count == 1 && game.State.ListingId == 0,
            $"A stop/restart ({message}) between ticks must discard even a queued old renewal.");
        runner.ObserveListing(5, 82, 301, now.AddMinutes(6));
        TickTwice(runner, [], false, now.AddMinutes(6), true);
        Equal(1, game.Calls.Count, "301 actual seconds is not due.");
        game.OnAdvance = (mock, call) =>
        {
            Equal((ActionKind.ReadManual, 82UL), (call.Kind, call.ListingId), "Verify only the replacement.");
            mock.State = mock.State with { ListingId = 82, SecondsRemaining = 300 };
            return Progress.ManualDue;
        };
        TickTwice(runner, [], false, now.AddMinutes(6).AddSeconds(1), true);
        game.OnAdvance = null;
        runner.Tick([], false, now.AddMinutes(6).AddSeconds(2), true);
        Equal((ActionKind.RenewManual, 82UL), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
            "The new server timer must replace the original and estimated timers.");
    }
}

static void CheckOriginalDeadline()
{
    var now = Beijing(20, 0);
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    runner.Tick([], false, now.AddSeconds(-1), true);
    game.State = game.State with { Recruiting = true };
    runner.Tick([], false, now, true);
    runner.ObserveRecruitmentEnd(5, now.AddMinutes(30));
    runner.ObserveRecruitmentMessage(5, 990, now.AddMinutes(30).AddMilliseconds(50));
    runner.Tick([], false, now.AddMinutes(30).AddMilliseconds(100), true);
    game.State = game.State with { CanOperate = false, Recruiting = false, WaitReason = "正在切换区域" };
    runner.Tick([], false, now.AddMinutes(48), true);
    game.State = game.State with { CanOperate = true, Recruiting = true, WaitReason = null };
    TickTwice(runner, [], false, now.AddMinutes(55), true);
    True(!runner.IsBusy && game.Calls.Count == 0, "The original deadline must not open any window.");
    runner.ObserveListing(5, 82, 660, now.AddMinutes(56));
    TickTwice(runner, [], false, now.AddMinutes(56), true);
    True(!runner.IsBusy && runner.Status.Contains("21:02"), "Use the replacement's true eleven-minute timer.");
    TickTwice(runner, [], false, now.AddMinutes(62), true);
    Equal((ActionKind.ReadManual, 82UL), (game.Calls.Single().Kind, game.Calls.Single().ListingId),
        "Only verify the new listing at its actual five-minute boundary.");
}

static void CheckNativeKeyChange()
{
    var (game, runner, now) = ManualDue();
    game.State = game.State with { NativeKey = 82 };
    TickTwice(runner, [], false, now.AddSeconds(1), true);
    TickTwice(runner, [], false, now.AddMinutes(15), true);
    True(game.Calls.Count == 1 && !runner.IsBusy && game.State.ListingId == 0,
        "The native key invalidates the old timer but cannot authorize any action.");
}

static void CheckReplacementNotice()
{
    var (game, runner, now) = ManualDue();
    const ulong replacement = 0x1_0000_0051; // Same low 32 bits as 81.
    runner.ObserveListing(5, replacement, 2700, now.AddMilliseconds(50));
    TickTwice(runner, [], false, now.AddMilliseconds(100), true);
    runner.ObserveListing(5, 81, 30, now.AddSeconds(1));
    TickTwice(runner, [], false, now.AddSeconds(1), true);
    True(!runner.IsBusy && game.Calls.Count == 1 && runner.Status.Contains("20:40"),
        "The latest 64-bit ID and timer must win even with a delayed old notice.");
    TickTwice(runner, [], false, now.AddMinutes(40).AddSeconds(1), true);
    Equal((ActionKind.ReadManual, replacement), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "A passive timer can only request verification of the corresponding ID.");
    True(!game.Calls.Any(x => x.Kind == ActionKind.RenewManual), "Never renew the previous listing.");
}

static void CheckLateNativeKey()
{
    var (game, runner, now) = ManualDue();
    runner.ObserveListing(5, 82, 2400, now.AddMilliseconds(50));
    runner.Tick([], false, now.AddMilliseconds(100), true);
    game.State = game.State with { NativeKey = 82 };
    runner.Tick([], false, now.AddMilliseconds(350), true);
    True(runner.Status.Contains("20:35") && !runner.Status.Contains("预计"),
        "The full-ID timer must survive delayed native key synchronization.");
    runner.ObserveListing(5, 82, 301, now.AddSeconds(1));
    runner.Tick([], false, now.AddSeconds(1), true);
    runner.Tick([], false, now.AddSeconds(2), true);
    True(runner.IsBusy && game.Calls.Count == 1, "The new ID must still accept passive updates.");

    game = new TestGame { NextSecondsRemaining = 900 };
    runner = new RecruitmentRunner(game);
    runner.Tick([], false, now, true);
    runner.PublishPreset(Window("20:00", "21:00"), now.AddMilliseconds(10));
    TickTwice(runner, [], false, now.AddMilliseconds(100), true);
    True(runner.Status.Contains("20:10") && !runner.Status.Contains("预计") && game.Calls.Count == 1,
        "A preset published immediately after idle must keep its verified 900-second countdown.");
}

static void CheckManualTimerRefresh()
{
    foreach (var fromNotice in new[] { true, false })
    foreach (var opened in new[] { true, false })
    {
        var (game, runner, now) = ManualDue();
        if (opened)
        {
            game.OnAdvance = (_, _) => Progress.Waiting;
            runner.Tick([], false, now.AddMilliseconds(250), true);
            game.OnAdvance = null;
        }
        var before = game.Calls.Count;
        if (fromNotice)
            runner.ObserveListing(5, 81, 3500, now.AddSeconds(1));
        else
            game.State = game.State with { SecondsRemaining = 3500 };
        TickTwice(runner, [], false, now.AddSeconds(1), true);
        True(!runner.IsBusy && before == game.Calls.Count && !game.Submitted && runner.Status.Contains("20:53"),
            "An upward timer correction must stop an unsubmitted edit, including a pending editor.");
    }
}

static void CheckFiveMinuteSignal()
{
    foreach (var row in new uint[] { 995, 996 })
    {
        var now = Beijing(20, 0);
        var game = new TestGame();
        var runner = new RecruitmentRunner(game);
        runner.Tick([], false, now, true);
        game.State = game.State with { Recruiting = true };
        runner.Tick([], false, now.AddSeconds(1), true);
        runner.ObserveRecruitmentMessage(77, row, now.AddMinutes(12));
        TickTwice(runner, [], false, now.AddMinutes(12), true);
        Equal(0, game.Calls.Count, "Another player cannot trigger a check.");
        runner.ObserveRecruitmentMessage(5, row, now.AddMinutes(13));
        game.OnAdvance = (mock, call) =>
        {
            Equal(ActionKind.ReadManual, call.Kind, "The warning authorizes only a timer check.");
            mock.State = mock.State with { ListingId = 101, SecondsRemaining = 1800 };
            return Progress.Done;
        };
        TickTwice(runner, [], false, now.AddMinutes(13), true);
        game.State = game.State with { SecondsRemaining = 1740 };
        TickTwice(runner, [], false, now.AddMinutes(14), true);
        True(game.Calls.Count == 1 && runner.Status.Contains("20:38"),
            "An actual 30-minute timer overrides both the estimate and the warning.");
    }
}

static void CheckScheduledTimerRefresh()
{
    foreach (var fromNotice in new[] { true, false })
    {
        var now = Beijing(20, 0);
        var game = new TestGame { NextSecondsRemaining = 600 };
        var runner = new RecruitmentRunner(game);
        var plan = Window("20:00", "21:00") with { RenewWhenRemainingMinutes = 10 };
        TickTwice(runner, [plan], true, now);
        runner.Tick([plan], true, now.AddSeconds(1));
        True(runner.IsBusy, "A scheduled renewal was queued.");
        if (fromNotice)
            runner.ObserveListing(5, game.State.ListingId, 3500, now.AddSeconds(2));
        else
            game.State = game.State with { SecondsRemaining = 3500 };
        TickTwice(runner, [plan], true, now.AddSeconds(2));
        Equal(1, game.Calls.Count, "A newer timer must stop the old scheduled renewal.");
        TickTwice(runner, [plan], true, now.AddHours(1));
        Equal(ActionKind.Stop, game.Calls[^1].Kind, "The scheduled cutoff is unchanged.");
    }
}

static void CheckManualCommentOverflow()
{
    const string error = "当前招募已跳过自动续期。游戏留言最多 2 行。";
    var game = new TestGame { State = new(5, 81, true, true, 299), Detail = error };
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);
    TickTwice(runner, [], false, now, autoRenewManual: true);
    game.OnAdvance = (_, call) =>
    {
        Equal(ActionKind.RenewManual, call.Kind, "Validate the verified listing before submitting.");
        return Progress.InvalidComment;
    };
    TickTwice(runner, [], false, now.AddSeconds(1), autoRenewManual: true);
    TickTwice(runner, [], false, now.AddMinutes(1), autoRenewManual: true);
    Equal(2, game.Calls.Count, "A length error is permanent for this listing, even after the retry interval.");
    Equal(error, runner.Status, "Preserve the reason while the rejected listing is active.");
    True(!runner.IsBusy && !game.Submitted && game.State.ListingId == 81, "Leave the current listing alone.");

    game.OnAdvance = null;
    game.State = game.State with { ListingId = 82 };
    TickTwice(runner, [], false, now.AddMinutes(2), autoRenewManual: true);
    TickTwice(runner, [], false, now.AddMinutes(2).AddSeconds(1), autoRenewManual: true);
    Equal(ActionKind.ReadManual, game.Calls[^2].Kind, "Verify the replacement listing separately.");
    Equal((ActionKind.RenewManual, 82UL), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "A valid new listing can renew normally.");
}

static void CheckManualInvalidCountdown()
{
    foreach (var seconds in new uint[] { 0, 3601 })
    {
        var game = new TestGame { State = new(5, 81, true, true, seconds) };
        var runner = new RecruitmentRunner(game);
        var now = Beijing(20, 0);
        TickTwice(runner, [], false, now, autoRenewManual: true);
        game.State = game.State with { SecondsRemaining = 3600 };
        TickTwice(runner, [], false, now.AddSeconds(14), autoRenewManual: true);
        Equal(ActionKind.ReadManual, game.Calls.Single().Kind, "An invalid countdown must not trigger an immediate retry or renewal.");
        TickTwice(runner, [], false, now.AddSeconds(16), autoRenewManual: true);
        Equal(2, game.Calls.Count, "An invalid countdown should be read again after the retry delay.");
        Equal(ActionKind.ReadManual, game.Calls[^1].Kind, "The retry should rediscover the timer before renewing.");
    }
}

static void CheckManualAutoRenewOptOut()
{
    var game = new TestGame();
    game.State = game.State with { Recruiting = true };
    var runner = new RecruitmentRunner(game);
    var now = Beijing(20, 0);

    TickTwice(runner, [], false, now);
    Equal(0, game.Calls.Count, "Manual renewal must be opt-in.");

    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.ReadManual, call.Kind, "The first action after opting in should read the live listing.");
        mock.State = mock.State with { ListingId = 81, SecondsRemaining = 301 };
        return Progress.Done;
    };
    TickTwice(runner, [], false, now.AddSeconds(1), autoRenewManual: true);

    game.OnAdvance = null;
    game.State = game.State with { SecondsRemaining = 300 };
    TickTwice(runner, [], false, now.AddSeconds(2));
    Equal(ActionKind.ReadManual, game.Calls.Single().Kind, "Opting out must prevent renewal at the threshold.");
    Equal(81UL, game.State.ListingId, "Opting out must leave the original recruitment in place.");
    True(!runner.IsBusy && game.State.Recruiting, "Opting out must not stop a manual recruitment.");
}

static void CheckManualAutoRenewSchedulePriority()
{
    const ulong originalListingId = 82;
    const ulong renewedListingId = 83;
    var game = new TestGame();
    game.State = game.State with { Recruiting = true };
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var start = Beijing(20, 0);

    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.ReadManual, call.Kind, "With scheduling disabled, discover the manual listing.");
        mock.State = mock.State with { ListingId = originalListingId, SecondsRemaining = 300 };
        return Progress.Done;
    };
    TickTwice(runner, [plan], false, start.AddSeconds(-3), autoRenewManual: true);
    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.RenewManual, originalListingId, true), (call.Kind, call.ListingId, call.MaySubmit),
            "The due manual renewal should be submitted before the scheduled slot starts.");
        mock.Submitted = true;
        return Progress.Waiting;
    };
    TickTwice(runner, [plan], false, start.AddSeconds(-2), autoRenewManual: true);

    runner.RequestReconciliation(game.State.Character, Schedule.Current([plan], start));
    game.OnAdvance = (_, call) =>
    {
        Equal((ActionKind.RenewManual, false), (call.Kind, call.MaySubmit),
            "The explicit enable leaves the earlier renewal pending with permission to read its receipt only.");
        return Progress.Waiting;
    };
    runner.Tick([plan], true, start, autoRenewManual: true);
    True(runner.IsBusy && !runner.HasListing, "Scheduled reconciliation must wait behind the submitted manual renewal.");

    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.RenewManual, false), (call.Kind, call.MaySubmit), "Read the pending receipt before native reconciliation.");
        mock.State = mock.State with { ListingId = renewedListingId, SecondsRemaining = 3600 };
        return Progress.Done;
    };
    runner.Tick([plan], true, start.AddSeconds(1), autoRenewManual: true);
    Equal(4, game.Calls.Count, "No scheduled native action should run until the manual receipt completes.");

    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.Reconcile, plan), (call.Kind, call.Plan), "Scheduling should now reconcile with the freshly renewed listing.");
        return Progress.Done;
    };
    TickTwice(runner, [plan], true, start.AddSeconds(2), autoRenewManual: true);
    True(runner.HasListing, "Matching scheduled reconciliation gives the scheduler control of the existing listing.");

    game.OnAdvance = null;
    game.State = game.State with { SecondsRemaining = 600 };
    TickTwice(runner, [plan], true, Beijing(20, 52), autoRenewManual: true);
    Equal((ActionKind.Renew, renewedListingId), (game.Calls[5].Kind, game.Calls[5].ListingId),
        "The adopted listing should follow the scheduled ten-minute threshold.");

    TickTwice(runner, [plan], true, Beijing(21, 0), autoRenewManual: true);
    Equal(ActionKind.Stop, game.Calls[6].Kind, "Only the scheduler-owned listing ends at a scheduled cutoff.");
    True(!game.State.Recruiting, "The scheduled cutoff should still end the adopted listing.");
}

static void CheckManualEnd()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var next = Window("21:00", "21:30", "下一场招募");
    Plan[] plans = [plan, next];
    TickTwice(runner, plans, true, Beijing(20, 0));
    game.State = game.State with { Recruiting = false, ListingId = 0, SecondsRemaining = null };
    TickTwice(runner, plans, true, Beijing(20, 10));
    True(!runner.HasListing && !runner.IsBusy, "A manually ended listing must not reopen in the same occurrence.");
    True(runner.Status.Contains("已手动中断", StringComparison.Ordinal), "The active occurrence should be visibly marked as manually interrupted.");
    TickTwice(runner, plans, true, Beijing(20, 59, seconds: 59));
    True(runner.Status.Contains("已手动中断", StringComparison.Ordinal), "The interruption should remain visible until the slot ends.");
    Equal(1, game.Calls.Count, "Only the original publication should have occurred.");

    TickTwice(runner, plans, true, Beijing(21, 0));
    Equal(ActionKind.Publish, game.Calls[^1].Kind, "The next configured slot should still start at its scheduled boundary.");
    Equal(next, game.Calls[^1].Plan, "The new listing must use the next slot's template.");
    True(!runner.Status.Contains("已手动中断", StringComparison.Ordinal), "The next slot must not inherit the interrupted status.");
    TickTwice(runner, plans, true, Beijing(21, 30));
    Equal(ActionKind.Stop, game.Calls[^1].Kind, "The next listing must still stop at its own boundary.");

    TickTwice(runner, plans, true, Beijing(20, 0, day: 6));
    Equal(ActionKind.Publish, game.Calls[^1].Kind, "The next daily occurrence of the interrupted plan should still start.");
    Equal(plan, game.Calls[^1].Plan, "The next day must republish the original plan.");
    Equal(4, game.Calls.Count, "Only the two later publications and scheduled stop may follow the first publication.");
}

static void CheckOverlappingManualEnds()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var first = Window("20:00", "22:00");
    var overlapping = Window("20:30", "21:00", "重叠排程");
    Plan[] plans = [first, overlapping];
    TickTwice(runner, plans, true, Beijing(20, 0));
    game.State = game.State with { Recruiting = false, ListingId = 0, SecondsRemaining = null };
    TickTwice(runner, plans, true, Beijing(20, 10));

    TickTwice(runner, plans, true, Beijing(20, 30));
    Equal(overlapping, game.Calls[^1].Plan, "An independent overlapping slot must run even if the earlier one was interrupted.");
    game.State = game.State with { Recruiting = false, ListingId = 0, SecondsRemaining = null };
    TickTwice(runner, plans, true, Beijing(20, 40));

    TickTwice(runner, plans, true, Beijing(21, 0));
    True(!runner.HasListing && !runner.IsBusy, "The earlier interrupted occurrence must not resume when the overlapping one ends.");
    Equal(2, game.Calls.Count, "Neither interrupted occurrence may be published twice.");
}

static void CheckManualEndAfterReload()
{
    var game = new TestGame();
    var interruptions = new List<InterruptedOccurrence>();
    var runner = new RecruitmentRunner(game, gameGlyphs: null, savedInterruptions: interruptions);
    var plan = Window("23:30", "00:30");
    var publishedAt = Beijing(23, 30);
    TickTwice(runner, [plan], true, publishedAt);
    game.State = game.State with { Recruiting = false, ListingId = 0, SecondsRemaining = null };
    TickTwice(runner, [plan], true, Beijing(23, 45));
    Equal(new InterruptedOccurrence(game.State.Character, plan.Id, publishedAt), interruptions.Single(),
        "Persist the exact character, plan, and scheduled cycle start.");

    var saved = System.Text.Json.JsonSerializer.Serialize(interruptions);
    var restored = System.Text.Json.JsonSerializer.Deserialize<List<InterruptedOccurrence>>(saved)!;
    var reloaded = new RecruitmentRunner(game, gameGlyphs: null, savedInterruptions: restored);
    var afterMidnight = Beijing(0, 10, day: 6);
    var edited = plan with { Comment = "已编辑的留言" };
    TickTwice(reloaded, [edited], true, afterMidnight);
    True(reloaded.IsInterrupted(edited, game.State.Character, afterMidnight), "Editing the note or passing midnight must not clear a current interruption.");
    True(!reloaded.IsInterrupted(edited, game.State.Character + 1, afterMidnight), "A character's manual stop must not suppress another character.");
    True(reloaded.Status.Contains("已手动中断", StringComparison.Ordinal), "An interrupted slot should still be visible after reload.");
    Equal(1, game.Calls.Count, "Reload must not reopen a manually ended publication.");
    True(!reloaded.IsInterrupted(edited, game.State.Character, Beijing(0, 30, day: 6)), "The mark should clear at the end of the interrupted occurrence.");
}

static void CheckInterruptAndResume()
{
    var game = new TestGame();
    var interruptions = new List<InterruptedOccurrence>();
    var runner = new RecruitmentRunner(game, gameGlyphs: null, savedInterruptions: interruptions);
    var plan = Window("20:00", "21:00");
    var next = Window("21:00", "21:30", "下一场招募");
    Plan[] plans = [plan, next];
    TickTwice(runner, plans, true, Beijing(20, 0));
    Equal(ActionKind.Publish, game.Calls.Single().Kind, "The first slot should begin normally.");

    var interruptAt = Beijing(20, 10);
    var occurrence = Schedule.Current(plans, interruptAt)!;
    True(runner.Interrupt(occurrence, game.State.Character), "Interrupt should persist an interruption for the current slot.");
    True(runner.IsInterrupted(plan, game.State.Character, interruptAt), "The current slot should immediately be marked as interrupted.");
    TickTwice(runner, plans, true, interruptAt);
    Equal(ActionKind.Stop, game.Calls[^1].Kind, "Interrupt should stop the listing owned by the current slot.");
    True(!game.State.Recruiting, "The game's recruitment should end after the stop completes.");
    TickTwice(runner, plans, true, Beijing(20, 11));
    True(runner.Status.Contains("已手动中断", StringComparison.Ordinal), "An explicit interruption should display the same slot status as a manual stop.");
    Equal(2, game.Calls.Count, "An interrupted slot must not automatically reopen.");

    var resumeAt = Beijing(20, 20);
    True(runner.Resume(occurrence, game.State.Character), "Resume should remove the current slot's interruption.");
    True(!runner.IsInterrupted(plan, game.State.Character, resumeAt) && interruptions.Count == 0,
        "The interrupted status and persisted record should clear on resume.");
    TickTwice(runner, plans, true, resumeAt);
    Equal(ActionKind.Publish, game.Calls[^1].Kind, "Resume should schedule a fresh publication for the effective slot.");
    Equal(plan, game.Calls[^1].Plan, "Publication after resuming must use the original slot's template.");

    TickTwice(runner, plans, true, Beijing(21, 0));
    Equal(ActionKind.Stop, game.Calls[^1].Kind, "A resumed listing should still end at its original planned time.");
    TickTwice(runner, plans, true, Beijing(21, 0, seconds: 1));
    Equal(ActionKind.Publish, game.Calls[^1].Kind, "The next slot should publish after the resumed slot ends.");
    Equal(next, game.Calls[^1].Plan, "The separate next slot must keep its own plan.");
    Equal(5, game.Calls.Count, "Only the expected stop/publish actions should have occurred.");
}

static void CheckInterruptDraft()
{
    var game = new TestGame { OnAdvance = (_, _) => Progress.Waiting };
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var now = Beijing(20, 0);
    TickTwice(runner, [plan], true, now);
    True(runner.IsBusy && !game.Submitted, "The native draft should still be preparing before it is submitted.");
    var occurrence = Schedule.Current([plan], now)!;
    True(runner.Interrupt(occurrence, game.State.Character), "Interrupt should work even when the draft is still being prepared.");
    game.OnAdvance = null;
    TickTwice(runner, [plan], true, now.AddSeconds(1));
    True(!runner.IsBusy && !game.State.Recruiting, "The pending draft must cancel without being submitted.");
    Equal(1, game.Calls.Count, "Do not advance the old draft once its slot is interrupted.");
}

static void CheckNaturalExpiration()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "22:00");
    TickTwice(runner, [plan], true, Beijing(20, 0));
    game.State = game.State with { CanOperate = false, SecondsRemaining = 540, WaitReason = "战斗中" };
    TickTwice(runner, [plan], true, Beijing(20, 51));
    True(runner.Status.Contains("战斗中") && runner.Status.Contains("续期"), "A delayed renewal should state its reason.");
    Equal(1, game.Calls.Count, "The renewal must defer while the character cannot operate the editor.");
    game.State = game.State with { Recruiting = false, ListingId = 0, SecondsRemaining = null };
    TickTwice(runner, [plan], true, Beijing(21, 0, seconds: 1));
    True(runner.HasListing, "Temporarily losing listing data while changing areas must not discard ownership.");

    game.State = game.State with { CanOperate = true };
    runner.Tick([plan], true, Beijing(21, 0, seconds: 2));
    TickTwice(runner, [plan], true, Beijing(21, 0, seconds: 3));
    Equal(2, game.Calls.Count, "A naturally expired listing should be republished once the editor is available.");
    Equal(ActionKind.Publish, game.Calls[^1].Kind, "A listing past its natural lifetime needs a fresh publication.");
}

static void CheckRowRemoval()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var unrelated = Window("19:00", "19:30");
    var plan = Window("20:00", "21:00");
    TickTwice(runner, [unrelated, plan], true, Beijing(20, 0));
    TickTwice(runner, [plan], true, Beijing(20, 1));
    True(runner.HasListing && !runner.IsBusy, "Changing the row index of a listing should not affect its ownership.");
    Equal(1, game.Calls.Count, "Removing an unrelated schedule must not stop or republish an active one.");
}

static void CheckScheduleMetadataEdit()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    TickTwice(runner, [plan], true, Beijing(20, 0));
    var listing = game.State.ListingId;
    var edited = plan with { Start = " 20：00 ", End = "22:00", RenewWhenRemainingMinutes = 12 };

    game.State = game.State with { SecondsRemaining = 660 };
    TickTwice(runner, [edited], true, Beijing(20, 5));
    Equal((ActionKind.Renew, listing, edited), (game.Calls[1].Kind, game.Calls[1].ListingId, game.Calls[1].Plan),
        "An updated renewal threshold should renew the same listing, rather than stop or republish it.");
    TickTwice(runner, [edited], true, Beijing(21, 0));
    Equal(2, game.Calls.Count, "The listing should remain open past the previous cutoff.");
    TickTwice(runner, [edited], true, Beijing(22, 0));
    Equal(ActionKind.Stop, game.Calls[^1].Kind, "The extended schedule should use the updated cutoff.");
    Equal(3, game.Calls.Count, "Changing scheduling metadata should skip all intermediate stop and publish actions.");
}

static void CheckPendingCutoffEdit()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "20:30");
    var start = Beijing(20, 0);
    runner.Tick([plan], true, start);
    var extended = plan with { End = "20:40" };
    game.OnAdvance = (mock, call) =>
    {
        Equal((ActionKind.Publish, true), (call.Kind, call.MaySubmit), "Extending the same draft should allow publication.");
        mock.Submitted = true;
        mock.State = mock.State with { Recruiting = true, ListingId = 99, SecondsRemaining = 3600 };
        return Progress.SettingsMismatch;
    };
    runner.Tick([extended], true, start.AddSeconds(1));
    runner.Tick([extended], true, start.AddSeconds(2));
    var shortened = extended with { End = "20:35" };
    game.OnAdvance = null;
    runner.Tick([shortened], true, start.AddSeconds(3));
    Equal(2, game.Calls.Count, "A second cutoff edit must not abandon the queued repair.");
    var repair = game.Calls[^1];
    Equal((ActionKind.Repair, 99UL, true), (repair.Kind, repair.ListingId, repair.MaySubmit),
        "The original listing should be corrected in place.");
    TickTwice(runner, [shortened], true, Beijing(20, 30));
    Equal(2, game.Calls.Count, "The original cutoff no longer applies.");
    TickTwice(runner, [shortened], true, Beijing(20, 35));
    Equal((ActionKind.Stop, 99UL), (game.Calls[^1].Kind, game.Calls[^1].ListingId), "Use the latest cutoff.");
}

static void CheckPendingThresholdEdit()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "22:00");
    TickTwice(runner, [plan], true, Beijing(20, 0));
    var listingId = game.State.ListingId;
    game.State = game.State with { SecondsRemaining = 600 };
    runner.Tick([plan], true, Beijing(20, 50));
    True(runner.IsBusy, "The old ten-minute threshold must queue a renewal.");
    var edited = plan with { RenewWhenRemainingMinutes = 5 };
    TickTwice(runner, [edited], true, Beijing(20, 50, seconds: 1));
    Equal(1, game.Calls.Count, "Lowering the threshold must cancel the unsubmitted renewal.");
    game.State = game.State with { SecondsRemaining = 300 };
    TickTwice(runner, [edited], true, Beijing(20, 55));
    Equal((ActionKind.Renew, listingId, edited), (game.Calls[^1].Kind, game.Calls[^1].ListingId, game.Calls[^1].Plan),
        "Renew the same listing when the new threshold is reached.");
}

static void CheckExtendDuringStop()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    TickTwice(runner, [plan], true, Beijing(20, 0));
    var listing = game.State.ListingId;
    runner.Tick([plan], true, Beijing(21, 0));
    True(runner.IsBusy, "The original cutoff should queue a stop.");

    var extended = plan with { End = "21:30" };
    TickTwice(runner, [extended], true, Beijing(21, 0, seconds: 1));
    Equal(1, game.Calls.Count, "Extending the schedule before its stop is submitted should leave the same listing open.");
    TickTwice(runner, [extended], true, Beijing(21, 30));
    Equal((ActionKind.Stop, listing), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "Only the later cutoff may stop the original listing.");
}

static void CheckListingSettingsEdit()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    TickTwice(runner, [plan], true, Beijing(20, 0));
    var listing = game.State.ListingId;
    var edited = plan with { Scope = RecruitmentScope.World };
    TickTwice(runner, [edited], true, Beijing(20, 5));
    Equal((ActionKind.Stop, listing, plan), (game.Calls[1].Kind, game.Calls[1].ListingId, game.Calls[1].Plan),
        "Changing the publication scope must first stop the listing published with the old settings.");
    TickTwice(runner, [edited], true, Beijing(20, 5, seconds: 1));
    Equal((ActionKind.Publish, edited), (game.Calls[2].Kind, game.Calls[2].Plan),
        "The new listing should use the changed publication settings.");
}

static void CheckPreview()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var now = Beijing(20, 0);
    runner.Preview(plan, now);
    runner.Tick([plan], false, now);
    Equal(ActionKind.Preview, game.Calls.Single().Kind, "Preview may only invoke the preview operation.");
    True(!game.Calls[0].MaySubmit && !runner.HasListing && !runner.IsBusy, "Preview cannot establish a tracked listing.");
    game.State = game.State with { Recruiting = true, ListingId = 100 };
    runner.Preview(plan, now);
    True(!runner.IsBusy, "Preview should wait if a real listing is active.");
}

static void CheckPreviewGuards()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var now = Beijing(19, 0);
    runner.Preview(plan, now, automationEnabled: true);
    True(!runner.IsBusy && runner.PreviewStatus?.Contains("暂停招募") == true, "An enabled schedule should produce an immediate, actionable preview message.");
    game.State = game.State with { Recruiting = true, ListingId = 100 };
    runner.Preview(plan, now, automationEnabled: true);
    True(!runner.IsBusy && runner.PreviewStatus?.Contains("已有招募") == true, "A real listing should be reported ahead of the schedule gate.");
    Equal(0, game.Calls.Count, "Preview must not interact with the native windows while a listing already exists.");
}

static void CheckPreviewWait()
{
    var game = new TestGame { OnAdvance = (_, _) => Progress.Waiting };
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var now = Beijing(20, 0);
    runner.Preview(plan, now);
    runner.Tick([plan], false, now);
    Equal(game.Detail, runner.PreviewStatus, "Pending native work should be shown beside the preview action.");
    runner.Tick([plan], false, now.AddSeconds(5));
    True(runner.IsBusy, "A newly opened native window needs time to get ready.");
    runner.Tick([plan], false, now.AddSeconds(6));
    True(!runner.IsBusy && runner.PreviewStatus?.Contains("未及时打开") == true, "Stalled previews must stop and show a result after six seconds.");

    runner.Preview(plan, now.AddSeconds(7));
    game.State = game.State with { CanOperate = false };
    runner.Tick([plan], false, now.AddSeconds(7));
    True(!runner.IsBusy && runner.PreviewStatus?.Contains("无法操作") == true, "If the game becomes unavailable, preview should stop at the next tick.");
    Equal(2, game.Calls.Count, "Never dispatch a native preview after the game becomes busy.");
}

static void CheckDraftBoundary()
{
    var game = new TestGame { OnAdvance = (_, _) => Progress.Waiting };
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    TickTwice(runner, [plan], true, Beijing(20, 59, seconds: 58));
    True(runner.IsBusy, "A draft may be pending just before the boundary.");
    runner.Tick([plan], true, Beijing(21, 0));
    Equal(1, game.Calls.Count, "The native draft must not advance after the schedule ends.");
    True(!runner.IsBusy && !runner.HasListing, "The pending draft should have been cancelled.");
}

static void CheckCancelledPublication()
{
    foreach (var confirmedCancellation in new[] { true, false })
    {
        var game = new TestGame();
        var runner = new RecruitmentRunner(game);
        var plan = Window("20:00", "21:00");
        var start = Beijing(20, 0);
        game.OnAdvance = (mock, call) =>
        {
            if (mock.Calls.Count == 1)
            {
                mock.Submitted = true;
                return Progress.Waiting;
            }
            True(!call.MaySubmit, "Pausing must prevent submission of the open cross-world confirmation.");
            mock.Submitted = !confirmedCancellation;
            return Progress.Blocked;
        };

        TickTwice(runner, [plan], true, start);
        runner.RequestReconciliation(0);
        runner.Tick([plan], false, start.AddSeconds(1));
        game.OnAdvance = null;
        TickTwice(runner, [plan], true, start.AddSeconds(20));
        Equal(confirmedCancellation, runner.HasListing,
            "Only a confirmed native cancellation makes retrying this occurrence safe.");
        Equal(confirmedCancellation ? 3 : 2, game.Calls.Count,
            "A potentially submitted publication still requires ownership verification.");
    }
}

static void CheckPendingReceipt()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    game.OnAdvance = (mock, call) =>
    {
        mock.Submitted = true;
        if (call.MaySubmit)
            return Progress.Waiting;
        mock.State = mock.State with { ListingId = 44, Recruiting = true };
        return Progress.Done;
    };
    TickTwice(runner, [plan], true, Beijing(20, 59, seconds: 58));
    runner.Tick([plan], true, Beijing(21, 0));
    True(!game.Calls[^1].MaySubmit && runner.HasListing, "Receiving an acknowledgement may continue, but pending dialog acknowledgement is forbidden after cutoff.");
    game.OnAdvance = null;
    TickTwice(runner, [plan], true, Beijing(21, 0, seconds: 1));
    Equal(ActionKind.Stop, game.Calls[^1].Kind, "A late listing should be recognized and promptly stopped.");
}

static void CheckReceiptWaitsForClose()
{
    RecruitmentReceiptRefresh refresh = default;
    True(!refresh.HasQueried && refresh.LastQuery == 0 && !refresh.AwaitingClose(true),
        "A fresh operation must not treat an already visible detail as a query it issued.");
    True(!refresh.ShouldRecheckMismatch(false), "Unsubmitted settings should not request a retry.");

    refresh.RecordQuery(100);
    True(refresh.HasQueried && refresh.LastQuery == 100 && refresh.ShouldRecheckMismatch(true),
        "One query with stale settings should permit a fresh read.");
    refresh.RecordClose();
    True(refresh.AwaitingClose(true) && refresh.AwaitingClose(true) && refresh.LastQuery == 100,
        "The same detail can remain visible across frames without being counted as a new query.");
    True(!refresh.AwaitingClose(false) && !refresh.AwaitingClose(true),
        "Observing closure resets the guard and allows a subsequent detail.");

    refresh.RecordQuery(250);
    True(refresh.HasQueried && refresh.LastQuery == 250 && !refresh.AwaitingClose(true),
        "A subsequent query supplies a new detail that can be checked for matching settings.");
}

static void CheckReceiptRetryLimit()
{
    RecruitmentReceiptRefresh refresh = default;
    for (var query = 1; query <= 3; query++)
    {
        refresh.RecordQuery(query * 100);
        Equal((long)query * 100, refresh.LastQuery, "The last successful query supplies the delay reference.");
        Equal(query < 3, refresh.ShouldRecheckMismatch(true), "Persistent mismatches should stop rechecking after the third query.");
        True(!refresh.ShouldRecheckMismatch(false), "An unsubmitted operation must not recheck even before it reaches the limit.");
    }

    refresh.RecordClose();
    refresh = default;
    True(!refresh.HasQueried && refresh.LastQuery == 0 && !refresh.AwaitingClose(true),
        "A new operation must not inherit the previous query or a pending closure.");
    refresh.RecordQuery(500);
    True(refresh.ShouldRecheckMismatch(true), "The retry limit must reset on the next operation.");
}

static void CheckRepairPublication()
{
    const ulong listingId = 0x1_0000_0200;
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00", "银泪湖狩猎") with
    {
        Scope = RecruitmentScope.World,
        MinimumItemLevel = 888,
        LockBeastmaster = true
    };
    var start = Beijing(20, 0);

    game.OnAdvance = (mock, call) =>
    {
        if (call.Kind == ActionKind.Publish)
        {
            mock.Submitted = true;
            mock.State = mock.State with { ListingId = listingId, Recruiting = true, SecondsRemaining = 3600 };
            return Progress.SettingsMismatch;
        }

        Equal((ActionKind.Repair, plan, 5UL, listingId, true),
            (call.Kind, call.Plan, call.Character, call.ListingId, call.MaySubmit),
            "Repair must apply the selected schedule in place, with the exact character and confirmed ID.");
        mock.Submitted = true;
        return Progress.Done;
    };
    TickTwice(runner, [plan], true, start);
    TickTwice(runner, [plan], true, start.AddSeconds(1));
    Equal(2, game.Calls.Count, "One publication and one update should suffice even if the countdown is already full.");
    True(runner.HasListing && runner.OwnedPlanId == plan.Id && !runner.IsBusy && game.State.Recruiting,
        "The corrected listing should enter regular schedule management.");

    game.OnAdvance = null;
    TickTwice(runner, [plan], true, Beijing(21, 0));
    Equal((ActionKind.Stop, listingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "The corrected listing keeps its exact ID and ends at the original cutoff.");
}

static void CheckRepairWaitsForFreshReceipt()
{
    const ulong listingId = 0x1_0000_0206;
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var start = Beijing(20, 0);
    var repairSubmissions = 0;
    game.OnAdvance = (mock, call) =>
    {
        if (call.Kind == ActionKind.Publish)
        {
            mock.Submitted = true;
            mock.State = mock.State with { ListingId = listingId, Recruiting = true, SecondsRemaining = 3600 };
            return Progress.SettingsMismatch;
        }

        Equal((ActionKind.Repair, listingId), (call.Kind, call.ListingId),
            "Receipt polling must stay on the in-flight repair and the original listing.");
        if (!mock.Submitted)
        {
            repairSubmissions++;
            mock.Submitted = true;
            return Progress.Waiting;
        }
        return Progress.Done;
    };

    TickTwice(runner, [plan], true, start);
    TickTwice(runner, [plan], true, start.AddSeconds(1));
    True(runner.IsBusy && runner.HasListing, "A stale result should keep the same managed repair in progress.");
    runner.Tick([plan], true, start.AddSeconds(3));
    Equal(1, repairSubmissions, "Rechecking the result must not submit a second update.");
    True(!runner.IsBusy && runner.HasListing, "A later matching receipt should finish the same repair.");
}

static void CheckRepairRenewal()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00") with { RenewWhenRemainingMinutes = 5 };
    var start = Beijing(20, 0);
    TickTwice(runner, [plan], true, start);
    var listingId = game.State.ListingId;
    game.State = game.State with { SecondsRemaining = 300 };

    game.OnAdvance = (mock, call) =>
    {
        Equal(listingId, call.ListingId, "Both the renewal and repair must address the owned listing.");
        if (call.Kind == ActionKind.Renew)
            return Progress.SettingsMismatch;

        Equal(ActionKind.Repair, call.Kind, "A confirmed renewal mismatch should request an in-place repair.");
        Equal(plan, call.Plan, "The repair should use the same saved schedule.");
        mock.Submitted = true;
        mock.State = mock.State with { SecondsRemaining = 3600 };
        return Progress.Done;
    };

    TickTwice(runner, [plan], true, start.AddMinutes(1));
    TickTwice(runner, [plan], true, start.AddMinutes(1).AddSeconds(1));
    TickTwice(runner, [plan], true, start.AddMinutes(2));
    Equal(3, game.Calls.Count, "The corrected renewal should resume normal timing without another immediate update.");
    True(runner.HasListing && !runner.IsBusy, "The repaired recruitment should remain under schedule management.");
}

static void CheckRepairFailure()
{
    const string actualDetails = "班次范围为跨服，游戏返回本服。";
    foreach (var failure in new[] { Progress.Blocked, Progress.SettingsMismatch })
    {
        const ulong listingId = 0x1_0000_0201;
        var game = new TestGame();
        var runner = new RecruitmentRunner(game);
        var plan = Window("20:00", "21:00");
        var start = Beijing(20, 0);

        game.OnAdvance = (mock, call) =>
        {
            if (call.Kind == ActionKind.Publish)
            {
                mock.Submitted = true;
                mock.State = mock.State with { ListingId = listingId, Recruiting = true, SecondsRemaining = 300 };
                return Progress.SettingsMismatch;
            }

            Equal((ActionKind.Repair, listingId), (call.Kind, call.ListingId),
                "Before cutoff the only correction may target the confirmed listing.");
            mock.Submitted = failure == Progress.SettingsMismatch;
            mock.Detail = actualDetails;
            return failure;
        };

        TickTwice(runner, [plan], true, start);
        TickTwice(runner, [plan], true, start.AddSeconds(1));
        TickTwice(runner, [plan], true, start.AddMinutes(10));
        Equal(2, game.Calls.Count, "A terminal repair result must not cause a repeated update or publication.");
        True(runner.Status.Contains(actualDetails, StringComparison.Ordinal),
            "The terminal repair status should keep the actual mismatching field visible.");
        True(game.State.Recruiting, "A failed repair must leave the verified listing live until cutoff.");

        game.OnAdvance = null;
        TickTwice(runner, [plan], true, Beijing(21, 0));
        Equal((ActionKind.StopMismatched, listingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
            "At cutoff the plugin must stop only the exact verified mismatched listing.");
        True(!game.State.Recruiting, "The mismatched listing should not outlive the scheduled cutoff.");
    }
}

static void CheckRepairCutoff()
{
    const ulong listingId = 0x1_0000_0202;
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var start = Beijing(20, 59, seconds: 56);

    game.OnAdvance = (mock, call) =>
    {
        if (call.Kind == ActionKind.Publish)
        {
            mock.Submitted = true;
            mock.State = mock.State with { ListingId = listingId, Recruiting = true, SecondsRemaining = 3600 };
            return Progress.SettingsMismatch;
        }

        Equal((ActionKind.Repair, listingId), (call.Kind, call.ListingId), "The pending correction must use the verified ID.");
        return Progress.Waiting;
    };
    TickTwice(runner, [plan], true, start);
    TickTwice(runner, [plan], true, start.AddSeconds(1));
    True(runner.IsBusy && !game.Submitted, "The repair draft should be waiting without a native submission.");

    game.OnAdvance = null;
    var cutoff = Beijing(21, 0);
    TickTwice(runner, [plan], true, cutoff);
    runner.Tick([plan], true, cutoff.AddSeconds(1));
    Equal(1, game.Calls.Count(call => call.Kind == ActionKind.Repair && call.MaySubmit),
        "At the cutoff the still-open repair must lose permission to submit.");
    Equal((ActionKind.StopMismatched, listingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "The original mismatched listing still needs to stop at the cutoff.");
}

static void CheckLateMismatch()
{
    const ulong listingId = 0x1_0000_0205;
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");

    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.Publish, call.Kind, "Only the original in-flight publication may finish its acknowledgement.");
        mock.Submitted = true;
        if (call.MaySubmit)
            return Progress.Waiting;
        mock.State = mock.State with { ListingId = listingId, Recruiting = true, SecondsRemaining = 3600 };
        return Progress.SettingsMismatch;
    };
    TickTwice(runner, [plan], true, Beijing(20, 59, seconds: 58));

    var cutoff = Beijing(21, 0);
    runner.Tick([plan], true, cutoff);
    game.OnAdvance = null;
    TickTwice(runner, [plan], true, cutoff.AddSeconds(1));

    Equal(0, game.Calls.Count(call => call.Kind == ActionKind.Repair), "A late mismatch must never open another editing operation.");
    Equal((ActionKind.StopMismatched, listingId), (game.Calls[^1].Kind, game.Calls[^1].ListingId),
        "The late receipt must still be tracked and promptly stopped by exact ID.");
}

static void CheckRepairReplacement()
{
    const ulong listingId = 0x1_0000_0203;
    const ulong replacementId = 0x1_0000_0300;
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00");
    var start = Beijing(20, 0);

    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.Publish, call.Kind, "A replacement must not receive updates intended for the original listing.");
        mock.Submitted = true;
        mock.State = mock.State with { ListingId = listingId, Recruiting = true, SecondsRemaining = 3600 };
        return Progress.SettingsMismatch;
    };
    TickTwice(runner, [plan], true, start);
    game.State = game.State with { ListingId = replacementId };

    TickTwice(runner, [plan], true, start.AddSeconds(1));
    TickTwice(runner, [plan], true, Beijing(21, 0));
    Equal(1, game.Calls.Count, "No edit or cutoff stop should be dispatched to the replacement.");
    True(game.State is { Recruiting: true, ListingId: replacementId }, "The other listing should remain untouched.");
}

static void CheckPresetMismatch()
{
    const ulong listingId = 0x1_0000_0204;
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var preset = Window("20:00", "21:00");
    var start = Beijing(20, 0);

    game.OnAdvance = (mock, call) =>
    {
        Equal(ActionKind.Publish, call.Kind, "A direct preset must stay outside scheduled automatic repair.");
        mock.Submitted = true;
        mock.State = mock.State with { ListingId = listingId, Recruiting = true, SecondsRemaining = 3600 };
        return Progress.SettingsMismatch;
    };
    runner.PublishPreset(preset, start);
    TickTwice(runner, [], false, start);
    TickTwice(runner, [], false, start.AddMinutes(1));
    Equal(1, game.Calls.Count, "The independent preset is not edited or stopped by schedule repair.");
    True(!runner.HasListing && !runner.IsBusy && game.State is { Recruiting: true, ListingId: listingId },
        "An independent mismatched preset must not be adopted as a scheduled listing.");
}

static void CheckSwitchCharacterDoesNotStallSlot()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00", "主号狩猎");
    var start = Beijing(20, 0);

    TickTwice(runner, [plan], true, start);
    True(runner.HasListing && runner.OwnedPlanId == plan.Id, "Main character should own the active scheduled listing.");

    // Log out, then log in as an alt character where automation is disabled for that character.
    game.State = game.State with { Character = 0, ListingId = 0, Recruiting = false, SecondsRemaining = null };
    runner.Tick([plan], false, start.AddMinutes(1));
    game.State = game.State with { Character = 99, ListingId = 0, Recruiting = false, SecondsRemaining = null };
    runner.Tick([plan], false, start.AddMinutes(2));
    True(!runner.HasListing, "Switching to another character should release the old character's tracked listing.");

    // Return to main character whose listing ended during logout; current slot must republish cleanly.
    game.State = game.State with { Character = 5, ListingId = 0, Recruiting = false, SecondsRemaining = null };
    TickTwice(runner, [plan], true, start.AddMinutes(3));
    Equal(2, game.Calls.Count, "Returning to the main character should republish the active slot without stalling.");
    Equal((ActionKind.Publish, 5UL), (game.Calls[^1].Kind, game.Calls[^1].Character), "Republish must belong to the main character.");
    True(runner.HasListing, "Republished listing should be tracked again.");
}

static void CheckUnverifiedPublicationRetainsReasonAndClearsOnPause()
{
    var game = new TestGame();
    var runner = new RecruitmentRunner(game);
    var plan = Window("20:00", "21:00", "状态保留测试");
    var start = Beijing(20, 0);

    TickTwice(runner, [plan], true, start);
    // Simulate external replacement on the same character.
    game.State = game.State with { ListingId = 9999, Recruiting = true };
    runner.Tick([plan], true, start.AddMinutes(1));
    True(runner.Status.Contains("原招募已变更", StringComparison.Ordinal), "External replacement should explain why automation paused.");

    // Temporary logout overwrites Status; returning must restore the unverified reason.
    game.State = game.State with { Character = 0, ListingId = 0, Recruiting = false };
    runner.Tick([plan], true, start.AddMinutes(2));
    True(runner.Status.Contains("等待登录", StringComparison.Ordinal), "Logged-out tick updates status to waiting for login.");

    game.State = game.State with { Character = 5, ListingId = 0, Recruiting = false };
    runner.Tick([plan], true, start.AddMinutes(3));
    True(runner.Status.Contains("原招募已变更", StringComparison.Ordinal), "Returning should restore the unverified reason instead of keeping login text.");
    Equal(1, game.Calls.Count, "Unverified marker still prevents automatic duplicate publication.");

    // Pausing explicitly resets the unverified guard so restarting automation can publish again.
    runner.RequestReconciliation(0);
    runner.Tick([plan], false, start.AddMinutes(4));
    TickTwice(runner, [plan], true, start.AddMinutes(5));
    Equal(2, game.Calls.Count, "Explicit pause and restart should allow publishing the slot again.");
}

static void CheckSelectiveCommentFilterRewrite()
{
    HashSet<char> allowed = [];
    // The first split of a three-character match can itself be blocked.
    const string original = "开敏感和甲乙丙尾";
    static string Mask(string text) => text
        .Replace("敏感", "**")
        .Replace("甲乙丙", "***")
        .Replace("甲.乙丙", "****")
        .Replace("甲.乙.丙", "*****");

    var result = RecruitmentCommentFilter.Analyze(original, allowed, Mask);
    True(result.Available && result.Error is null, "Selective rewrite should succeed.");
    Equal("开敏.感和甲乙.丙尾", result.PublishText, "Try another split point before inserting more punctuation.");
    Equal(result.PublishText, Mask(result.PublishText!), "The selected rewrite must pass the native filter cleanly.");
}

static void CheckPlanDurationFormatting()
{
    Equal("1 小时", Window("20:00", "21:00").FormatDuration(), "Whole hours omit trailing zero minutes.");
    Equal("45 分钟", Window("20:15", "21:00").FormatDuration(), "Sub-hour windows show minutes only.");
    Equal("10 小时 39 分", Window("23:21", "10:00").FormatDuration(), "Overnight windows include the next-day span.");
    Equal<string?>(null, Window("20:00", "20:00").FormatDuration(), "Invalid equal times return null.");
}

static Plan Window(string start, string end, string comment = "狩猎组队") => new() { Start = start, End = end, Comment = comment };

static DateTimeOffset Beijing(int hour, int minute, int day = 5, int seconds = 0)
    => new(2026, 12, day, hour, minute, seconds, TimeSpan.FromHours(8));

static void TickTwice(RecruitmentRunner runner, Plan[] plans, bool enabled, DateTimeOffset at, bool autoRenewManual = false)
{
    runner.Tick(plans, enabled, at, autoRenewManual);
    runner.Tick(plans, enabled, at.AddMilliseconds(250), autoRenewManual);
}

static void True(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static void Equal<T>(T expected, T actual, string message)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{message} Expected {expected}, got {actual}.");
}

internal sealed record GameCall(ActionKind Kind, Plan Plan, ulong Character, ulong ListingId, bool MaySubmit);

internal sealed class TestGame : IRecruitmentGame
{
    private ulong nextListingId = 0x1_0000_0064;
    public RecruitmentState State { get; set; } = new(5, 0, false, true);
    public bool Submitted { get; set; }
    public ManualEdit? PendingManualEdit { get; set; }
    public bool VerifiedManualDetail { get; set; }
    public bool AwaitingRequestedDetail { get; set; }
    public ulong ObservedReconcileListingId { get; set; }
    public uint? NextSecondsRemaining { get; set; } = 3600;
    public string Detail { get; set; } = "Waiting for mock response.";
    public List<GameCall> Calls { get; } = [];
    public int Resets { get; private set; }
    public Func<TestGame, GameCall, Progress>? OnAdvance { get; set; }

    public RecruitmentState Read() => State;

    public void UpdateReceiptTimer(ulong character, ulong listingId, uint? seconds)
    {
        if (State.Character == character && State.ListingId == listingId && listingId != 0)
            State = State with { ListingId = seconds.HasValue ? listingId : 0, SecondsRemaining = seconds };
    }

    public Progress Advance(ActionKind action, Plan plan, ulong character, ulong listingId, bool maySubmit)
    {
        GameCall call = new(action, plan, character, listingId, maySubmit);
        Calls.Add(call);
        if (OnAdvance is { } advance)
            return advance(this, call);

        if (action is ActionKind.Publish or ActionKind.Renew or ActionKind.RenewManual)
        {
            Submitted = true;
            State = State with { ListingId = nextListingId++, Recruiting = true, SecondsRemaining = NextSecondsRemaining };
        }
        else if (action is ActionKind.Stop or ActionKind.StopMismatched)
        {
            Submitted = true;
            State = State with { ListingId = 0, Recruiting = false, SecondsRemaining = null };
        }

        return Progress.Done;
    }

    public void Reset()
    {
        Resets++;
        Submitted = false;
        PendingManualEdit = null;
        VerifiedManualDetail = false;
        AwaitingRequestedDetail = false;
        ObservedReconcileListingId = 0;
    }
}
