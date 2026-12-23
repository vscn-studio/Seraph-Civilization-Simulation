using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeraphCivilizationSimulation;

// The copied center is relative to each physical sheet's center, in voxels.
// Never recompute coverage on load or extension. Only a paid stroke adds ink.
internal sealed record PaperPrint(string Id, string Material, ITreeAttribute Source, BlockFacing Forward,
    float CenterX, float CenterY)
{
    internal int Size => Material == "papyrus" ? 12 : 16;

    internal void Save(ITreeAttribute tree)
    {
        var data = new TreeAttribute();
        data.SetString("id", Id);
        data.SetString("material", Material);
        data.SetInt("forward", Forward.Index);
        data.SetFloat("u", CenterX);
        data.SetFloat("v", CenterY);
        data["source"] = Source;
        tree["print"] = data;
    }

    internal static PaperPrint? Load(ITreeAttribute tree)
    {
        var data = tree.GetTreeAttribute("print");
        if (data?.GetTreeAttribute("source") is not { } source) return null;
        return new(data.GetString("id"), data.GetString("material"), source,
            BlockFacing.HORIZONTALS[data.GetInt("forward") & 3], data.GetFloat("u"), data.GetFloat("v"));
    }

    internal static List<MountedPaper> Covered(IBlockAccessor blocks, MountedPaper start, double x, double y, int size)
    {
        // A native print reaches at most eight voxels from the hit. Search
        // the surrounding cells, then walk only shared edges under the ink.
        var r = start.Sheet.Right;
        var d = start.Sheet.Down;
        var nearby = new HashSet<(BlockPos, string)>();
        var candidates = new List<(MountedPaper Paper, PaperRect Rect)>();
        var rect = start.Project(start);
        foreach (var occupied in start.Sheet.Cells(start.Anchor))
        for (int i = -1; i <= 1; i++)
        for (int j = -1; j <= 1; j++)
        {
            var pos = occupied.AddCopy(i*r.X+j*d.X, i*r.Y+j*d.Y, i*r.Z+j*d.Z);
            if (blocks.GetBlockEntity(pos) is not BlockEntityMountedMap cell) continue;
            foreach (var part in cell.Parts)
            {
                if (!nearby.Add((part.Anchor, part.Id)) || !start.Coplanar(part)) continue;
                var bounds = start.Project(part);
                if (bounds.Right <= x - size/2 || bounds.X >= x + size/2
                    || bounds.Bottom <= y - size/2 || bounds.Y >= y + size/2) continue;
                if (MountedPaper.Owner(blocks, part) is { Drawing: null } owner && !owner.Same(start))
                    candidates.Add((owner, bounds));
            }
        }
        var connected = new List<(MountedPaper Paper, PaperRect Rect)> { (start, rect) };
        for (int i = 0; i < connected.Count; i++)
        for (int j = candidates.Count - 1; j >= 0; j--)
        {
            if (!connected[i].Rect.Touches(candidates[j].Rect)) continue;
            connected.Add(candidates[j]);
            candidates.RemoveAt(j);
        }
        return connected.Select(c => c.Paper).ToList();
    }

    internal static void Copy(IServerPlayer player, ItemSlot slot, BlockSelection selection)
    {
        var entity = player.Entity;
        var world = entity.World;
        var blocks = world.BlockAccessor;
        if (world.Side != EnumAppSide.Server || !entity.Alive || !entity.Controls.ShiftKey
            || slot != player.InventoryManager.ActiveHotbarSlot || slot.Itemstack is not { } source
            || RecordedPaperMap.Describe(source) == null || LegacyMapBundle.IsStitched(source)
            || selection.Position.dimension != entity.Pos.Dimension || selection.HitPosition == null) return;
        void Fail(string key, params object[] args) => player.SendIngameError("mapprint", Lang.GetL(player.LanguageCode, "vsscsmod:ui." + key, args));
        if (ImmersiveMapCompatibility.Locked(source)) { Fail("map-marker-locked"); return; }
        var pencil = entity.LeftHandItemSlot;
        if (!ItemBlankMap.HasPencil(pencil)) { Fail("map-print-pencil"); return; }
        if (MountedPaper.Find(blocks, selection) is not { Drawing: null } start) { Fail("map-print-target"); return; }
        var hit = selection.HitPosition.AddCopy(selection.Position.X, selection.Position.InternalY, selection.Position.Z);
        if (entity.Pos.XYZ.Add(entity.LocalEyePos).SquareDistanceTo(hit) > 36) return;
        var (x, y) = start.Project(selection);
        if (!double.IsFinite(x) || !double.IsFinite(y)) return;
        var material = source.Item.LastCodePart();
        var covered = Covered(blocks, start, x, y, material == "papyrus" ? 12 : 16);
        var tool = pencil.Itemstack!;
        if (tool.Collectible.GetRemainingDurability(tool) < covered.Count)
        { Fail("map-print-wear", covered.Count); return; }
        if (covered.Any(p => !p.CanEdit(world, player))) { Fail("blank-map-place-failed"); return; }

        var snapshot = source.Attributes.Clone();
        var id = Guid.NewGuid().ToString("N");
        tool.Collectible.DamageItem(world, entity, pencil, covered.Count);
        foreach (var paper in covered)
        {
            var bounds = start.Project(paper);
            paper.Print = new(id, material, snapshot, start.Sheet.Forward,
                (float)(x - (bounds.X + bounds.Right) * .5), (float)(y - (bounds.Y + bounds.Bottom) * .5));
        }
        foreach (var anchor in covered.Select(p => p.Anchor).Distinct())
            blocks.GetBlockEntity(anchor)?.MarkDirty(true);
    }

    internal void Render(ICoreClientAPI api, MountedPaper paper, List<IDisposable> renderers)
    {
        if (api.World.GetItem(new AssetLocation("immersivemaps", "map-" + Material)) is { } native)
            renderers.Add(new MountedMapRenderer(api, paper.Anchor, paper.Sheet with { Forward = Forward },
                new ItemStack(native) { Attributes = Source.Clone() }, this));
    }
}
