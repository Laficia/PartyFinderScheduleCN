using System.Collections.Concurrent;
using System.Numerics;
using Dalamud;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;

namespace PartyFinderScheduleCN;

internal sealed class GameCommentSymbols(IReadOnlyList<GameCommentSymbols.Glyph> glyphs, int lineHeight)
{
    private const float FontSize = 16;
    private const string FontPath = "common/font/chnaxis_140.fdt";

    internal sealed record Glyph(char Character, int Width, int Height, int Advance, int OffsetY, byte[] Alpha);
    private sealed record Placement(Glyph Glyph, int RectIndex, int Width, int Height);

    public IReadOnlySet<char> Allowed { get; } = glyphs.Select(glyph => glyph.Character).ToHashSet();
    public IReadOnlyList<char> OrderedGlyphs { get; } = glyphs.Select(glyph => glyph.Character).OrderBy(ch => ch).ToArray();

    public static CommentLayout LoadCommentLayout(IDataManager data, IPluginLog log)
    {
        try
        {
            var file = data.GetFile("common/font/chnaxis_120.fdt") ?? throw new InvalidOperationException("未找到招募字体表。");
            var font = new FdtReader(file.Data);
            if (font.FontHeader.Size != 12 || font.FontHeader.LineHeight <= 0 || font.FindGlyph('中') is null)
                throw new InvalidOperationException("招募字体表与当前版本不符。");
            return new(font);
        }
        catch (Exception error)
        {
            log.Warning(error, "无法读取招募字体表，将保守估算留言行数。");
            return new(null);
        }
    }

    public static GameCommentSymbols Load(IDataManager data, IPluginLog log)
    {
        try
        {
            var file = data.GetFile(FontPath) ?? throw new InvalidOperationException("未找到国服字体表。");
            var font = new FdtReader(file.Data);
            if (font.FontHeader.LineHeight is < 1 or > 128)
                throw new InvalidOperationException("国服字体表的行高无效。");

            var textures = new Dictionary<int, (int Width, int Height, byte[] Pixels)>();
            var result = new List<Glyph>();
            foreach (var glyph in font.Glyphs)
            {
                if (glyph.CharInt is < 0xE000 or > 0xF8FF || glyph.BoundingWidth == 0 || glyph.BoundingHeight == 0 || glyph.AdvanceWidth <= 0)
                    continue;

                if (!textures.TryGetValue(glyph.TextureFileIndex, out var texture))
                {
                    var tex = data.GetFile<TexFile>($"common/font/font_chn_{glyph.TextureFileIndex + 1}.tex")
                        ?? throw new InvalidOperationException("未找到国服字体贴图。");
                    texture = (tex.Header.Width, tex.Header.Height, tex.ImageData);
                    if (checked(texture.Width * texture.Height * 4) != texture.Pixels.Length)
                        throw new InvalidOperationException("国服字体贴图尺寸无效。");
                    textures.Add(glyph.TextureFileIndex, texture);
                }

                var width = (int)glyph.BoundingWidth;
                var height = (int)glyph.BoundingHeight;
                if (glyph.TextureOffsetX + width > texture.Width || glyph.TextureOffsetY + height > texture.Height)
                    throw new InvalidOperationException("游戏图标超出了字体贴图范围。");

                var alpha = new byte[width * height];
                var hasInk = false;
                for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var offset = ((glyph.TextureOffsetY + y) * texture.Width + glyph.TextureOffsetX + x) * 4;
                    var pixel = texture.Pixels[offset + glyph.TextureChannelByteIndex];
                    alpha[y * width + x] = pixel;
                    hasInk |= pixel != 0;
                }
                if (hasInk)
                    result.Add(new((char)glyph.CharInt, width, height, glyph.AdvanceWidth, glyph.CurrentOffsetY, alpha));
            }
            return new(result.DistinctBy(glyph => glyph.Character).ToArray(), font.FontHeader.LineHeight);
        }
        catch (Exception error)
        {
            log.Warning(error, "读取国服游戏图标失败，暂时仅接受普通文字。");
            return new([], 1);
        }
    }

    public IFontHandle CreateFont(IFontAtlas atlas)
    {
        var placements = new ConcurrentDictionary<nint, Placement[]>();
        return atlas.NewDelegateFontHandle(toolkit =>
        {
            toolkit.OnPreBuild(pre =>
            {
                pre.Font = pre.AddDalamudAssetFont(DalamudAsset.NotoSansCjkMedium,
                    new()
                    {
                        SizePx = FontSize,
                        GlyphRanges =
                        [
                            '\u0020', '\u00FF',
                            '\u2000', '\u206F',
                            '\u2190', '\u21FF',
                            '\u2460', '\u24FF',
                            '\u2500', '\u25FF',
                            '\u2600', '\u26FF',
                            '\u2700', '\u27BF',
                            '\u3000', '\u30FF',
                            '\u3400', '\u4DBF',
                            '\u4E00', '\u9FFF',
                            '\uFF00', '\uFFEF',
                            '\0'
                        ]
                    });
                if (glyphs.Count == 0)
                    return;

                var scale = FontSize * pre.Scale / lineHeight;
                var key = AtlasKey(pre.NewImAtlas);
                placements[key] = glyphs.Select(glyph => Reserve(pre.NewImAtlas, pre.Font, glyph, scale)).ToArray();
                pre.DisposeWithAtlas(() => placements.TryRemove(key, out _));
            });
            toolkit.OnPostBuild(post =>
            {
                if (placements.TryRemove(AtlasKey(post.NewImAtlas), out var bake))
                    Bake(post.NewImAtlas, bake);
            });
        });
    }

    private static unsafe nint AtlasKey(ImFontAtlasPtr atlas) => (nint)atlas.Handle;

    private static Placement Reserve(ImFontAtlasPtr atlas, ImFontPtr font, Glyph glyph, float scale)
    {
        var width = Math.Max(1, (int)MathF.Round(glyph.Width * scale));
        var height = Math.Max(1, (int)MathF.Round(glyph.Height * scale));
        var index = atlas.AddCustomRectFontGlyph(font, glyph.Character, width, height,
            glyph.Advance * scale, new Vector2(0, glyph.OffsetY * scale));
        return new(glyph, index, width, height);
    }

    private static unsafe void Bake(ImFontAtlasPtr atlas, Placement[] placements)
    {
        var textures = new (nint Pixels, int Width, int Height)[atlas.Textures.Size];
        foreach (var (glyph, index, width, height) in placements)
        {
            var rect = new ImFontAtlasCustomRectPtr(atlas.GetCustomRectByIndex(index));
            if (rect.IsNull || (uint)rect.TextureIndex >= (uint)textures.Length)
                throw new InvalidOperationException("游戏图标在卫月字体图集中没有有效位置。");
            ref var texture = ref textures[rect.TextureIndex];
            if (texture.Pixels == 0)
            {
                byte* pixels = null;
                atlas.GetTexDataAsAlpha8((int)rect.TextureIndex, ref pixels, ref texture.Width, ref texture.Height);
                texture.Pixels = (nint)pixels;
            }
            if (texture.Pixels == 0 || rect.X + width > texture.Width || rect.Y + height > texture.Height)
                throw new InvalidOperationException("游戏图标超出了卫月字体图集范围。");

            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var sourceX = x * glyph.Width / width;
                var sourceY = y * glyph.Height / height;
                ((byte*)texture.Pixels)[(rect.Y + y) * texture.Width + rect.X + x] = glyph.Alpha[sourceY * glyph.Width + sourceX];
            }
        }
    }
}
