using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace SeraphCivilizationSimulation;

// Coordinates on the paper, in voxels, relative to a nearby block (never absolute floats).
internal readonly record struct PaperRect(int X, int Y, int Right, int Bottom)
{
    internal bool Touches(PaperRect other)
        => ((X == other.Right || Right == other.X) && Y < other.Bottom && Bottom > other.Y)
        || ((Y == other.Bottom || Bottom == other.Y) && X < other.Right && Right > other.X);

    internal bool Overlaps(PaperRect other)
        => X < other.Right && Right > other.X && Y < other.Bottom && Bottom > other.Y;
}

internal sealed class MountedPaper(BlockPos anchor, MountedMap sheet, string material, string id)
{
    internal readonly BlockPos Anchor = anchor;
    internal readonly MountedMap Sheet = sheet;
    internal readonly string Material = material;
    internal readonly string Id = id;
    internal ITreeAttribute? Drawing;
    internal PaperPrint? Print;

    internal bool Same(MountedPaper other) => Anchor.Equals(other.Anchor) && Id == other.Id;

    internal Cuboidf BoundsAt(BlockPos pos)
        => Sheet.Bounds.Clone().Translate(Anchor.X - pos.X, Anchor.Y - pos.Y, Anchor.Z - pos.Z);

    internal bool Coplanar(MountedPaper other)
    {
        if (Sheet.Face != other.Sheet.Face) return false;
        var b = other.BoundsAt(Anchor);
        var a = Sheet.Bounds;
        var n = Sheet.Face.Normali;
        return Math.Abs((a.X1 - b.X1) * n.X + (a.Y1 - b.Y1) * n.Y + (a.Z1 - b.Z1) * n.Z) < .0001;
    }

    internal PaperRect Project(MountedPaper other)
    {
        var b = other.BoundsAt(Anchor);
        int Min(Vec3i axis) => (int)MathF.Round(16 * Math.Min(
            axis.X * b.X1 + axis.Y * b.Y1 + axis.Z * b.Z1,
            axis.X * b.X2 + axis.Y * b.Y2 + axis.Z * b.Z2));
        int x = Min(Sheet.Right), y = Min(Sheet.Down);
        int size = (int)MathF.Round(16 * Math.Max(b.XSize, b.YSize));
        return new(x, y, x + size, y + size);
    }

    internal (double X, double Y) Project(BlockSelection target)
    {
        var p = target.HitPosition.AddCopy(target.Position.X - Anchor.X, target.Position.Y - Anchor.Y, target.Position.Z - Anchor.Z);
        double Along(Vec3i axis) => 16 * (axis.X * p.X + axis.Y * p.Y + axis.Z * p.Z);
        return (Along(Sheet.Right), Along(Sheet.Down));
    }

    internal static MountedPaper? Owner(IBlockAccessor blocks, MountedPaper part)
        => (blocks.GetBlockEntity(part.Anchor) as BlockEntityMountedMap)?.Parts.FirstOrDefault(part.Same);

    internal static MountedPaper? Find(IBlockAccessor blocks, BlockSelection target)
    {
        if (blocks.GetBlockEntity(target.Position) is not BlockEntityMountedMap cell) return null;
        if (target.HitPosition is not { } hit) return null;
        bool Contains(MountedPaper candidate)
        {
            var b = candidate.BoundsAt(target.Position);
            const double eps = .0001;
            return hit.X >= b.X1 - eps && hit.X <= b.X2 + eps && hit.Y >= b.Y1 - eps && hit.Y <= b.Y2 + eps
                && hit.Z >= b.Z1 - eps && hit.Z <= b.Z2 + eps;
        }
        var part = cell.Parts.ElementAtOrDefault(target.SelectionBoxIndex);
        if (part == null || !Contains(part)) part = cell.Parts.FirstOrDefault(Contains);
        return part == null ? null : Owner(blocks, part);
    }

    // Also allow Ctrl-clicking the edge of an existing blank. The new sheet starts
    // outside that edge with no gap, even for 12-voxel paper sharing the same cell.
    internal sealed class Extension(BlockFacing forward) : BlockSelection
    {
        internal readonly BlockFacing Forward = forward;
    }

