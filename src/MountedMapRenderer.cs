using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SeraphCivilizationSimulation;

// Borrow the native hand model. Its terrain, waypoints and drawing already
// include the saved mapRotation. Only orient the paper in the block face.
internal sealed class MountedMapRenderer : IRenderer
{
    private readonly ICoreClientAPI api;
    private readonly BlockPos pos;
    private readonly ItemStack paper;
    private readonly float[] matrix;
    private readonly Vec3f origin;
    private ItemRenderInfo info = new();
    private readonly PrintMesh? crop;
    private bool disposed;

    public double RenderOrder => .5;
    public int RenderRange => 32;

    internal MountedMapRenderer(ICoreClientAPI api, BlockPos pos, MountedMap sheet, ItemStack paper, PaperPrint? print = null)
    {
        this.api = api;
        this.pos = pos;
        if (print != null) crop = new PrintMesh(api, print, sheet, paper);
        this.paper = crop?.Paper ?? paper;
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

        info.ModelRef = null!;
        paper.Item.OnBeforeRender(api, paper, EnumItemRenderTarget.HandTp, ref info);
        if (info.ModelRef is not { Disposed: false } model) return;
        if (crop != null)
        {
            if (crop.Project(model) is not { } clipped) return;
            model = clipped;
        }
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
        crop?.Dispose();
    }
}
