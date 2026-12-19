using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace SeraphCivilizationSimulation;

public sealed partial class VscnClientModSystem
{
    private TaskHud? taskHud;
    private TaskHudPacket? pendingTasks;

    private void OnTasks(TaskHudPacket packet)
    {
        if (!ready) { pendingTasks = packet; return; }
        pendingTasks = null;
        if (packet.Rows.Count == 0 && taskHud == null) return;
        (taskHud ??= new TaskHud(capi!)).Update(packet);
    }
}

internal sealed class TaskHud(ICoreClientAPI api) : HudElement(api)
{
    private const int Gap = 8, Header = 25, BottomReserve = 104, MinTextWidth = 180, NumberHeight = 22;
    private const float LayoutInterval = .5f;
    private readonly record struct Layout(double X, double Y, double Width, int Capacity);
    private Layout layout;
    private float untilLayoutCheck;
    private List<TaskHudRow> rows = [];
    private (int Width, int Height, double Scale, string Locale) viewport;
    private (int Width, int Height, double Scale, string Locale) Viewport =>
        (capi.Render.FrameWidth, capi.Render.FrameHeight, Math.Max(.25, RuntimeEnv.GUIScale), Lang.CurrentLocale);
    public override bool Focusable => false;
    public override bool ShouldReceiveKeyboardEvents() => false;
    public override bool ShouldReceiveMouseEvents() => false;
    public override bool OnEscapePressed() => false;
    public override double DrawOrder => .19;

    internal void Update(TaskHudPacket packet)
    {
        if (rows.SequenceEqual(packet.Rows)) return;
        rows = [.. packet.Rows];
        if (rows.Count == 0)
        {
            TryClose();
            ClearComposers();
            return;
        }
        if (IsOpened() && viewport == Viewport) Compose();
        else RefreshLayout(true);
        if (!IsOpened()) TryOpen(false);
    }

    private ItemStack? Icon(string code)
    {
        var location = new AssetLocation(code);
        if (capi.World.GetItem(location) is { } item) return new(item);
        return capi.World.GetBlock(location) is { } block ? new(block) : null;
    }

    private Layout Measure()
    {
        double scale = viewport.Scale;
        double screenWidth = viewport.Width / scale, screenHeight = viewport.Height / scale;
        double width = Math.Min(screenWidth - 2 * Gap, 330);
        double size = GuiElementPassiveItemSlot.unscaledSlotSize;
        double x = Gap, y = Gap, right = Gap;
        // HUD Clock can stack the storm panel above or below its clock. Read
        // the rendered rectangles in screen pixels, including custom offsets.
        foreach (var gui in capi.Gui.OpenedGuis)
        {
            if (gui is not HudElement || gui.ToggleKeyCombinationCode is not ("hudclock:mainhud" or "hudclock:stormhud")
                || gui.SingleComposer is not { Enabled: true } composer) continue;
            var b = composer.Bounds;
            double bottom = (b.renderY + b.OuterHeight) / scale;
            double edge = (b.renderX + b.OuterWidth) / scale;
            if (bottom <= 0 || edge <= 0 || b.renderX / scale >= width + 2 * Gap
                || b.Alignment is EnumDialogArea.LeftBottom or EnumDialogArea.CenterBottom or EnumDialogArea.RightBottom
                || (b.Alignment != EnumDialogArea.LeftTop && b.renderY / scale >= screenHeight / 2)) continue;
            y = Math.Max(y, Math.Ceiling(bottom) + Gap);
            right = Math.Max(right, Math.Ceiling(edge) + Gap);
        }
        // On short, wide screens leave the hotbar clear by using the space beside the clock.
        if (y > Gap && screenHeight - BottomReserve - y < Header + 2 * Gap + size
            && screenWidth - right - Gap >= size + 2 * Gap)
        {
            x = right;
            y = Gap;
            width = Math.Min(width, screenWidth - x - Gap);
        }
        bool compact = width < MinTextWidth;
        int capacity = Math.Clamp((int)((screenHeight - BottomReserve - y - (compact ? 0 : Header) - 2 * Gap)
            / (compact ? size + NumberHeight : size)), 1, 6);
        return new(x, y, width, capacity);
    }

