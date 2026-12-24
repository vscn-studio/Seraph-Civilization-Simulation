using System.Globalization;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace SeraphCivilizationSimulation;

// Compose each wrapped line once. Reveal whole graphemes by clipping its texture,
// so advancing the text never reflows the paragraph or uploads a texture per frame.
internal sealed class GuidanceLine : GuiElementTextBase
{
    // Transparent texels for the antialias fringe, outside the layout box.
    private const int Border = 3;
    internal readonly record struct Highlight(int Start, int End, double[] Color);
    private readonly List<Highlight> accents = [];
    private LoadedTexture texture;
    private readonly ElementBounds clip;
    private readonly double[] advances;
    private readonly int offset;
    internal int End => offset + advances.Length;
    internal int Revealed { get; set; }

    // Measure in physical pixels. Some fonts report a line height smaller
    // than their ascent plus descent, especially at fractional GUI scales.
    private static (double Above, double Below) Extents(Cairo.FontExtents metrics, Cairo.TextExtents ink) =>
        (Math.Ceiling(Math.Max(metrics.Ascent, -ink.YBearing)),
         Math.Ceiling(Math.Max(metrics.Descent, ink.YBearing + ink.Height)));

    internal static double Height(CairoFont font, string text, double padding)
    {
        var metrics = font.GetFontExtents();
        var (above, below) = Extents(metrics, font.GetTextExtents(text));
        return Math.Ceiling(Math.Max(metrics.Height, above + below) / RuntimeEnv.GUIScale) + padding;
    }

    internal static List<Highlight> Highlights(string speech, string emphasis, string actions)
    {
        List<Highlight> result = [];
        Add(emphasis, [1, .79, .43, 1]);
        Add(actions, [.52, .91, .90, 1]);
        result.Sort((a, b) => a.Start.CompareTo(b.Start));
        return result;

        void Add(string terms, double[] color)
        {
            foreach (string term in terms.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                int start = speech.IndexOf(term, StringComparison.Ordinal);
                if (start >= 0) result.Add(new(start, start + term.Length, color));
            }
        }
    }

    internal GuidanceLine(ICoreClientAPI api, string text, CairoFont font, ElementBounds bounds, int offset,
        List<Highlight> highlights, int textStart)
        : base(api, text, font, bounds)
    {
        this.offset = offset;
        texture = new LoadedTexture(api);
        foreach (var accent in highlights)
            if (accent.Start < textStart + text.Length && accent.End > textStart)
                accents.Add(new(Math.Max(0, accent.Start - textStart), Math.Min(text.Length, accent.End - textStart), accent.Color));
        clip = ElementBounds.Fixed(0, 0, 0, bounds.fixedHeight).WithParent(bounds);
        advances = StringInfo.ParseCombiningCharacters(text).Skip(1).Append(text.Length)
            .Select(end => font.GetTextExtents(text[..end]).XAdvance / RuntimeEnv.GUIScale).ToArray();
    }

    public override void ComposeTextElements(Cairo.Context ctx, Cairo.ImageSurface surface)
    {
        int height = (int)Math.Ceiling(Bounds.InnerHeight);
        using var image = new Cairo.ImageSurface(Cairo.Format.Argb32, (int)Math.Ceiling(Bounds.InnerWidth) + 2 * Border,
            height + 2 * Border);
        using var canvas = genContext(image);
        canvas.Translate(Border, Border);
        Font.SetupContext(canvas);
        // LCD subpixel coverage can leave colored pixels with zero alpha on
        // transparent surfaces. The GUI shader discards those even at cutoff 0.
        using var options = new Cairo.FontOptions { Antialias = Cairo.Antialias.Gray, HintStyle = Cairo.HintStyle.None };
        canvas.FontOptions = options;
        // Fill the glyph outline directly so thin bottom strokes don't snap
        // to an empty row in the system font rasterizer at fractional sizes.
        canvas.LineJoin = Cairo.LineJoin.Round;
        canvas.LineWidth = .35;
        var metrics = canvas.FontExtents;
        var (above, below) = Extents(metrics, canvas.TextExtents(Text));
        double offsetY = above - metrics.Ascent + Math.Max(0, Math.Floor((height - above - below) / 2));
        int start = 0;
        foreach (var accent in accents)
        {
            DrawUntil(accent.Start, Font.Color);
            DrawUntil(accent.End, accent.Color);
        }
        DrawUntil(Text.Length, Font.Color);
        image.Flush();
        generateTexture(image, ref texture, linearMag: false);

        void DrawUntil(int end, double[] color)
        {
            if (end <= start) return;
            canvas.SetSourceRGBA(color[0], color[1], color[2], color[3]);
            DrawTextLineAt(canvas, Text[start..end], canvas.TextExtents(Text[..start]).XAdvance, offsetY, textPathMode: true);
            canvas.StrokePreserve();
            canvas.Fill();
            start = end;
        }
    }

    public override void Dispose()
    {
        texture.Dispose();
        base.Dispose();
    }

    public override void RenderInteractiveElements(float dt)
    {
        if (Revealed <= offset) return;
        int x = (int)Math.Round(Bounds.renderX) - Border, y = (int)Math.Round(Bounds.renderY) - Border;
        void Draw() => api.Render.Render2DTexturePremultipliedAlpha(texture.TextureId, x, y,
            texture.Width, texture.Height);
        if (Revealed >= End) { Draw(); return; }
        // Only the right edge should reveal text. Align the scissor with the
        // integer draw origin and allow for rounding in stacked GL scissors.
        double scale = RuntimeEnv.GUIScale;
        clip.fixedX = (x - Bounds.renderX - 1) / scale;
        clip.fixedY = (y - Bounds.renderY - 2) / scale;
        clip.fixedWidth = (Border + 1 + Math.Ceiling(advances[Revealed - offset - 1] * scale)) / scale;
        clip.fixedHeight = (texture.Height + 4) / scale;
        clip.CalcWorldBounds();
        api.Render.PushScissor(clip, stacking: true);
        try { Draw(); }
        finally { api.Render.PopScissor(); }
    }
}
