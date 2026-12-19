using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PartyFinderScheduleCN;

internal static class ScheduleWindowStyle
{
    public static bool PrimaryButton(string label, Vector2 size) => Button(label, size, ButtonKind.Primary);
    public static bool SecondaryButton(string label, Vector2 size) => Button(label, size, ButtonKind.Secondary);
    public static bool DangerButton(string label, Vector2 size) => Button(label, size, ButtonKind.Danger);

    private enum ButtonKind { Primary, Secondary, Danger }

    public static bool IsLightTheme => Luminance(Color(ImGuiCol.WindowBg)) > 0.42f;

    public static Vector4 SuccessColor => IsLightTheme
        ? new(0.11f, 0.56f, 0.28f, 1f)
        : new(0.35f, 0.84f, 0.52f, 1f);

    public static Vector4 InfoColor => IsLightTheme
        ? new(0.14f, 0.44f, 0.78f, 1f)
        : new(0.42f, 0.72f, 0.98f, 1f);

    public static Vector4 WarningColor => IsLightTheme
        ? new(0.76f, 0.46f, 0.04f, 1f)
        : new(0.98f, 0.76f, 0.30f, 1f);

    public static Vector4 DangerColor => IsLightTheme
        ? new(0.78f, 0.16f, 0.16f, 1f)
        : new(0.98f, 0.42f, 0.40f, 1f);

    public static Vector4 MutedColor => Vector4.Lerp(Color(ImGuiCol.TextDisabled), Color(ImGuiCol.Text), 0.28f);

    public static Vector4 SurfaceCardColor
    {
        get
        {
            var bg = Color(ImGuiCol.WindowBg);
            var frame = Color(ImGuiCol.FrameBg);
            var blended = Vector4.Lerp(bg, frame, IsLightTheme ? 0.35f : 0.42f);
            blended.W = 0.88f;
            return blended;
        }
    }

    public static Vector4 SubtleBorderColor
    {
        get
        {
            var border = Color(ImGuiCol.Border);
            border.W = Math.Clamp(border.W * 0.75f, 0.20f, 0.65f);
            return border;
        }
    }

    public static void DrawStatusDot(Vector4 color, float radius)
    {
        var pos = ImGui.GetCursorScreenPos();
        var lineHeight = ImGui.GetFrameHeight();
        var center = new Vector2(pos.X + radius + 1, pos.Y + lineHeight * 0.5f);
        ImGui.GetWindowDrawList().AddCircleFilled(center, radius, ImGui.GetColorU32(color));
        ImGui.Dummy(new Vector2(radius * 2 + 2, lineHeight));
    }

    public static float MeasureBadgeWidth(string text, float scale) =>
        ImGui.CalcTextSize(text).X + 12 * scale;

    public static void DrawBadge(string text, Vector4 accent, float scale, Vector2 position)
    {
        var padX = 6 * scale;
        var padY = 1.5f * scale;
        var textSize = ImGui.CalcTextSize(text);
        var size = new Vector2(textSize.X + padX * 2, textSize.Y + padY * 2);
        var min = position;
        var max = min + size;
        var bg = accent with { W = IsLightTheme ? 0.14f : 0.18f };
        var border = accent with { W = IsLightTheme ? 0.45f : 0.42f };
        var draw = ImGui.GetWindowDrawList();
        var rounding = 4 * scale;
        draw.AddRectFilled(min, max, ImGui.GetColorU32(bg), rounding);
        draw.AddRect(min, max, ImGui.GetColorU32(border), rounding);
        draw.AddText(new Vector2(min.X + padX, min.Y + padY), ImGui.GetColorU32(accent), text);
    }

