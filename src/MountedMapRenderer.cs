using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SeraphCivilizationSimulation;

// Request native map textures, then draw our own paper-sized mesh directly on
// the wall. Immersive Maps' hand-held model is never used as mounted geometry.
internal sealed class MountedMapRenderer : IRenderer
{
    private readonly ICoreClientAPI api;
    private readonly BlockPos pos;
    private readonly ItemStack paper;
    private readonly float[] matrix;
    private readonly Vec3f origin;
    private readonly PrintMesh surface;
    private bool disposed;

    public double RenderOrder => .5;
    public int RenderRange => 32;

    internal MountedMapRenderer(ICoreClientAPI api, BlockPos pos, MountedMap sheet, ItemStack paper, PaperPrint? print = null)
    {
        this.api = api;
        this.pos = pos;
        print ??= new PaperPrint("mounted:" + ImmersiveMapCompatibility.Fingerprint(paper), paper.Item.LastCodePart(),
            paper.Attributes.Clone(), sheet.Forward, 0, 0);
        surface = new PrintMesh(api, print, sheet, paper);
        this.paper = surface.Paper;
        matrix = ModelMatrix(sheet);
        origin = new Vec3f(matrix[12], matrix[13], matrix[14]);
        api.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "vsscs-mounted-map");
    }

    // Immersive Maps uses QuadMeshUtil.GetQuad(), with (-1,-1) at the top left.
    // Positive Z separates the native layers towards the reader.
    internal static float[] ModelMatrix(MountedMap sheet)
    {
        var r = sheet.Right;
        var d = sheet.Down;
        var n = sheet.Face.Normali;
        var b = sheet.Bounds;
        float half = Math.Max(b.XSize, b.YSize) / 2;
        const float front = 1f / 128 + .001f;
        return [
            r.X * half, r.Y * half, r.Z * half, 0,
            d.X * half, d.Y * half, d.Z * half, 0,
            n.X * .125f, n.Y * .125f, n.Z * .125f, 0,
            (b.X1 + b.X2) / 2 + n.X * front,
            (b.Y1 + b.Y2) / 2 + n.Y * front,
            (b.Z1 + b.Z2) / 2 + n.Z * front, 1
        ];
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        var viewer = api.World.Player.Entity;
        if (disposed || viewer.Pos.Dimension != pos.dimension
            || viewer.Pos.SquareDistanceTo(pos.X + .5, pos.InternalY + .5, pos.Z + .5) > RenderRange * RenderRange) return;
        var camera = viewer.CameraPos;
        matrix[12] = (float)(pos.X - camera.X) + origin.X;
        matrix[13] = (float)(pos.InternalY - camera.Y) + origin.Y;
        matrix[14] = (float)(pos.Z - camera.Z) + origin.Z;
        if (matrix[12] * matrix[8] + matrix[13] * matrix[9] + matrix[14] * matrix[10] >= 0) return;

        var info = new ItemRenderInfo { ModelRef = null! };
        // This only asks Immersive Maps to refresh its data textures. Its
        // returned hand model is deliberately discarded.
        paper.Item.OnBeforeRender(api, paper, EnumItemRenderTarget.HandTp, ref info);
        if (info.ModelRef is not { Disposed: false } dataModel
            || surface.Project(dataModel) is not { Disposed: false } model) return;
        var render = api.Render;
        var previous = render.CurrentActiveShader;
        previous?.Stop();
        try
        {
            var shader = render.PreparedStandardShader(pos.X, pos.InternalY, pos.Z);
            try
            {
                shader.NormalShaded = 0;
                shader.AlphaTest = .005f;
                shader.ProjectionMatrix = render.CurrentProjectionMatrix;
                shader.ViewMatrix = render.CameraMatrixOriginf;
                shader.ModelMatrix = matrix;
                render.GlEnableCullFace();
                render.GlToggleBlend(true);
                render.RenderMultiTextureMesh(model, "tex");
            }
            finally { shader.Stop(); }
        }
        finally { previous?.Use(); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        api.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
        surface.Dispose();
    }
}
