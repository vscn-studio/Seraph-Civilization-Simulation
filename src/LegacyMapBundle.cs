using System.Globalization;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace SeraphCivilizationSimulation;

// Existing saves only. A placed group keeps its original stacks until the block breaks.
public sealed class LegacyMapBundle : BlockEntity
{
    private const string StitchedKey = "vscncsAtlas";
    private ITreeAttribute? sheets;

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
    {
        base.FromTreeAttributes(tree, worldAccessForResolve);
        sheets = tree.GetTreeAttribute("sheets");
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        if (sheets != null) tree["sheets"] = sheets;
    }

    public override void OnBlockRemoved()
    {
        if (Api?.Side == EnumAppSide.Server && sheets != null)
        {
            var stored = sheets;
            sheets = null;
            foreach (var stack in Read(stored, Api.World))
                Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(.5, .1, .5));
        }
        base.OnBlockRemoved();
    }

    internal static bool IsStitched(ItemStack stack)
        => stack.Attributes.GetTreeAttribute(StitchedKey)?.GetInt("version") == 1;

    private static IEnumerable<ItemStack> Read(ITreeAttribute stored, IWorldAccessor world)
    {
        int count = stored.GetInt("count");
        if (stored.GetInt("version") != 1 || count is < 1 or > 256) yield break;
        for (int i = 0; i < count; i++)
        {
            var sheet = stored.GetItemstack(i.ToString(CultureInfo.InvariantCulture));
            if (sheet != null && sheet.ResolveBlockOrItem(world) && RecordedPaperMap.IsPaperMap(sheet))
                yield return sheet;
        }
    }

    internal static void Recover(ItemSlot slot, IPlayer player, IWorldAccessor world)
    {
        if (slot.Itemstack is not { } stack || ImmersiveMapCompatibility.Locked(stack)
            || stack.Attributes.GetTreeAttribute(StitchedKey) is not { } stored) return;
        var originals = Read(stored, world).ToArray();
        if (originals.Length < 2 || originals.Length != stored.GetInt("count") || originals.Any(IsStitched)) return;

        // Keep subsequent marker edits and deletions, including the native pin flags.
        var markers = stack.Attributes.GetBytes("waypoints");
        slot.TakeOut(1);
        slot.MarkDirty();
        foreach (var sheet in originals)
        {
            if (markers == null) sheet.Attributes.RemoveAttribute("waypoints");
            else sheet.Attributes.SetBytes("waypoints", markers.ToArray());
            if (!player.InventoryManager.TryGiveItemstack(sheet, true) && sheet.StackSize > 0)
                world.SpawnItemEntity(sheet, player.Entity.Pos.XYZ);
        }
    }
}