    private void RefreshLayout(bool recompose)
    {
        untilLayoutCheck = LayoutInterval;
        viewport = Viewport;
        var next = Measure();
        if (next == layout && !recompose) return;
        var previous = layout;
        layout = next;
        if (recompose || next.Width != previous.Width
            || Math.Min(rows.Count, next.Capacity) != Math.Min(rows.Count, previous.Capacity))
        {
            Compose();
        }
        else if (next.X != previous.X || next.Y != previous.Y)
        {
            var bounds = SingleComposer.Bounds;
            bounds.fixedX = next.X;
            bounds.fixedY = next.Y;
            bounds.MarkDirtyRecursive();
            bounds.CalcWorldBounds();
        }
    }

    private void Compose()
    {
        ClearComposers();
        double scale = viewport.Scale;
        const int padding = Gap;
        double size = GuiElementPassiveItemSlot.unscaledSlotSize;
        var (left, topOffset, width, capacity) = layout;
        int visible = Math.Min(rows.Count, capacity);
        bool compact = width < MinTextWidth;
        int header = compact ? 0 : Header;
        double stride = compact ? size + NumberHeight : size;
        double height = header + 2 * padding + visible * stride;
        var bounds = ElementBounds.Fixed(left, topOffset, width, height);
        var composer = capi.Gui.CreateCompo("vsscsmod-tasks", bounds)
            .AddGameOverlay(ElementBounds.Fill, GuiStyle.DialogLightBgColor);
        if (!compact)
        {
            string heading = Lang.Get("vsscsmod:ui.tasks");
            if (rows.Count > visible) heading += Lang.Get("vsscsmod:ui.tasks-more", rows.Count - visible);
            composer.AddStaticText(heading, CairoFont.WhiteSmallText(), ElementBounds.Fixed(14, padding, width - 28, header), "heading");
        }
        var inventory = new DummyInventory(capi, visible);
        var numbers = rows.Take(visible).Select(row => $"{row.Progress}/{row.Target}").ToArray();
        var numberFont = CairoFont.WhiteSmallText().WithOrientation(compact ? EnumTextOrientation.Center : EnumTextOrientation.Right);
        double measured = numbers.Max(value => numberFont.GetTextExtents(value).XAdvance) / scale;
        double numberWidth = compact ? width - 2 * padding : Math.Min((width - size - 3 * padding) * .55, measured + 4);
        numberFont.UnscaledFontsize *= Math.Min(1, (numberWidth - 4) / Math.Max(1, measured));
        double textWidth = width - size - 3 * padding - numberWidth;
        for (int i = 0; i < visible; i++)
        {
            var row = rows[i];
            double y = padding + header + i * stride;
            var stack = Icon(row.IconCode);
            inventory[i].Itemstack = stack ?? Icon("vsscsmod:civilizationcore");
            composer.AddPassiveItemSlot(ElementBounds.Fixed(compact ? (width - size) / 2 : padding, y, size, size),
                inventory, inventory[i], false, "icon-" + i);

            var progressFont = numberFont.Clone();
            if (row.Completed) progressFont.WithColor(GuiStyle.SuccessTextColor);
            if (compact)
            {
                composer.AddStaticText(numbers[i], progressFont, ElementBounds.Fixed(padding, y + size, numberWidth, NumberHeight), "progress-" + i);
                continue;
            }
            string label = row.Harvest ? Lang.Get("vsscsmod:ui.tasks-harvest", stack?.GetName() ?? row.Title) : row.Title;
            var font = CairoFont.WhiteSmallText();
            label = AnnouncementFonts.SingleLine(font, label, (textWidth - 4) * scale);
            double top = y + (size - 22) / 2;
            composer.AddStaticText(label, font, ElementBounds.Fixed(padding + size, top, textWidth, 22), "task-" + i)
                .AddStaticText(numbers[i], progressFont, ElementBounds.Fixed(width - padding - numberWidth, top, numberWidth, 22), "progress-" + i);
        }
        SingleComposer = composer.Compose(false);
        SingleComposer.Tabbable = false;
    }

    public override void OnRenderGUI(float dt)
    {
        if (rows.Count == 0) return;
        if (viewport != Viewport) RefreshLayout(true);
        else if ((untilLayoutCheck -= dt) <= 0) RefreshLayout(false);
        base.OnRenderGUI(dt);
    }
}
