using Cairo;
using Vintagestory.API.Client;

namespace SeraphCivilizationSimulation;

// Compose the native stat bar bevels with the page to avoid asynchronous
// texture uploads for a page that the reader may already have left.
internal sealed class GuidanceProgress(ICoreClientAPI api, ElementBounds bounds, int step, int count)
    : GuiElement(api, bounds)
{
    internal int Step => step;

    public override void ComposeElements(Context ctx, ImageSurface surface)
    {
        Bounds.CalcWorldBounds();
        double x = Bounds.drawX, y = Bounds.drawY, w = Bounds.InnerWidth, h = Bounds.InnerHeight;
        ctx.Save();
        RoundRectangle(ctx, x, y, w, h, 1);
        ctx.SetSourceRGB(.15, .13, .11);
        ctx.Fill();
        EmbossRoundRectangleElement(ctx, x, y, w, h, inverse: true, depth: 2, radius: 1);
        double fill = (w - 2) * step / count;
        RoundRectangle(ctx, x + 1, y + 1, fill, h - 2, 1);
        ctx.SetSourceRGB(.82, .58, .28);
        ctx.Fill();
        EmbossRoundRectangleElement(ctx, x + 1, y + 1, fill, h - 2, depth: 1, radius: 1);
        for (int i = 1; i < count; i++)
        {
            double mark = Math.Round(x + 1 + (w - 2) * i / count);
            ctx.SetSourceRGBA(.07, .04, .02, .85);
            ctx.Rectangle(mark - 1, y + 1, 2, h - 2);
            ctx.Fill();
            ctx.SetSourceRGBA(1, .88, .63, .32);
            ctx.Rectangle(mark + 1, y + 1, 1, h - 2);
            ctx.Fill();
        }
        ctx.Restore();
    }
}
