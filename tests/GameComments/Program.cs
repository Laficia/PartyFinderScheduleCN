using Dalamud.Interface.GameFonts;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;
using PartyFinderScheduleCN;

if (args.Length == 0)
{
    Console.WriteLine("Skipped CN game data checks. Pass the client's game/sqpack folder to run them.");
    return;
}
if (args.Length != 1)
    throw new ArgumentException("Pass the path to the CN client's game/sqpack folder.");

using var game = new GameData(args[0], new LuminaOptions { DefaultExcelLanguage = Language.ChineseSimplified });
var addons = game.GetExcelSheet<Addon>() ?? throw new Exception("CN Addon sheet not found.");
var warning = addons.GetRow(13742).Text;
var hunt = addons.GetRow(8613).Text.ExtractText();
// The client substitutes the recruitment category into the warning's <string(lstr1)>.
if (!RecruitmentPrompt.IsCrossWorldHunt(warning.ExtractText(false, hunt)))
    throw new Exception("CN cross-world hunt warning was not recognized.");
if (RecruitmentPrompt.IsCrossWorldHunt(warning.ExtractText(false, "危命任务")) ||
    RecruitmentPrompt.IsCrossWorldHunt(warning.ExtractText()))
    throw new Exception("A different or unresolved recruitment category must never be auto-confirmed.");
Console.WriteLine("CN cross-world recruitment prompt checks passed.");

var font = game.GetFile("common/font/chnaxis_120.fdt") ?? throw new FileNotFoundException("CN Axis 12 not found.");
var layout = new CommentLayout(new FdtReader(font.Data));
var checks = 0;

void Check(string text, int bytes, int lines, int overflow = -1, int? second = null)
{
    var m = layout.Measure(text);
    var valid = bytes <= 192 && lines <= 2;
    if (m.Bytes != bytes || m.Lines != lines || m.OverflowIndex != overflow ||
        (second.HasValue && m.SecondLineIndex != second) || valid != (layout.Validate(text) is null))
        throw new Exception($"Expected {bytes}B / {lines} lines / overflow {overflow} / second {second}, got {m}.");
    checks++;
}

// CN recruitment field still has 19 bytes left when the second line fills.
const string first = "豆豆柴7A晚车 \uE0C0海岸19:00\uE0C0红茶19:30\uE0C0 水晶塔20:00 \uE0C0 银泪湖";
const string second = "20:30\uE0C0伊修加德 接银泪湖后，奥咕的哈山 瓦丘恩佩洛发车，豆豆柴A车通";
const string two = first + second;
Check(two, 173, 2, second: first.Length);
Check(two + "知", 176, 3, two.Length, first.Length);
Check(two + "知群：1234567890", 192, 3, two.Length, first.Length);
Check("豆豆柴7A每日午车菜单\uE036银泪湖12:00发车，\uE036后接伊修加德-水晶塔，每车间隔5分钟，\uE036全程落地开，约40分钟36只7A，救救狗区", 165, 2);
Check(new string('中', 64), 192, 2);
Check(new string('中', 65), 195, 0);
Check(new string('\uE036', 64), 192, 2);
Check(new string('\uE0C0', 38), 114, 2, second: 19);
Check(new string('\uE0C0', 39), 117, 3, 38, 19);
Check(new string('1', 51), 51, 1);
Check(new string('1', 102), 102, 2, second: 51);
Check(new string('1', 103), 103, 3, 102, 51);
Check(new string('i', 192), 192, 2);
Check(new string('i', 193), 193, 0);
Check(new string('i', 196), 196, 0);
Check("", 0, 0);
Check("银泪湖", 9, 1);
Check(string.Concat(Enumerable.Repeat("😀", 34)), 136, 2);

foreach (var limit in new[] { layout, new CommentLayout(null) })
{
    if (limit.Validate(new string('1', 103)) is null || limit.Validate("开车\u2028集合") is null ||
        limit.Validate("欢迎参加狩猎") is not null || limit.Validate(null) is not null)
        throw new Exception("Width, line separator or empty native draft check failed.");
    checks++;
}

void Native(byte[] raw, bool valid, bool storable)
{
    var original = raw.ToArray();
    var error = NativeComment.Validate(raw, layout);
    if ((error is null) != valid || NativeComment.CanStore(raw) != storable || !original.SequenceEqual(raw))
        throw new Exception($"Unexpected result for {raw.Length} native bytes: {error ?? "accepted"}.");
    checks++;
}

var full = System.Text.Encoding.UTF8.GetBytes(two);
var digits = System.Text.Encoding.UTF8.GetBytes(new string('1', 102));
byte[] icon = [2, (byte)Lumina.Text.Payloads.MacroCode.Icon, 2, 2, 3];
byte[] color = [2, (byte)Lumina.Text.Payloads.MacroCode.Color, 2, 2, 3];
Native([], true, false);
Native(full, true, true);
Native([.. full, .. "知"u8], false, true);
Native([.. digits, .. color], true, true);
Native([.. digits, .. icon], false, true);
Native([.. "银泪湖"u8, .. icon, .. "发车"u8], true, true);
Native([.. digits, 2, 0x2E, 3, 2, 3, 3], false, false); // Auto-translate, variable visible width.
Native([.. "集合"u8, 2, (byte)Lumina.Text.Payloads.MacroCode.NewLine, 1, 3], false, false);
Native([65, 0, 66], false, false);
Native([0xC3, 0x28], false, false);
Native([2, 0x12, 4], false, false);
Native([.. new byte[193]], false, false);

byte[] formatted = [.. "银泪湖"u8, .. icon, .. color, .. "测试"u8, .. icon, .. "模拟"u8];
var before = formatted.ToArray();
var text = NativeComment.VisibleText(formatted)!;
foreach (var separator in new[] { ".", "·", "-" })
{
    var changed = text.Replace("测试", "测" + separator + "试").Replace("模拟", "模" + separator + "拟");
    var bytes = NativeComment.WithSeparators(formatted, changed, layout);
    byte[] expected = [.. "银泪湖"u8, .. icon, .. color, .. System.Text.Encoding.UTF8.GetBytes("测" + separator + "试"),
        .. icon, .. System.Text.Encoding.UTF8.GetBytes("模" + separator + "拟")];
    if (bytes is null || !bytes.SequenceEqual(expected) || !formatted.SequenceEqual(before))
        throw new Exception("Punctuation must not change native payloads or modify the original preset.");
    checks++;
}
if (NativeComment.WithSeparators(formatted, text.Replace("测试", "**"), layout) is not null ||
    NativeComment.WithSeparators(formatted, text.Replace("测试", "测/试"), layout) is not null ||
    NativeComment.WithSeparators(digits, new string('1', 51) + "." + new string('1', 51), layout) is not null)
    throw new Exception("Reject destructive edits or an added third line.");
checks++;

Console.WriteLine($"{checks} comment layout checks passed.");
