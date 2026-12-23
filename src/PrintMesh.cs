using System.Runtime.CompilerServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace SeraphCivilizationSimulation;

// All fragments of one stroke request a single native terrain and waypoint
// texture pair. Only the cropped quads below belong to the mounted sheets.
internal sealed class PrintMesh : IDisposable
{
    private sealed class Shared(ItemStack paper)
    {
        internal readonly ItemStack Paper = paper;
        internal int Users;
        internal object? State;
        internal MultiTextureMeshRef? Model;
        internal MeshData? Terrain, Marker;
    }

    private static readonly ConditionalWeakTable<ICoreClientAPI, Dictionary<string, Shared>> Clients = new();
    private static readonly ConditionalWeakTable<ItemStack, Shared> Sources = new();
    private readonly ICoreClientAPI api;
    private readonly PaperPrint print;
    private readonly Shared shared;
    private readonly float side;
    private readonly List<(MeshData Mesh, float[] Last)> layers = [];
    private MultiTextureMeshRef? projected, original;
    internal ItemStack Paper => shared.Paper;

    internal PrintMesh(ICoreClientAPI api, PaperPrint print, MountedMap sheet, ItemStack stack)
    {
        this.api = api;
        this.print = print;
        side = Math.Max(sheet.Bounds.XSize, sheet.Bounds.YSize) * 16;
        var sources = Clients.GetOrCreateValue(api);
        if (!sources.TryGetValue(print.Id, out var source))
        {
            sources[print.Id] = source = new Shared(stack);
            Sources.Add(stack, source);
        }
        shared = source;
        shared.Users++;
    }

    internal static void Observe(ItemStack stack, object state)
    {
        if (Sources.TryGetValue(stack, out var source)) source.State = state;
    }

    internal static MeshData Quad(PaperPrint ink, float side, int layer, float[] uv, bool back = false)
    {
        var mesh = QuadMeshUtil.GetQuad();
        if (!back) Array.Reverse(mesh.Indices);
        mesh.Flags = new int[4];
        mesh.Rgba = Enumerable.Repeat((byte)255, 16).ToArray();
        for (int i = 0; i < 4; i++)
        {
            mesh.xyz[3*i] = Math.Clamp((ink.CenterX * 2 + mesh.xyz[3*i] * ink.Size) / side, -1f, 1f);
            mesh.xyz[3*i+1] = Math.Clamp((ink.CenterY * 2 + mesh.xyz[3*i+1] * ink.Size) / side, -1f, 1f);
            mesh.xyz[3*i+2] = back ? -.01f : layer * .01f;
        }
        SetUv(mesh, ink, side, uv);
        return mesh;
    }

    private static void SetUv(MeshData mesh, PaperPrint ink, float side, float[] uv)
    {
        for (int i = 0; i < 4; i++)
        {
            float u = .5f + (mesh.xyz[3*i] * side / 2 - ink.CenterX) / ink.Size;
            float v = .5f + (mesh.xyz[3*i+1] * side / 2 - ink.CenterY) / ink.Size;
            // Terrain UVs already contain the original reading angle.
            mesh.Uv[2*i] = uv[0] + (uv[2] - uv[0]) * u + (uv[6] - uv[0]) * v;
            mesh.Uv[2*i+1] = uv[1] + (uv[3] - uv[1]) * u + (uv[7] - uv[1]) * v;
        }
    }

    private static readonly float[] Full = [0, 0, 1, 0, 1, 1, 0, 1];

    internal MultiTextureMeshRef? Project(MultiTextureMeshRef model)
    {
        if (shared.State == null) return null;
        if (shared.Model != model)
        {
            shared.Terrain = (MeshData?)ImmersiveMapCompatibility.Property(shared.State, "TerrainMesh");
            shared.Marker = (MeshData?)ImmersiveMapCompatibility.Property(shared.State, "MarkerMesh");
            shared.Model = model;
        }
        if (shared.Terrain == null) return null;
        int dataLayers = shared.Marker == null ? 2 : 3;
        float[] Uv(int layer) => layer == 0 ? shared.Terrain.Uv
            : layer == 1 ? Full : layer == dataLayers ? Full : shared.Marker!.Uv;
        if (original != model)
        {
            projected?.Dispose();
            layers.Clear();
            int count = dataLayers + 1;
            for (int i = 0; i < count; i++)
            {
                var uv = Uv(i);
                layers.Add((Quad(print, side, i, uv, i == dataLayers), uv[..8]));
            }
            int[] textures = shared.Marker == null
                ? [model.textureids[0], model.textureids[1], model.textureids[^1]]
                : [model.textureids[0], model.textureids[1], model.textureids[2], model.textureids[^1]];
            projected = new MultiTextureMeshRef(layers.Select(l => api.Render.UploadMesh(l.Mesh)).ToArray(), textures);
            original = model;
        }
        for (int i = 0; i < layers.Count; i++)
        {
            var uv = Uv(i).AsSpan(0, 8);
            var (mesh, last) = layers[i];
            if (uv.SequenceEqual(last)) continue;
            uv.CopyTo(last);
            SetUv(mesh, print, side, last);
            api.Render.UpdateMesh(projected!.meshrefs[i], mesh);
        }
        return projected;
    }

    public void Dispose()
    {
        projected?.Dispose();
        if (--shared.Users != 0) return;
        Clients.GetOrCreateValue(api).Remove(print.Id);
        Sources.Remove(shared.Paper);
    }
}
