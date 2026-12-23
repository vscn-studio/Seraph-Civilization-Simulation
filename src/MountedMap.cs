using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace SeraphCivilizationSimulation;

// A single sheet is anchored in the cell outside the hit face. The paper can
// cross a block boundary without being recentered, clipped or split into drops.
internal sealed record MountedMap(BlockFacing Face, Cuboidf Bounds, BlockFacing Forward)
{
    // Reserve the cells under the sheet in the plane parallel to the hit face.
    // Even on a recessed surface the backing block itself must stay intact.
    internal IEnumerable<BlockPos> Cells(BlockPos anchor)
    {
        var n = Face.Normali;
        static int Start(int normal, float min) => normal == 0 && min < 0 ? -1 : 0;
        static int End(int normal, float max) => normal == 0 && max > 1 ? 1 : 0;
        for (int x = Start(n.X, Bounds.X1); x <= End(n.X, Bounds.X2); x++)
        for (int y = Start(n.Y, Bounds.Y1); y <= End(n.Y, Bounds.Y2); y++)
        for (int z = Start(n.Z, Bounds.Z1); z <= End(n.Z, Bounds.Z2); z++)
            yield return anchor.AddCopy(x, y, z);
    }

    internal Vec3i Right => BlockFacing.HORIZONTALS[(Forward.Index + 1) % 4].Normali;
    internal Vec3i Down => (Face.IsHorizontal ? BlockFacing.DOWN : Face == BlockFacing.UP ? Forward.Opposite : Forward).Normali;

    internal static MountedMap? At(BlockFacing face, Vec3d hit, float yaw, int size, BlockFacing? aligned = null)
    {
        static bool Valid(double v) => double.IsFinite(v) && v >= -.0001 && v <= 1.0001;
        if (!Valid(hit.X) || !Valid(hit.Y) || !Valid(hit.Z) || !float.IsFinite(yaw)) return null;
        var forward = face.IsHorizontal ? face.Opposite : aligned ?? BlockFacing.HORIZONTALS[GameMath.Mod((int)MathF.Round(-yaw / (MathF.PI / 2)), 4)];
        var paper = new MountedMap(face, new Cuboidf(), forward);
        var right = paper.Right;
        var down = paper.Down;
        var normal = face.Normali;

        // For negative axes the hit voxel's high edge is the start of the sheet.
        (float min, float max) Axis(double value, int n, int direction)
        {
            if (n != 0)
            {
                float plane = (float)Math.Clamp(value, 0, 1) - n;
                return n > 0 ? (plane, plane + 1f / 64) : (plane - 1f / 64, plane);
            }
            int cell = Math.Clamp((int)Math.Floor(value * 16), 0, 15);
            int first = direction > 0 ? cell : cell + 1 - size;
            return (first / 16f, (first + size) / 16f);
        }
        var x = Axis(hit.X, normal.X, right.X + down.X);
        var y = Axis(hit.Y, normal.Y, right.Y + down.Y);
        var z = Axis(hit.Z, normal.Z, right.Z + down.Z);
        paper.Bounds.Set(x.min, y.min, z.min, x.max, y.max, z.max);
        return paper;
    }
}

public sealed class BlockMountedMap : Block
{
    // A partially occupied cell can accept another sheet. Actual voxel overlap
    // is checked in DoPlaceBlock before writing any of the cells.
    public override bool IsReplacableBy(Block block) => block is BlockMountedMap || base.IsReplacableBy(block);