    public static void DrawHighlightedComment(string text, IReadOnlyList<CommentHighlight>? highlights,
        float wrapWidth, float scale, CommentLayout.Measurement layout)
    {
        if (string.IsNullOrEmpty(text) || wrapWidth <= 1)
            return;

        var draw = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        // Keep the native line breaks even when the /zm window is wider. Only
        // scale this preview's draw calls, never the ImGui window or input font.
        var second = layout.SecondLineIndex;
        var endOfField = layout.OverflowIndex < 0 ? text.Length : layout.OverflowIndex;
        var fit = 1f;
        if (second > 0 && second < endOfField)
        {
            var widest = Math.Max(ImGui.CalcTextSize(text.AsSpan(0, second)).X,
                ImGui.CalcTextSize(text.AsSpan(second, endOfField - second)).X);
            fit = Math.Clamp((wrapWidth - 2 * scale) / Math.Max(1, widest), .75f, 1f);
        }
        var lineHeight = ImGui.GetTextLineHeight() * fit;
        var font = ImGui.GetFont();
        var fontSize = ImGui.GetFontSize() * fit;
        var lineStep = lineHeight + 3 * scale;
        var normalU32 = ImGui.GetColorU32(Color(ImGuiCol.Text));
        var danger = DangerColor;
        var dangerU32 = ImGui.GetColorU32(danger);
        var dangerBgU32 = ImGui.GetColorU32(danger with { W = IsLightTheme ? 0.16f : 0.22f });
        var rounding = 3 * scale;

        var x = 0f;
        var y = 0f;

        void DrawSegment(int start, int length, bool blocked)
        {
            var offset = start;
            var remaining = length;
            while (remaining > 0)
            {
                if (x > 0 && (offset == second || offset == endOfField))
                {
                    x = 0;
                    y += lineStep;
                }
                var stop = offset < second ? second : offset < endOfField ? endOfField : text.Length;
                var budget = (wrapWidth - x) / fit;
                var take = MeasureFit(text.AsSpan(offset, Math.Min(remaining, stop - offset)), budget);
                if (take == 0 && x > 0)
                {
                    x = 0;
                    y += lineStep;
                    continue;
                }
                if (take == 0)
                    take = 1;

                var slice = text.AsSpan(offset, take);
                var sliceWidth = ImGui.CalcTextSize(slice).X * fit;
                var pos = new Vector2(origin.X + x, origin.Y + y);
                var highlight = blocked || offset >= endOfField;
                if (highlight)
                {
                    draw.AddRectFilled(
                        new Vector2(pos.X - 1 * scale, pos.Y - 1 * scale),
                        new Vector2(pos.X + sliceWidth + 1 * scale, pos.Y + lineHeight + 1 * scale),
                        dangerBgU32, rounding);
                }
                draw.AddText(font, fontSize, pos, highlight ? dangerU32 : normalU32, slice);

                x += sliceWidth;
                offset += take;
                remaining -= take;
                if (remaining > 0)
                {
                    x = 0;
                    y += lineStep;
                }
            }
        }

        var cursor = 0;
        highlights ??= [];
        for (var i = 0; i < highlights.Count; i++)
        {
            var hit = highlights[i];
            var start = Math.Clamp(hit.Start, cursor, text.Length);
            var end = Math.Clamp(hit.Start + hit.Length, start, text.Length);
            if (start > cursor)
                DrawSegment(cursor, start - cursor, false);
            if (end > start)
                DrawSegment(start, end - start, true);
            cursor = end;
        }
        if (cursor < text.Length)
            DrawSegment(cursor, text.Length - cursor, false);
        // Reserve height only. A vertical scrollbar can change this child's
        // content width between frames while the preview is below the fold.
        ImGui.Dummy(new Vector2(0, y + lineHeight));
    }

    private static int MeasureFit(ReadOnlySpan<char> text, float budget)
    {
        if (text.IsEmpty || budget <= 0)
            return 0;
        if (ImGui.CalcTextSize(text).X <= budget)
            return text.Length;
        var low = 0;
        var high = text.Length;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            if (ImGui.CalcTextSize(text[..mid]).X <= budget)
                low = mid;
            else
                high = mid - 1;
        }
        return low;
    }

    private static bool Button(string label, Vector2 size, ButtonKind kind)
    {
        Vector4 normal, hovered, active;
        if (kind == ButtonKind.Danger)
        {
            var danger = DangerColor;
            normal = danger with { W = IsLightTheme ? 0.86f : 0.72f };
            hovered = danger with { W = IsLightTheme ? 0.96f : 0.88f };
            active = danger with { W = 1f };
        }
        else
        {
            var primary = kind == ButtonKind.Primary;
            normal = primary ? Vector4.Lerp(Color(ImGuiCol.Button), Color(ImGuiCol.ButtonHovered), 0.44f)
                             : Color(ImGuiCol.FrameBg);
            hovered = Color(primary ? ImGuiCol.ButtonHovered : ImGuiCol.FrameBgHovered);
            active = Color(primary ? ImGuiCol.ButtonActive : ImGuiCol.FrameBgActive);
        }

        var surface = Color(ImGuiCol.WindowBg);
        var text = Color(ImGuiCol.Text);
        var background = Vector4.Lerp(surface, normal, normal.W);
        surface.W = 1;
        // Pick the higher-contrast label color when the accent is bright or dark.
        if (Contrast(text, background) < 4.5f)
        {
            var white = Vector4.One;
            var candidate = Contrast(surface, background) >= Contrast(white, background) ? surface : white;
            if (Contrast(candidate, background) > Contrast(text, background))
                text = candidate;
        }
        ImGui.PushStyleColor(ImGuiCol.Button, normal);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, hovered);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, active);
        ImGui.PushStyleColor(ImGuiCol.Text, text);
        try
        {
            return ImGui.Button(label, size);
        }
        finally
        {
            ImGui.PopStyleColor(4);
        }
    }

    public static unsafe Vector4 Color(ImGuiCol color) => *ImGui.GetStyleColorVec4(color);

    private static float Luminance(Vector4 color)
    {
        static float Linear(float channel) => channel <= .04045f ? channel / 12.92f : MathF.Pow((channel + .055f) / 1.055f, 2.4f);
        return .2126f * Linear(color.X) + .7152f * Linear(color.Y) + .0722f * Linear(color.Z);
    }

    private static float Contrast(Vector4 first, Vector4 second)
    {
        var a = Luminance(first);
        var b = Luminance(second);
        return (Math.Max(a, b) + .05f) / (Math.Min(a, b) + .05f);
    }
}
