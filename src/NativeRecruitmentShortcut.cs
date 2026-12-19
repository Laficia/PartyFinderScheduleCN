using System.Numerics;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using KamiToolKit;
using KamiToolKit.Classes;
using KamiToolKit.Nodes;

namespace PartyFinderScheduleCN;

internal sealed unsafe class NativeRecruitmentShortcut : IDisposable
{
    private const string EditorName = "LookingForGroupCondition";
    private readonly IFramework framework;
    private readonly IGameGui gui;
    private readonly IAddonLifecycle lifecycle;
    private readonly IPluginLog log;
    private readonly Action request;
    private readonly Action savePreset;
    private readonly Task initialization;
    private AddonLookingForGroupCondition* owner;
    private TextButtonNode? lockButton;
    private TextButtonNode? saveButton;
    private int theme = -1;
    private long nextEditorCheck;
    private bool failed;
    private bool disposed;

    private sealed class CompactTextButton : TextButtonNode
    {
        private static readonly Vector2 LabelPosition = new(5, 3);
        private float fittedWidth;

        internal CompactTextButton()
        {
            LoadThreePartTimelines(this, BackgroundNode, LabelNode, LabelPosition);
            LabelNode.AlignmentType = AlignmentType.Center;
        }

        protected override void OnSizeChanged()
        {
            base.OnSizeChanged();
            LabelNode.Position = LabelPosition;
            LabelNode.Size = new(MathF.Max(1, Width - LabelPosition.X * 2), MathF.Max(1, Height - 8));
        }

        internal void FitLabel()
        {
            var width = LabelNode.Width;
            if (fittedWidth == width)
                return;
            fittedWidth = width;
            LabelNode.FontSize = (byte)Math.Clamp((int)MathF.Floor((width - 2) / 6), 10, 14);
            while (LabelNode.FontSize > 10 && LabelNode.GetTextDrawSize(considerScale: false).X > width - 2)
                LabelNode.FontSize--;
        }
    }

    private readonly record struct Area(Vector2 Min, Vector2 Max)
    {
        public Vector2 Size => Max - Min;
    }

    public NativeRecruitmentShortcut(IDalamudPluginInterface pluginInterface, IFramework framework, IGameGui gui,
        IAddonLifecycle lifecycle, IPluginLog log, Action request, Action savePreset)
    {
        this.framework = framework;
        this.gui = gui;
        this.lifecycle = lifecycle;
        this.log = log;
        this.request = request;
        this.savePreset = savePreset;
        initialization = KamiToolKitLibrary.InitializeAsync(pluginInterface);
        lifecycle.RegisterListener(AddonEvent.PreFinalize, EditorName, OnFinalize);
    }

    public void Tick()
    {
        if (disposed || failed || !initialization.IsCompleted)
            return;
        if (!initialization.IsCompletedSuccessfully)
        {
            failed = true;
            log.Warning(initialization.Exception, "初始化原生招募按钮失败。");
            return;
        }

        // Poll only while idle. Once visible, follow the editor on every frame during dragging and scaling.
        var now = Environment.TickCount64;
        if (now < nextEditorCheck)
            return;
        var editor = gui.GetAddonByName<AddonLookingForGroupCondition>(EditorName);
        if (editor == null || !editor->IsVisible)
        {
            nextEditorCheck = now + 125;
            return;
        }
        if (!editor->IsReady || !TryGetBounds(editor->RootNode, out var bounds))
            return;
        if (owner != null && owner != editor)
            ReleaseButtons();

        try
        {
            if (owner == null)
            {
                owner = editor;
                lockButton = Attach(editor, "一键锁驯兽师", request, new CompactTextButton());
                lockButton.TextTooltip = "将八人通常招募的最后一格设为仅限驯兽师，其余空位设为不限职业。";
                saveButton = Attach(editor, "保存到预设", savePreset);
                saveButton.TextTooltip = "将当前留言、分类、范围、平均品级和锁位驯兽师保存到 /zm 的「预设招募」。";
            }

            var stage = AtkStage.Instance();
            if (stage != null && stage->AtkUIColorHolder != null)
            {
                var currentTheme = (int)stage->AtkUIColorHolder->ActiveColorThemeType;
                if (theme != currentTheme)
                {
                    ColorHelper.RefreshColorTheme();
                    theme = currentTheme;
                }
            }
            var rootWidth = editor->RootNode->Width;
            var rootHeight = editor->RootNode->Height;
            var scale = rootWidth > 0 && rootHeight > 0
                ? bounds.Size / new Vector2(rootWidth, rootHeight)
                : Vector2.Zero;
            if (((AtkUnitBase*)editor)->NumBlockingAddons == 0 &&
                scale.X > 0 && scale.Y > 0 && float.IsFinite(scale.X) && float.IsFinite(scale.Y))
            {
                PlaceSaveButton(editor, bounds, scale);
                PlaceLockButton(editor, bounds, scale);
            }
            else
            {
                lockButton!.IsVisible = false;
                saveButton!.IsVisible = false;
            }
        }
        catch (Exception error)
        {
            failed = true;
            ReleaseButtons();
            log.Error(error, "无法显示游戏原生招募按钮。");
        }
    }