    public override bool DoPlaceBlock(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, ItemStack byItemStack)
    {
        bool drawn = RecordedPaperMap.Describe(byItemStack) != null && !LegacyMapBundle.IsStitched(byItemStack);
        if (world.Side != EnumAppSide.Server || !byPlayer.Entity.Controls.CtrlKey || byItemStack.StackSize != 1
            || (!drawn && byItemStack.Item is not ItemBlankMap)
            || byItemStack.Item.LastCodePart() != LastCodePart() || blockSel.Face == null || blockSel.HitPosition == null) return false;
        var pos = blockSel.Position;
        var support = pos.AddCopy(blockSel.Face.Opposite);
        var blocks = world.BlockAccessor;
        var entity = byPlayer.Entity;
        var target = blockSel.HitPosition.AddCopy(support.X, support.InternalY, support.Z);
        if (entity.Pos.Dimension != pos.dimension || entity.Pos.XYZ.Add(entity.LocalEyePos).SquareDistanceTo(target) > 36
            || !world.Claims.TryAccess(byPlayer, support, EnumBlockAccessFlags.BuildOrBreak)
            || blocks.GetBlock(support, BlockLayersAccess.Solid).Id == 0 || blocks.GetBlock(support) is BlockMountedMap) return false;
        var sheet = MountedMap.At(blockSel.Face, blockSel.HitPosition, entity.Pos.Yaw, LastCodePart() == "papyrus" ? 12 : 16,
            (blockSel as MountedPaper.Extension)?.Forward);
        if (sheet == null) return false;
        var paper = new MountedPaper(pos.Copy(), sheet, LastCodePart(), Guid.NewGuid().ToString("N"));
        if (drawn) paper.Drawing = byItemStack.Attributes.Clone();
        var cells = sheet.Cells(pos).ToArray();
        foreach (var cell in cells)
        {
            if (!blocks.IsValidPos(cell) || blocks.GetBlock(cell, BlockLayersAccess.Fluid).Id != 0) return false;
            if (blocks.GetBlock(cell).Id != 0)
            {
                if (blocks.GetBlockEntity(cell) is not BlockEntityMountedMap existing || drawn) return false;
                foreach (var neighbor in existing.Parts)
                    if (!paper.Coplanar(neighbor) || paper.Project(paper).Overlaps(paper.Project(neighbor))
                        || MountedPaper.Owner(blocks, neighbor) is not { Drawing: null }) return false;
            }
            if (cell.Equals(pos)) continue;
            var part = blockSel.Clone();
            part.Position = cell;
            string failure = "";
            if (!CanPlaceBlock(world, byPlayer, part, ref failure)) return false;
        }

        var created = new List<BlockPos>();
        foreach (var cell in cells)
        {
            if (blocks.GetBlockEntity(cell) is BlockEntityMountedMap) continue;
            blocks.SetBlock(Id, cell);
            created.Add(cell);
            if (blocks.GetBlockEntity(cell) is BlockEntityMountedMap) continue;
            foreach (var placed in created)
                if (blocks.GetBlock(placed).Id == Id) blocks.SetBlock(0, placed);
            return false;
        }
        foreach (var cell in cells)
        {
            var mounted = (BlockEntityMountedMap)blocks.GetBlockEntity(cell);
            mounted.Parts = [.. mounted.Parts, paper];
            mounted.MarkDirty(true);
        }
        return true;
    }

    public override Cuboidf[] GetSelectionBoxes(IBlockAccessor blocks, BlockPos pos)
        => blocks.GetBlockEntity(pos) is BlockEntityMountedMap cell ? cell.Parts.Select(p => p.BoundsAt(pos)).ToArray() : [];

    public override float OnGettingBroken(IPlayer player, BlockSelection selection, ItemSlot slot, float resistance, float dt, int counter)
        => player.Entity.Controls.CtrlKey ? 0 : 1;

    public override void OnBlockBroken(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1)
    {
        if (byPlayer == null) { base.OnBlockBroken(world, pos, byPlayer!, dropQuantityMultiplier); return; }
        if (!byPlayer.Entity.Controls.CtrlKey || !byPlayer.Entity.Alive || world.Side != EnumAppSide.Server) return;
        var blocks = world.BlockAccessor;
        if (blocks.GetBlockEntity(pos) is not BlockEntityMountedMap cell || cell.Parts.Length == 0) return;
        var selection = byPlayer.CurrentBlockSelection;
        var paper = cell.Parts.Length == 1 ? MountedPaper.Owner(blocks, cell.Parts[0])
            : selection?.Position.Equals(pos) == true ? MountedPaper.Find(blocks, selection) : null;
        if (paper?.Item(world) is not { } stack || !paper.CanEdit(world, byPlayer)) return;
        // The native break path removes the whole block. Run its protection
        // behaviors first, then remove only the selected sheet from shared cells.
        foreach (var behavior in BlockBehaviors)
        {
            var handling = EnumHandling.PassThrough;
            behavior.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier, ref handling);
            if (handling is EnumHandling.PreventDefault or EnumHandling.PreventSubsequent) return;
        }
        Remove(blocks, paper);
        if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative
            && !byPlayer.InventoryManager.TryGiveItemstack(stack, true) && stack.StackSize > 0)
            world.SpawnItemEntity(stack, byPlayer.Entity.Pos.XYZ);
    }

    private static void Remove(IBlockAccessor blocks, MountedPaper paper, BlockPos? removed = null)
    {
        foreach (var pos in paper.Sheet.Cells(paper.Anchor))
        {
            if (pos.Equals(removed) || blocks.GetBlockEntity(pos) is not BlockEntityMountedMap cell
                || !cell.Parts.Any(paper.Same)) continue;
            cell.Parts = cell.Parts.Where(part => !paper.Same(part)).ToArray();
            if (cell.Parts.Length == 0) blocks.SetBlock(0, pos);
            else cell.MarkDirty(true);
        }
    }

    public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos)
    {
        if (world.Side == EnumAppSide.Server && world.BlockAccessor.GetBlockEntity(pos) is BlockEntityMountedMap cell)
        {
            var parts = cell.Parts;
            cell.Parts = [];
            foreach (var part in parts) Remove(world.BlockAccessor, part, pos);
        }
        base.OnBlockRemoved(world, pos);
    }

    public override void OnNeighbourBlockChange(IWorldAccessor world, BlockPos pos, BlockPos neibpos)
    {
        var blocks = world.BlockAccessor;
        if (world.Side != EnumAppSide.Server || blocks.GetBlockEntity(pos) is not BlockEntityMountedMap cell
            || blocks.GetBlock(neibpos, BlockLayersAccess.Solid).Id != 0) return;
        foreach (var part in cell.Parts)
        {
            if (!pos.Equals(part.Anchor) || !pos.AddCopy(part.Sheet.Face.Opposite).Equals(neibpos) || part.Item(world) is not { } stack) continue;
            Remove(blocks, part);
            world.SpawnItemEntity(stack, pos);
        }
    }

    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos)
    {
        if (pos != null && world.BlockAccessor.GetBlockEntity(pos) is BlockEntityMountedMap cell)
        {
            var selection = (world as IClientWorldAccessor)?.Player.CurrentBlockSelection;
            int index = selection?.Position.Equals(pos) == true ? selection.SelectionBoxIndex : 0;
            if (cell.Parts.ElementAtOrDefault(index) is { } part && MountedPaper.Owner(world.BlockAccessor, part)?.Item(world) is { } stack)
                return stack;
        }
        return new(world.GetItem(new AssetLocation("vsscsmod", "blankmap-" + LastCodePart())));
    }

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1)
        => world.BlockAccessor.GetBlockEntity(pos) is BlockEntityMountedMap cell
            ? cell.Parts.Select(part => MountedPaper.Owner(world.BlockAccessor, part)?.Item(world)).OfType<ItemStack>().ToArray() : [];
}

