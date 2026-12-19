using System.Numerics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace SeraphCivilizationSimulation;

public sealed class TerritoryRenderer : IRenderer, IDisposable
{
    private const int BoundaryHeight = 10;
    private const int BoundaryMaxSegments = 512;
    private const int BoundaryTargetSegmentLength = 6;
    private const float CornerInset = .4f;
    private const int CornerSteps = 5;
    private readonly ICoreClientAPI api;
    private readonly LoadedTexture home;
    private readonly LoadedTexture campfire;
    private readonly Dictionary<(int Radius, bool IsOwn), MeshRef> boundaryMeshes = [];
    private readonly Dictionary<(string Id, long Revision, bool Own), MeshRef> buildingMeshes = [];
    private readonly Dictionary<(string TribeId, int X, int Z, int Dimension), int> boundaryTerrainHeights = [];
    private List<TribeTerritoryPoint> points = [];
    private List<TribeBoundaryView> boundaries = [];
    private string? myTribeId;
    private bool boundaryDisplayEnabled;
    private bool boundaryVisible;

    public double RenderOrder => 0.9;
    public int RenderRange => 1200;

    public TerritoryRenderer(ICoreClientAPI api)
    {
        this.api = api;
        home = TribeIcons.CreateTexture(api, TribeIcon.Home);
        campfire = TribeIcons.CreateTexture(api, TribeIcon.Campfire);
        api.Event.RegisterRenderer(this, EnumRenderStage.Ortho, "vscncs-territory-markers");
        api.Event.RegisterRenderer(this, EnumRenderStage.OIT, "vscncs-territory-boundaries");
    }

    public bool BoundaryVisible => boundaryVisible && boundaryDisplayEnabled;
    public bool BoundaryDisplayEnabled => boundaryDisplayEnabled;

    public void SetBoundaryVisibility(bool visible) => boundaryVisible = visible;

    public void Update(CivilizationSnapshotPacket snapshot)
    {
        myTribeId = snapshot.MyTribeId;
        boundaryDisplayEnabled = snapshot.BoundaryDisplayEnabled;
        points = string.IsNullOrEmpty(snapshot.MyTribeId) ? [] : snapshot.Territories;
        boundaries = snapshot.BoundaryDisplayEnabled ? snapshot.Boundaries : [];
        boundaryTerrainHeights.Clear();
        var buildingKeys = boundaries.Where(b => b.RegionId.Length > 0).Select(b => (b.RegionId, b.Revision, b.TribeId == myTribeId)).ToHashSet();
        foreach (var key in buildingMeshes.Keys.Where(k => !buildingKeys.Contains(k)).ToArray())
        { buildingMeshes[key].Dispose(); buildingMeshes.Remove(key); }
        var usedMeshes = boundaries.Select(boundary => (Math.Clamp(boundary.Radius, 1, 1000), boundary.TribeId == myTribeId)).ToHashSet();
        foreach (var key in boundaryMeshes.Keys.Where(key => !usedMeshes.Contains(key)).ToArray())
        {
            boundaryMeshes[key].Dispose();
            boundaryMeshes.Remove(key);
        }
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (stage == EnumRenderStage.OIT)
        {
            RenderBoundaries();
            return;
        }
        if (stage != EnumRenderStage.Ortho) return;
        var player = api.World?.Player?.Entity;
        if (player == null || points.Count == 0) return;
        var render = api.Render;
        foreach (var point in points)
        {
            if (point.Dimension != player.Pos.Dimension || Math.Pow(point.X - player.Pos.X, 2) + Math.Pow(point.Z - player.Pos.Z, 2) > RenderRange * RenderRange) continue;
            double y = point.Y == 0 ? api.World!.BlockAccessor.GetTerrainMapheightAt(new BlockPos(point.X, 0, point.Z, point.Dimension)) + 1 : point.Y;
            var pos = MatrixToolsd.Project(new Vec3d(point.X, y + 3.5, point.Z),
                render.PerspectiveProjectionMat, render.PerspectiveViewMat, render.FrameWidth, render.FrameHeight);
            if (pos.Z < 0 || pos.X < 0 || pos.X > render.FrameWidth || pos.Y < 0 || pos.Y > render.FrameHeight) continue;
            int texture = point.IsOutpost ? campfire.TextureId : home.TextureId;
            render.Render2DTexturePremultipliedAlpha(texture, (float)pos.X - 16, render.FrameHeight - (float)pos.Y - 16, 32, 32, 1000);
        }
    }

