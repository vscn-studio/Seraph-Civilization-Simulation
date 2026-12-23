using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace SeraphCivilizationSimulation;

// Blank paper has no native map behavior until a successful first stroke.
public sealed class ItemBlankMap : Item
{
    internal static bool HasPencil(ItemSlot? slot)
        => slot?.Itemstack?.Collectible.Code is { Domain: "immersivemaps", Path: "charcoal-pencil" };

    internal static void DrawFirstMap(ItemSlot slot, EntityAgent artist, ItemStack map)
    {
        if (artist.World.Side != EnumAppSide.Server || !HasPencil(artist.LeftHandItemSlot)
            || ImmersiveMapCompatibility.Locked(map) || !ImmersiveMapCompatibility.MapType.IsInstanceOfType(map.Item)) return;

        // The native stroke sets the center, plays the drawing sound and wears the pencil once.
        ImmersiveMapCompatibility.Call(map.Item, "DrawStroke", map, artist);
        if (!map.Attributes.HasAttribute("mapPositionX") || !map.Attributes.HasAttribute("mapRotation")) return;
        // A held click can continue on the replacement item before the button is released.
        map.TempAttributes.SetInt("immersivemaps-strokes", 1);
        slot.Itemstack = map;
        slot.MarkDirty();
    }

    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel,
        EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
    {
        handling = EnumHandHandling.PreventDefault;
        if (!firstEvent || !byEntity.Alive || byEntity.World.Side != EnumAppSide.Server
            || slot.Itemstack is not { StackSize: 1 } blank || blank.Item != this) return;
        var world = byEntity.World;
        string material = LastCodePart();
        if (byEntity.Controls.CtrlKey)
        {
            Attach(slot, byEntity, blockSel);
            return;
        }
        if (HasPencil(byEntity.LeftHandItemSlot))
        {
            if (world.GetItem(new AssetLocation("immersivemaps", "map-" + material)) is { } native)
                DrawFirstMap(slot, byEntity, new ItemStack(native));
            return;
        }

        if (byEntity is EntityPlayer { Player: IServerPlayer user })
            user.SendIngameError("blankmap", Lang.GetL(user.LanguageCode, "vsscsmod:ui.blank-map-help"));
    }

    internal static void Attach(ItemSlot slot, EntityAgent byEntity, BlockSelection? blockSel)
    {
        if (byEntity is not EntityPlayer { Alive: true, Player: IServerPlayer player } || !byEntity.Controls.CtrlKey
            || byEntity.World.Side != EnumAppSide.Server || slot.Itemstack is not { StackSize: 1 } paper) return;
        var world = byEntity.World;
        string material = paper.Item.LastCodePart();
        if (blockSel?.Position == null || blockSel.Face == null || blockSel.HitPosition == null)
        {
            player.SendIngameError("blankmap", Lang.GetL(player.LanguageCode, "vsscsmod:ui.blank-map-help"));
            return;
        }
        var placement = blockSel.Clone();
        if (paper.Item is ItemBlankMap && MountedPaper.Find(world.BlockAccessor, blockSel) is { Drawing: null } neighbor)
            placement = neighbor.Extend(blockSel, material == "papyrus" ? 12 : 16);
        else if (!placement.DidOffset) placement.Position.Add(placement.Face);
        placement.DidOffset = true;
        string failure = "";
        if (world.GetBlock(new AssetLocation("vsscsmod", "mountedmap-" + material)) is not BlockMountedMap block
            || !block.TryPlaceBlock(world, player, paper, placement, ref failure))
        {
            player.SendIngameError("blankmap-place", Lang.GetL(player.LanguageCode, "vsscsmod:ui.blank-map-place-failed"));
            return;
        }
        if (player.WorldData.CurrentGameMode != EnumGameMode.Creative)
        {
            slot.TakeOut(1);
            slot.MarkDirty();
        }
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
        dsc.AppendLine(Lang.Get("vsscsmod:ui.blank-map-help"));
    }
}
