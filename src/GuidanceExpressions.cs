using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace SeraphCivilizationSimulation;

// Expressions in Vintage Story are geometry attached to the head, not textures.
internal sealed class GuidanceExpressions : IDisposable
{
    internal const string Directory = "shapes/entity/humanoid/seraphskinparts/face/";
    internal static readonly string[] Reactions = ["angry", "smirk", "upset", "tired"];
    private readonly Dictionary<string, MultiTextureMeshRef?> meshes = [];
    private ClientAnimator? source;
    private bool needsFace;
    private int joint;
    private int index = -1;
    private float remaining;
    internal string? Current => remaining > 0 ? Reactions[index] : null;

    internal void React()
    {
        index = (index + 1) % Reactions.Length;
        remaining = 1.05f;
    }

    internal void Advance(float dt) => remaining = Math.Max(0, remaining - dt);

    internal static Shape ReplaceFace(ClientAnimator model, int head, Shape expression, ILogger logger)
    {
        var rig = new Shape
        {
            Elements = model.RootElements.Select(root => root.Clone()).ToArray(),
            TextureWidth = 32, TextureHeight = 76,
            TextureSizes = { ["skinpart-hair"] = [48, 48] }
        };
        rig.RemoveElements(["eyesroot"]);
        foreach (var root in rig.Elements)
            root.WalkRecursive(part =>
            {
                if (part.JointId != head) Array.Clear(part.FacesResolved!);
            });
        if (!rig.StepParentShape(expression, "skinpart-", "expression", "HansJack", logger, (_, _) => { }))
            throw new InvalidOperationException("The expression cannot attach to this rig.");
        return rig;
    }

    internal MultiTextureMeshRef? Prepare(ICoreClientAPI api, ClientAnimator model, EntityPlayerShapeRenderer renderer)
    {
        if (source != model)
        {
            Dispose();
            source = model;
            joint = model.GetPosebyName("Head")?.ForElement.JointId ?? 0;
            needsFace = model.GetPosebyName("skinpart-eyesroot") == null && model.GetPosebyName("eyesroot") == null;
        }
        string? face = Current ?? (needsFace ? "neutral" : null);
        if (face == null || joint <= 0 || renderer.skinTexPos == null || api.Tesselator == null) return null;
        if (meshes.TryGetValue(face, out var cached)) return cached;
        meshes[face] = null;
        try
        {
            if (Shape.TryGet(api, Directory + face + ".json") is not { } expression) return null;
            var shape = ReplaceFace(model, joint, expression, api.Logger);
            api.Tesselator.TesselateShape(new TesselationMetaData
            {
                TexSource = renderer, TypeForLogging = "HansJack", WithJointIds = true, WithDamageEffect = true
            }, shape, out var data);
            if (data.VerticesCount > 0) meshes[face] = api.Render.UploadMultiTextureMesh(data);
        }
        catch (Exception ex)
        {
            api.Logger.Warning("HansJack expression {0} unavailable: {1}", face, ex);
        }
        return meshes[face];
    }

    // Collapse only the preview head for the native body draw. Restore its
    // transform before drawing the replacement so the two faces never overlap.
    internal void DrawBody(ClientAnimator preview, Action draw)
    {
        Span<float> saved = stackalloc float[16];
        var head = preview.Matrices.AsSpan(joint * 16, 16);
        head.CopyTo(saved);
        head.Clear();
        head[15] = 1;
        try { draw(); }
        finally { saved.CopyTo(head); }
    }

    public void Dispose()
    {
        foreach (var mesh in meshes.Values) mesh?.Dispose();
        meshes.Clear();
        source = null;
    }
}