    private void RenderBoundaries()
    {
        if (!BoundaryVisible || boundaries.Count == 0) return;
        var player = api.World?.Player?.Entity;
        if (player == null) return;
        var render = api.Render;
        var visible = new List<(TribeBoundaryView Boundary, int BaseY, bool IsOwn)>();
        foreach (var boundary in boundaries)
        {
            if (boundary.Dimension != player.Pos.Dimension) continue;
            int radius = Math.Clamp(boundary.Radius, 1, 1000);
            if (boundary.Edges.Count > 0)
            {
                if (!boundary.Edges.Any(edge => player.Pos.X >= Math.Min(edge.X1, edge.X2) - RenderRange
                    && player.Pos.X <= Math.Max(edge.X1, edge.X2) + RenderRange
                    && player.Pos.Z >= Math.Min(edge.Z1, edge.Z2) - RenderRange
                    && player.Pos.Z <= Math.Max(edge.Z1, edge.Z2) + RenderRange)) continue;
            }
            else if (DistanceToBoundary(player.Pos.X, player.Pos.Z, boundary.X, boundary.Z, radius) > RenderRange) continue;
            int baseY = boundary.Y;
            if (baseY == 0 && boundary.RegionId.Length == 0)
            {
                var key = (boundary.TribeId, boundary.X, boundary.Z, boundary.Dimension);
                if (!boundaryTerrainHeights.TryGetValue(key, out baseY))
                {
                    baseY = api.World!.BlockAccessor.GetTerrainMapheightAt(new BlockPos(boundary.X, 0, boundary.Z, boundary.Dimension)) + 1;
                    boundaryTerrainHeights[key] = baseY;
                }
            }
            visible.Add((boundary, baseY, boundary.TribeId == myTribeId));
        }
        if (visible.Count == 0) return;

        var previous = render.CurrentActiveShader;
        var shader = render.GetEngineShader(EnumShaderProgram.Blockhighlights);
        bool previousStopped = false;
        bool shaderStarted = false;
        bool rootMatrixPushed = false;
        try
        {
            if (previous != null)
            {
                previous.Stop();
                previousStopped = true;
            }
            shader.Use();
            shaderStarted = true;
            // The native highlight shader writes to the OIT buffers. Draw each side
            // once, including when the player is standing inside the territory.
            render.GlDisableCullFace();
            render.GlPushMatrix();
            rootMatrixPushed = true;
            render.GlLoadMatrix(render.CameraMatrixOrigin);
            var camera = player.CameraPos;
            foreach (var (boundary, baseY, isOwn) in visible)
            {
                MeshRef mesh;
                if (boundary.RegionId.Length > 0)
                {
                    var buildingKey = (boundary.RegionId, boundary.Revision, isOwn);
                    if (!buildingMeshes.TryGetValue(buildingKey, out mesh!))
                    { mesh = render.UploadMesh(BuildBuildingMeshData(boundary, isOwn)); buildingMeshes[buildingKey] = mesh; }
                }
                else
                {
                    var key = (Radius: Math.Clamp(boundary.Radius, 1, 1000), IsOwn: isOwn);
                    if (!boundaryMeshes.TryGetValue(key, out mesh!))
                    {
                        mesh = render.UploadMesh(BuildBoundaryMeshData(key.Radius, key.IsOwn));
                        boundaryMeshes.Add(key, mesh);
                    }
                }
                render.GlPushMatrix();
                try
                {
                    render.GlTranslate((float)(boundary.X - camera.X), (float)(baseY - camera.Y), (float)(boundary.Z - camera.Z));
                    shader.UniformMatrix("projectionMatrix", render.CurrentProjectionMatrix);
                    shader.UniformMatrix("modelViewMatrix", render.CurrentModelviewMatrix);
                    render.RenderMesh(mesh);
                }
                finally
                {
                    render.GlPopMatrix();
                }
            }
        }
        finally
        {
            try
            {
                if (rootMatrixPushed) render.GlPopMatrix();
            }
            finally
            {
                try
                {
                    if (shaderStarted)
                    {
                        render.GlEnableCullFace();
                        shader.Stop();
                    }
                }
                finally
                {
                    if (previousStopped) previous!.Use();
                }
            }
        }
    }

