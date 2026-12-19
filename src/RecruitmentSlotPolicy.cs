namespace PartyFinderScheduleCN;

internal static class RecruitmentSlotPolicy
{
    public static bool UnlockVacancies(Span<ulong> slots, ReadOnlySpan<ulong> members, uint groups, uint count,
        ulong beastmasterOnly)
    {
        if (groups != 1 || count is < 2 or > 8 || slots.Length < count || members.Length < count)
            return false;

        var changed = false;
        for (var index = 1; index < count; index++)
        {
            var mask = slots[index];
            if (members[index] != 0 || mask is 0 or ulong.MaxValue || mask == beastmasterOnly)
                continue;

            slots[index] = ulong.MaxValue;
            changed = true;
        }
        return changed;
    }
}
