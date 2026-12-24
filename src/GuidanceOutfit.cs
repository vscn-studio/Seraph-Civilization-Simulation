using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeraphCivilizationSimulation;

// Only the extra clothing is uploaded. The player keeps their normal skin and inventory.
internal sealed class GuidanceOutfit : IDisposable
{
    internal const string Robe = "entity/humanoid/seraphclothes/upperbodyover/travelers-earthrobe";
    internal const string Shapes = "shapes/entity/humanoid/seraph/clothing/upperbodyover/";
    private MultiTextureMeshRef? mesh;
    private ClientAnimator? fittedTo;

    private sealed class Fabric(Size2i size, TextureAtlasPosition position) : ITexPositionSource
    {
        public Size2i AtlasSize => size;
        public TextureAtlasPosition this[string code] => position;
    }

    internal static Shape Fit(ClientAnimator model, Shape sleeves, Shape collar, ILogger logger)
    {
        var rig = new Shape { Elements = model.RootElements.Select(root => root.Clone()).ToArray() };
        foreach (var root in rig.Elements)
            root.WalkRecursive(part => Array.Clear(part.FacesResolved!));
        foreach (var piece in new[] { sleeves, collar })
        {
            piece.Elements = piece.Elements.Where(e => e.StepParentName is not ("UpperFootL" or "UpperFootR")).ToArray();
            rig.StepParentShape(piece, "introduction-", Robe, "HansJack", logger, (_, _) => { });
        }
        return rig;
    }

    internal static MeshData MakeMesh(ITesselatorAPI tesselator, Shape shape, Size2i size, TextureAtlasPosition fabric)
    {
        tesselator.TesselateShape(new TesselationMetaData
        {
            TypeForLogging = "HansJack", WithJointIds = true, WithDamageEffect = true,
            TexSource = new Fabric(size, fabric), Rotation = new Vec3f()
        }, shape, out var data);
        return data;
    }

    internal void Prepare(ICoreClientAPI api, EntityPlayer player, ClientAnimator model)
    {
        if (fittedTo == model || api.Tesselator == null) return;
        Dispose();
        fittedTo = model;
        try
        {
            // Avoid two overlapping coats on players who already have visible outerwear.
            if (player.GetBehavior<EntityBehaviorPlayerInventory>() is { hideClothing: false, Inventory: { } gear }
                && (!gear[(int)EnumCharacterDressType.UpperBodyOver].Empty || !gear[(int)EnumCharacterDressType.ArmorBody].Empty)) return;
            if (Shape.TryGet(api, Shapes + "longsleeve.json") is not { } sleeves
                || Shape.TryGet(api, Shapes + "collar-longsleeve-fancy.json") is not { } collar
                || !api.EntityTextureAtlas.GetOrInsertTexture(new AssetLocation(Robe), out _, out var fabric)) return;
            var shape = Fit(model, sleeves, collar, api.Logger);
            var data = MakeMesh(api.Tesselator, shape, api.EntityTextureAtlas.Size, fabric);
            if (data.VerticesCount > 0) mesh = api.Render.UploadMultiTextureMesh(data);
        }
        catch (Exception ex)
        {
            api.Logger.Warning("Could not fit HansJack's robe: {0}", ex);
        }
    }

    // RenderEntityToGui leaves the preview's model matrix and joint buffer bound.
    internal void Draw(IRenderAPI render, MultiTextureMeshRef? head, ClientAnimator preview)
    {
        if (mesh == null && head == null) return;
        var shader = render.CurrentActiveShader;
        try
        {
            shader.Uniform("applyAnimation", 1);
            shader.Uniform("normalShaded", 1);
            if (head != null)
            {
                shader.UBOs["Animation"].Update(preview.Matrices, 0, preview.Matrices.Length * sizeof(float));
                render.RenderMultiTextureMesh(head, "tex2d");
            }
            if (mesh != null) render.RenderMultiTextureMesh(mesh, "tex2d");
        }
        finally
        {
            shader.Uniform("normalShaded", 0);
            shader.Uniform("applyAnimation", 0);
        }
    }

    public void Dispose()
    {
        mesh?.Dispose();
        mesh = null;
        fittedTo = null;
    }
}