    private static MeshData SurfaceMesh(int vertices, int indices)
    {
        var mesh = new MeshData(vertices, indices, withUv: false, withFlags: false);
        mesh.SetMode(EnumDrawMode.Triangles);
        return mesh;
    }

    private static int BoundaryColor(bool own, bool pending, int alpha) =>
        pending ? ColorUtil.ColorFromRgba(255, 176, 48, alpha)
        : own ? ColorUtil.ColorFromRgba(55, 220, 85, alpha) : ColorUtil.ColorFromRgba(235, 70, 70, alpha);

    // Each row shares its vertices with the bands above and below it. A narrow
    // bright rim at ground level stays visible even when the top is far overhead.
    private static void AddWall(MeshData mesh, Vector2 a, Vector2 b, float bottom, float surface, float top,
        bool own, bool pending = false)
    {
        if (a == b || top <= bottom) return;
        int face = BoundaryColor(own, pending, 36);
        int rim = BoundaryColor(own, pending, 180);
        int start = mesh.VerticesCount;
        void Row(float y, int color)
        {
            int i = mesh.VerticesCount;
            mesh.AddVertexSkipTex(a.X, y, a.Y, color);
            mesh.AddVertexSkipTex(b.X, y, b.Y, color);
            if (i > start) mesh.AddIndices(false, i - 2, i - 1, i + 1, i - 2, i + 1, i);
        }

        const float fade = .15f;
        Row(bottom, rim);
        Row(bottom + fade, face);
        if (surface > bottom + fade && surface + 2 * fade < top - fade)
        {
            Row(surface, face);
            Row(surface + fade, rim);
            Row(surface + 2 * fade, face);
        }
        Row(top - fade, face);
        Row(top, rim);
    }

    internal static MeshData BuildBoundaryMeshData(int radius, bool isOwn)
    {
        radius = Math.Clamp(radius, 1, 1000);
        int segments = GetBoundarySegmentCount(radius);
        var mesh = SurfaceMesh(segments * 8, segments * 18);
        var previous = new Vector2(radius, 0);
        for (int i = 1; i <= segments; i++)
        {
            double angle = Math.Tau * i / segments;
            var next = i == segments ? new Vector2(radius, 0)
                : new Vector2((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius));
            AddWall(mesh, previous, next, 0, 0, BoundaryHeight, isOwn);
            previous = next;
        }
        return mesh;
    }

    internal static MeshData BuildBuildingMeshData(TribeBoundaryView boundary, bool own)
    {
        if (boundary.Edges.Count > 0) return BuildPopulationMeshData(boundary, own);
        var cells = TerritoryGeometry.Decode(boundary.Cells).ToHashSet();
        var mesh = SurfaceMesh(cells.Count * 4, cells.Count * 6);
        int color = BoundaryColor(own, false, 36);
        foreach (var p in cells)
        foreach (var f in BlockFacing.ALLFACES)
        {
            var next = new TerritoryCell(p.X + f.Normali.X, p.Y + f.Normali.Y, p.Z + f.Normali.Z);
            if (cells.Contains(next)) continue;
            TerritoryCell[] corners;
            if (f.Normali.X != 0)
            { int x = p.X + Math.Max(0, f.Normali.X); corners = [new(x,p.Y,p.Z), new(x,p.Y+1,p.Z), new(x,p.Y+1,p.Z+1), new(x,p.Y,p.Z+1)]; }
            else if (f.Normali.Y != 0)
            { int y = p.Y + Math.Max(0, f.Normali.Y); corners = [new(p.X,y,p.Z), new(p.X+1,y,p.Z), new(p.X+1,y,p.Z+1), new(p.X,y,p.Z+1)]; }
            else
            { int z = p.Z + Math.Max(0, f.Normali.Z); corners = [new(p.X,p.Y,z), new(p.X+1,p.Y,z), new(p.X+1,p.Y+1,z), new(p.X,p.Y+1,z)]; }
            int first = mesh.VerticesCount;
            foreach (var corner in corners)
                mesh.AddVertexSkipTex(corner.X - boundary.X, corner.Y - boundary.Y, corner.Z - boundary.Z, color);
            mesh.AddQuadIndices(first);
        }
        return mesh;
    }

