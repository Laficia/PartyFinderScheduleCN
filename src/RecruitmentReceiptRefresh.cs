namespace PartyFinderScheduleCN;

internal enum RecruitmentStage { Initial, Board, Detail, Editor, Reopen, ConfirmDraft, RepairSubmit, Result, ReceiptBoard, ReceiptDetail }
internal enum DialogResponse { Wait, Confirm, Cancel }

internal static class RecruitmentConfirmation
{
    // The editor can disappear a tick before SelectYesno is visible. The old
    // recruitment flag may still be set while we have already entered receipt lookup.
    internal static bool Pending(RecruitmentStage stage, bool submitted, bool crossWorldHunt, bool answered) =>
        submitted && crossWorldHunt && !answered &&
        stage is RecruitmentStage.Result or RecruitmentStage.ReceiptBoard or RecruitmentStage.ReceiptDetail;

    internal static DialogResponse Decide(ActionKind action, bool pending, bool sameCharacter, bool multiple,
        string? prompt, bool maySubmit)
    {
        if (!pending || !sameCharacter || multiple ||
            action is not (ActionKind.Publish or ActionKind.Renew or ActionKind.RenewManual or ActionKind.Repair) ||
            prompt is null || !RecruitmentPrompt.IsCrossWorldHunt(prompt))
            return DialogResponse.Wait;
        return maySubmit ? DialogResponse.Confirm : DialogResponse.Cancel;
    }
}

// An update can withdraw the old listing and return a different number.
// Keep the original native bytes, including game symbols, for this operation only.
internal sealed record HuntRenewal(ulong Character, ulong Listing, ushort Duty, ushort ItemLevel, uint JoinFlags,
    byte[] Comment, uint Seconds)
{
    internal bool MatchesReplacement(ActionKind action, bool confirmed, bool queried, ulong previousId, HuntRenewal? current) =>
        action is ActionKind.Renew or ActionKind.RenewManual && confirmed && queried &&
        current is { Listing: not 0 } && current.Character == Character && previousId == Listing && current.Listing != Listing &&
        current.Duty == Duty && current.ItemLevel == ItemLevel && current.JoinFlags == JoinFlags &&
        current.Comment.AsSpan().SequenceEqual(Comment) && Seconds is > 0 and <= 3600 &&
        current.Seconds <= 3600 && current.Seconds > Seconds + 10;
}

internal struct RecruitmentReceiptRefresh
{
    private const int MaximumMismatchQueries = 3;
    private int queries;
    private bool waitingForClose;

    internal long LastQuery { get; private set; }
    internal readonly bool HasQueried => queries != 0;

    // The detail addon can become ready a frame before its owner, buttons or timer.
    // Only wait on a query we sent. A nonzero, different owner is a hard mismatch.
    internal readonly bool AwaitingManualReceipt(ulong character, ulong owner, ulong id, bool canEnd, uint seconds) =>
        HasQueried && character != 0 && (owner == 0 || owner == character) &&
        (owner == 0 || id == 0 || !canEnd || seconds is 0 or > 3600);

    // CN Addon 2215 displays whole minutes rounded up. This is a consistency
    // check only: deriving seconds from this label could authorize an early edit.
    internal static int VisibleMinutes(string text)
    {
        var value = text.AsSpan().Trim();
        return value.Length >= 4 && value.StartsWith("剩余") && value.EndsWith("分") &&
               int.TryParse(value[2..^1], out var minutes) && minutes is > 0 and <= 60 ? minutes : 0;
    }

    internal static bool ConflictingTimer(int minutes, uint seconds) =>
        minutes != 0 && (seconds <= (minutes - 1) * 60 || seconds > minutes * 60);

    internal readonly bool ShouldRecheckMismatch(bool submitted) => submitted && queries < MaximumMismatchQueries;

    internal void RecordQuery(long timestamp)
    {
        LastQuery = timestamp;
        queries++;
    }

    internal void RecordClose() => waitingForClose = true;

    internal bool AwaitingClose(bool visible)
    {
        if (!visible)
            waitingForClose = false;
        return waitingForClose;
    }
}