public sealed class BlockEntityMountedMap : BlockEntity
{
    internal MountedPaper[] Parts = [];
    private readonly List<IDisposable> renderers = [];

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);
        RefreshRenderers();
    }

    private void ClearRenderers()
    {
        foreach (var renderer in renderers) renderer.Dispose();
        renderers.Clear();
    }

    private void RefreshRenderers()
    {
        ClearRenderers();
        if (Api is not ICoreClientAPI client) return;
        foreach (var part in Parts)
        {
            if (!Pos.Equals(part.Anchor)) continue;
            if (part.Drawing != null && part.Item(client.World) is { } paper)
                renderers.Add(new MountedMapRenderer(client, Pos, part.Sheet, paper));
            part.Print?.Render(client, part, renderers);
        }
    }

    public override void OnBlockRemoved()
    {
        ClearRenderers();
        base.OnBlockRemoved();
    }

    public override void OnBlockUnloaded()
    {
        ClearRenderers();
        base.OnBlockUnloaded();
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        if (Parts.Length == 0) return;
        Parts[0].Save(tree, Pos);
        for (int i = 1; i < Parts.Length; i++)
        {
            var child = new TreeAttribute();
            Parts[i].Save(child, Pos);
            tree["part" + i] = child;
        }
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
    {
        base.FromTreeAttributes(tree, worldAccessForResolve);
        var list = new List<MountedPaper>();
        // The first part retains the 1.0.10/1.0.11 tree layout.
        for (int i = 0; i < 16; i++)
        {
            var child = i == 0 ? tree : tree.GetTreeAttribute("part" + i);
            if (child == null || MountedPaper.Load(child, Pos, Block?.LastCodePart() ?? "papyrus") is not { } part) break;
            list.Add(part);
        }
        Parts = list.ToArray();
        RefreshRenderers();
        if (Api?.Side == EnumAppSide.Client) Api.World.BlockAccessor.MarkBlockDirty(Pos);
    }

    public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tessThreadTesselator)
    {
        if (Api is not ICoreClientAPI client) return true;
        foreach (var part in Parts)
        {
            // Drawn paper is rendered exclusively by Immersive Maps. A blank
            // cube beneath it appears as a second, floating map on walls.
            if (!Pos.Equals(part.Anchor) || part.Drawing != null || part.Print != null) continue;
            var mesh = client.TesselatorManager.GetDefaultBlockMesh(Block).Clone();
            var sheet = part.Sheet;
            var b = sheet.Bounds;
            var r = sheet.Right;
            var d = sheet.Down;
            var n = sheet.Face.Normali;
            mesh.Translate(-.5f, -.5f, -.5f);
            mesh.MatrixTransform(new float[] {
                r.X, r.Y, r.Z, 0, -d.X, -d.Y, -d.Z, 0, n.X, n.Y, n.Z, 0, 0, 0, 0, 1
            });
            mesh.Scale(new Vec3f(), b.XSize, b.YSize, b.ZSize);
            mesh.Translate((b.X1 + b.X2) / 2, (b.Y1 + b.Y2) / 2, (b.Z1 + b.Z2) / 2);
            mesher.AddMeshData(mesh);
        }
        return true;
    }
}