    private static TextButtonNode Attach(AddonLookingForGroupCondition* editor, string label, Action action,
        TextButtonNode? button = null)
    {
        var node = button ?? new TextButtonNode();
        try
        {
            node.String = label;
            node.OnClick = action;
            node.IsVisible = false;
            node.LabelNode.FontSize = 14;
            node.AttachNode((AtkUnitBase*)editor);
            return node;
        }
        catch
        {
            node.Dispose();
            throw;
        }
    }

    private void PlaceSaveButton(AddonLookingForGroupCondition* editor, Area bounds, Vector2 scale)
    {
        const float width = 112;
        const float gap = 8;
        var button = saveButton!;
        if (!TryGetButtonBounds(editor->RecruitMembersButton, out var recruit))
        {
            button.IsVisible = false;
            return;
        }

        var left = (recruit.Min.X - bounds.Min.X) / scale.X - width - gap;
        // The game and DR can both place preset controls on the left end of the footer.
        if (left < editor->RootNode->Width * .4f)
        {
            button.IsVisible = false;
            return;
        }
        Place(button, new(left, (recruit.Min.Y - bounds.Min.Y) / scale.Y), new(width, recruit.Size.Y / scale.Y));
    }

    private void PlaceLockButton(AddonLookingForGroupCondition* editor, Area bounds, Vector2 scale)
    {
        const float gap = 7;
        const float dividerMargin = 6;
        var button = (CompactTextButton)lockButton!;
        var normal = editor->RecruitmentType[0].Value;
        var slots = editor->MemberRoleButtons;
        if (!NativeRecruitment.HasStartLabel(editor->RecruitMembersButton) || normal == null || !normal->IsSelected || slots.Length < 8 ||
            !TryGetButtonBounds(slots[7].Value, out var last) || !slots[7].Value->IsEnabled)
        {
            button.IsVisible = false;
            return;
        }

        // The normal layout's divider is a rotated nine-grid. Its local X is the column edge.
        var divider = editor->GetNodeById(83);
        var hasDivider = divider != null && divider->ParentNode == editor->RootNode && divider->IsVisible();
        var limitX = bounds.Min.X + (hasDivider ? divider->X - dividerMargin : editor->RootNode->Width / 2f) * scale.X;
        var range = editor->LimitToWorldServerCheckbox;
        if (!hasDivider && TryGetButtonBounds((AtkComponentButton*)range, out var scope))
            limitX = scope.Min.X - 34 * scale.X;
        var x = last.Max.X + gap * scale.X;
        var width = MathF.Floor(Math.Min(102, (limitX - x) / scale.X));
        if (width < 76)
        {
            button.IsVisible = false;
            return;
        }

        var height = Math.Min(30, last.Size.Y / scale.Y);
        var position = new Vector2((x - bounds.Min.X) / scale.X,
            (last.Min.Y - bounds.Min.Y) / scale.Y + (last.Size.Y / scale.Y - height) / 2);
        Place(button, position, new(width, height));
        button.FitLabel();
    }

    private static void Place(TextButtonNode node, Vector2 position, Vector2 size)
    {
        if (node.Position != position)
            node.Position = position;
        if (node.Size != size)
            node.Size = size;
        if (!node.IsVisible)
            node.IsVisible = true;
    }

    private static bool TryGetButtonBounds(AtkComponentButton* button, out Area bounds) =>
        TryGetBounds(button == null || button->OwnerNode == null ? null : &button->OwnerNode->AtkResNode, out bounds);

    private static bool TryGetBounds(AtkResNode* node, out Area bounds)
    {
        bounds = default;
        if (node == null)
            return false;
        var scale = Vector2.One;
        for (var current = node; current != null; current = current->ParentNode)
        {
            if (!current->IsVisible())
                return false;
            scale *= new Vector2(current->ScaleX, current->ScaleY);
        }
        var position = new Vector2(node->ScreenX, node->ScreenY);
        var size = new Vector2(node->Width, node->Height) * scale;
        if (!float.IsFinite(position.X + position.Y + size.X + size.Y) || size.X <= 0 || size.Y <= 0)
            return false;
        bounds = new(position, position + size);
        return true;
    }

    private void OnFinalize(AddonEvent type, AddonArgs args)
    {
        if (owner != null && (nint)owner == args.Addon.Address)
            ReleaseButtons();
    }

    private void ReleaseButtons()
    {
        lockButton?.Dispose();
        saveButton?.Dispose();
        lockButton = saveButton = null;
        owner = null;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        lifecycle.UnregisterListener(OnFinalize);
        if (initialization.IsCompletedSuccessfully)
        {
            if (framework.IsInFrameworkUpdateThread)
                Cleanup();
            else if (!framework.IsFrameworkUnloading)
                framework.RunOnFrameworkThread(Cleanup).GetAwaiter().GetResult();
        }
        else
            _ = initialization.ContinueWith(task =>
            {
                if (task.IsCompletedSuccessfully && !framework.IsFrameworkUnloading)
                    _ = framework.RunOnFrameworkThread(Cleanup);
            }, TaskScheduler.Default);
    }

    private void Cleanup()
    {
        ReleaseButtons();
        KamiToolKitLibrary.Dispose();
    }
}