    internal static MeshData BuildPopulationMeshData(TribeBoundaryView boundary, bool own)
    {
        // Drawn footprints send directed edges in cell order, not perimeter order.
        // Leave open ends and diagonally touching contours at their exact grid point.
        var starts = new Dictionary<(int X, int Z), TerritoryBoundaryEdge?>();
        foreach (var edge in boundary.Edges)
            if (!starts.TryAdd((edge.X1, edge.Z1), edge)) starts[(edge.X1, edge.Z1)] = null;

        Vector2 Local(int x, int z) => new(x - boundary.X, z - boundary.Z);
        var corners = new Dictionary<(int X, int Z), (Vector2 Entry, Vector2 Exit)>();
        foreach (var edge in boundary.Edges)
        {
            var end = (edge.X2, edge.Z2);
            if (starts.GetValueOrDefault(end) is not { } next || edge.BelowY != next.BelowY
                || edge.AboveY != next.AboveY || edge.SurfaceY != next.SurfaceY || edge.PendingShrink != next.PendingShrink) continue;
            var point = Local(edge.X2, edge.Z2);
            var incoming = point - Local(edge.X1, edge.Z1);
            var outgoing = Local(next.X2, next.Z2) - point;
            if (incoming == Vector2.Zero || outgoing == Vector2.Zero || Vector2.Dot(incoming, outgoing) != 0) continue;
            corners[end] = (point - Vector2.Normalize(incoming) * CornerInset, point + Vector2.Normalize(outgoing) * CornerInset);
        }

        int segments = boundary.Edges.Count + corners.Count * CornerSteps;
        var mesh = SurfaceMesh(segments * 14, segments * 36);
        foreach (var edge in boundary.Edges)
        {
            void Wall(Vector2 a, Vector2 b) => AddWall(mesh, a, b, edge.BelowY - boundary.Y,
                edge.SurfaceY - boundary.Y, edge.AboveY - boundary.Y, own, edge.PendingShrink);

            var start = corners.TryGetValue((edge.X1, edge.Z1), out var from) ? from.Exit : Local(edge.X1, edge.Z1);
            var end = Local(edge.X2, edge.Z2);
            if (!corners.TryGetValue((edge.X2, edge.Z2), out var turn))
            {
                Wall(start, end);
                continue;
            }
            Wall(start, turn.Entry);
            var previous = turn.Entry;
            for (int i = 1; i <= CornerSteps; i++)
            {
                float t = (float)i / CornerSteps;
                var point = Vector2.Lerp(Vector2.Lerp(turn.Entry, end, t), Vector2.Lerp(end, turn.Exit, t), t);
                Wall(previous, point);
                previous = point;
            }
        }
        return mesh;
    }

    internal static int GetBoundarySegmentCount(int radius) =>
        Math.Clamp((int)Math.Ceiling(Math.PI * 2 * Math.Clamp(radius, 1, 1000) / BoundaryTargetSegmentLength), 24, BoundaryMaxSegments);

    private static double DistanceToBoundary(double x, double z, int centerX, int centerZ, int radius)
    {
        return Math.Max(Math.Sqrt(Math.Pow(x - centerX, 2) + Math.Pow(z - centerZ, 2)) - radius, 0);
    }

    public void Dispose()
    {
        api.Event.UnregisterRenderer(this, EnumRenderStage.Ortho);
        api.Event.UnregisterRenderer(this, EnumRenderStage.OIT);
        foreach (var mesh in boundaryMeshes.Values) mesh.Dispose();
        boundaryMeshes.Clear();
        foreach (var mesh in buildingMeshes.Values) mesh.Dispose();
        buildingMeshes.Clear();
        boundaryTerrainHeights.Clear();
        home.Dispose();
        campfire.Dispose();
    }
}
