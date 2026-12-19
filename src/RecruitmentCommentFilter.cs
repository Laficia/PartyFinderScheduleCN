using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.System.String;

namespace PartyFinderScheduleCN;

internal sealed unsafe partial class RecruitmentCommentFilter
{
    // The original game function masks a temporary Utf8String in place. No hooks or native settings changes are needed.
    private const string FilterSignature = "48 89 74 24 ?? 57 48 83 EC ?? 48 83 79 ?? ?? 48 8B FA 48 8B F1 0F 84 ?? ?? ?? ?? 48 89 5C 24";
    private const string FrameworkMemberSignature = "48 8B 81 ?? ?? ?? ?? 48 85 C0 74 ?? 48 8B D3 48 8B C8 E8 ?? ?? ?? ??";
    private readonly delegate* unmanaged<nint, Utf8String*, void> filter;
    private readonly int frameworkMemberOffset;

    public bool IsSupported => filter != null;

    public RecruitmentCommentFilter(ISigScanner scanner, IPluginLog log)
    {
        try
        {
            var functions = scanner.ScanAllText(FilterSignature);
            var members = scanner.ScanAllText(FrameworkMemberSignature);
            if (functions.Length != 1 || members.Length != 1)
                return;

            var member = (byte*)members[0];
            var offset = *(int*)(member + 3);
            var callTarget = member + 23 + *(int*)(member + 19);
            if (offset < 0 || offset > sizeof(Framework) - sizeof(nint) || offset % sizeof(nint) != 0 ||
                (nint)callTarget != functions[0])
                return;

            frameworkMemberOffset = offset;
            filter = (delegate* unmanaged<nint, Utf8String*, void>)functions[0];
        }
        catch (Exception error)
        {
            log.Warning(error, "无法定位国服游戏的留言过滤功能。");
        }
    }

    public CommentFilterResult Analyze(string original, IReadOnlySet<char> gameGlyphs, Func<string, bool>? fits = null) =>
        Analyze(original, gameGlyphs, Mask, fits);

    private string? Mask(string text)
    {
        if (filter == null)
            return null;
        var framework = Framework.Instance();
        if (framework == null)
            return null;
        var instance = *(nint*)((byte*)framework + frameworkMemberOffset);
        if (instance == 0)
            return null;

        var native = Utf8String.FromString(text);
        if (native == null)
            return null;
        try
        {
            filter(instance, native);
            return native->ToString();
        }
        finally
        {
            native->Dtor(true);
        }
    }
}