    internal BlockSelection Extend(BlockSelection target, int size)
    {
        var (x, y) = Project(target);
        var rect = Project(this);
        double left = x - rect.X, right = rect.Right - x, top = y - rect.Y, bottom = rect.Bottom - y;
        int u = rect.X, v = rect.Y;
        if (Math.Min(left, right) <= Math.Min(top, bottom)) u = left < right ? rect.X - size : rect.Right;
        else v = top < bottom ? rect.Y - size : rect.Bottom;
        var n = Sheet.Face.Normali;
        var b = Sheet.Bounds;
        double Axis(int normal, int r, int d, float min, float max)
            => normal == 0 ? (r * (u + .5) + d * (v + .5)) / 16 : normal + (normal > 0 ? min : max);
        var r = Sheet.Right;
        var d = Sheet.Down;
        var hit = new Vec3d(Axis(n.X,r.X,d.X,b.X1,b.X2), Axis(n.Y,r.Y,d.Y,b.Y1,b.Y2), Axis(n.Z,r.Z,d.Z,b.Z1,b.Z2));
        int dx = n.X == 0 ? (int)Math.Floor(hit.X) : 0;
        int dy = n.Y == 0 ? (int)Math.Floor(hit.Y) : 0;
        int dz = n.Z == 0 ? (int)Math.Floor(hit.Z) : 0;
        return new Extension(Sheet.Forward) { Position = Anchor.AddCopy(dx,dy,dz), Face = Sheet.Face,
            HitPosition = hit.Sub(dx,dy,dz), DidOffset = true };
    }

    internal bool CanEdit(IWorldAccessor world, IPlayer player)
        => Sheet.Cells(Anchor).All(cell => world.BlockAccessor.GetBlockEntity(cell) is BlockEntityMountedMap block
            && block.Parts.Any(Same) && world.Claims.TryAccess(player, cell, EnumBlockAccessFlags.BuildOrBreak));

    internal ItemStack? Item(IWorldAccessor world)
    {
        var data = Drawing ?? Print?.Source;
        var code = data == null ? new AssetLocation("vsscsmod", "blankmap-" + Material)
            : new AssetLocation("immersivemaps", "map-" + Material);
        if (world.GetItem(code) is not { } item) return null;
        var stack = new ItemStack(item);
        if (data != null) stack.Attributes = data.Clone();
        return stack;
    }

    internal void Save(ITreeAttribute tree, BlockPos pos)
    {
        tree.SetInt("dx", Anchor.X - pos.X);
        tree.SetInt("dy", Anchor.Y - pos.Y);
        tree.SetInt("dz", Anchor.Z - pos.Z);
        tree.SetString("id", Id);
        tree.SetString("material", Material);
        tree.SetInt("face", Sheet.Face.Index);
        tree.SetInt("forward", Sheet.Forward.Index);
        if (pos.Equals(Anchor))
        {
            if (Drawing != null) tree["drawing"] = Drawing;
            Print?.Save(tree);
        }
        var b = Sheet.Bounds;
        tree.SetFloat("x1", b.X1); tree.SetFloat("y1", b.Y1); tree.SetFloat("z1", b.Z1);
        tree.SetFloat("x2", b.X2); tree.SetFloat("y2", b.Y2); tree.SetFloat("z2", b.Z2);
    }

    internal static MountedPaper? Load(ITreeAttribute tree, BlockPos pos, string fallback)
    {
        int index = tree.GetInt("face", -1);
        if (index is < 0 or >= 6) return null;
        var face = BlockFacing.ALLFACES[index];
        var anchor = pos.AddCopy(tree.GetInt("dx"), tree.GetInt("dy"), tree.GetInt("dz"));
        var sheet = new MountedMap(face, new Cuboidf(tree.GetFloat("x1"), tree.GetFloat("y1"), tree.GetFloat("z1"),
            tree.GetFloat("x2"), tree.GetFloat("y2"), tree.GetFloat("z2")),
            face.IsHorizontal ? face.Opposite : BlockFacing.HORIZONTALS[tree.GetInt("forward") & 3]);
        return new MountedPaper(anchor, sheet, tree.GetString("material", fallback), tree.GetString("id", ""))
        { Drawing = tree.GetTreeAttribute("drawing"), Print = PaperPrint.Load(tree) };
    }
}
