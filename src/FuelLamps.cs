using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeraphCivilizationSimulation;

internal interface IFuelLamp { }

internal static class LampFuel
{
    // Existing worlds and lamp stacks use the keys shipped in the original compatibility package.
    internal const string ColorKey = "vsscpmod:lampColor";
    internal const string Key = "vsscpmod:fuelUntil";
    internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CollectibleObject, byte[]> LampColors = new();
    internal static readonly byte[] Dark = new byte[3];

    internal static bool IsLamp(CollectibleObject obj) => obj is IFuelLamp &&
        (obj.Code.FirstCodePart() != "boatdeco" || obj.Variant["type"] is "full" or "lanterns");

    internal static double Until(ItemStack? stack) => stack?.Attributes.GetDouble(Key) ?? 0;

    internal static byte[] Light(CollectibleObject obj, ICoreAPI api, IBlockAccessor blocks, BlockPos? pos, ItemStack? stack)
    {
        if (!IsLamp(obj)) return obj.LightHsv;
        if (obj.Variant["state"] == "off") return Dark;
        double until = stack != null ? Until(stack) : pos == null ? 0 : (blocks.GetBlockEntity(pos) as PlacedFuelLamp)?.Until ?? 0;
        if (until <= 0 || api?.World.Calendar == null || until <= api.World.Calendar.TotalHours) return Dark;
        return LampColors.TryGetValue(obj, out var color) ? color : obj.Attributes?[ColorKey].AsArray<byte>() ?? (byte[])obj.LightHsv;
    }

    internal static void Stamp(ItemStack? stack, double until)
    {
        if (stack != null && IsLamp(stack.Collectible) && until > 0) stack.Attributes.SetDouble(Key, until);
    }

    internal static bool TryRefuel(ItemSlot slot, EntityAgent entity, bool first, ref EnumHandHandling handling)
    {
        if (!first || !entity.Controls.Sneak || entity is not EntityPlayer player || slot.Itemstack == null || !IsLamp(slot.Itemstack.Collectible)) return false;
        var hotbar = player.Player.InventoryManager.GetHotbarInventory();
        var fuel = hotbar?.FirstOrDefault(s => s.Itemstack != null && s.Itemstack.Collectible.Code.ToString() is "game:candle" or "candela:candle-tallow" or "game:fat-rendered");
        if (fuel == null) return false;
        handling = EnumHandHandling.PreventDefault;
        if (entity.World.Side != EnumAppSide.Server) return true;
        if (slot.StackSize != 1 || Until(slot.Itemstack) > entity.World.Calendar.TotalHours)
        {
            (player.Player as Vintagestory.API.Server.IServerPlayer)?.SendIngameError("lampfuel", Lang.Get("vsscsmod:lamp-one-empty"));
            return true;
        }
        var settings = entity.Api.ModLoader.GetModSystem<PackLightingSystem>()!.FuelHours;
        double hours = fuel.Itemstack!.Collectible.Code.ToString() == "game:candle" ? settings.BeeswaxBurnHours : settings.TallowBurnHours;
        fuel.TakeOut(1);
        fuel.MarkDirty();
        slot.Itemstack.Attributes.SetDouble(Key, entity.World.Calendar.TotalHours + hours);
        slot.MarkDirty();
        return true;
    }

    internal static void Info(ItemSlot slot, StringBuilder text, IWorldAccessor world)
    {
        if (slot.Itemstack == null || !IsLamp(slot.Itemstack.Collectible)) return;
        double left = Math.Max(0, Until(slot.Itemstack) - world.Calendar.TotalHours);
        text.AppendLine(Lang.Get("vsscsmod:lamp-fuel", Math.Ceiling(left)));
    }
}

public sealed class FuelLampItem : Item, IFuelLamp
{
    public override byte[] GetLightHsv(IBlockAccessor ba, BlockPos pos, ItemStack stack = null!) => LampFuel.Light(this, api, ba, pos, stack);
    public override void GetHeldItemInfo(ItemSlot slot, StringBuilder text, IWorldAccessor world, bool debug)
    { base.GetHeldItemInfo(slot, text, world, debug); LampFuel.Info(slot, text, world); }
    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent entity, BlockSelection block, EntitySelection target, bool first, ref EnumHandHandling handling)
    { if (block != null || target != null || !LampFuel.TryRefuel(slot, entity, first, ref handling)) base.OnHeldInteractStart(slot, entity, block, target, first, ref handling); }
}

public sealed class FuelWoodLamp : Block, IFuelLamp
{
    public override byte[] GetLightHsv(IBlockAccessor ba, BlockPos pos, ItemStack stack = null!) => LampFuel.Light(this, api, ba, pos, stack);
    public override void GetHeldItemInfo(ItemSlot slot, StringBuilder text, IWorldAccessor world, bool debug)
    { base.GetHeldItemInfo(slot, text, world, debug); LampFuel.Info(slot, text, world); }
    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent entity, BlockSelection block, EntitySelection target, bool first, ref EnumHandHandling handling)
    { if (block != null || target != null || !LampFuel.TryRefuel(slot, entity, first, ref handling)) base.OnHeldInteractStart(slot, entity, block, target, first, ref handling); }
    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos)
    {
        var stack = base.OnPickBlock(world, pos);
        LampFuel.Stamp(stack, (world.BlockAccessor.GetBlockEntity(pos) as PlacedFuelLamp)?.Until ?? 0);
        return stack;
    }
    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer player, float multiplier = 1)
    {
        var stacks = base.GetDrops(world, pos, player, multiplier);
        foreach (var stack in stacks ?? []) LampFuel.Stamp(stack, (world.BlockAccessor.GetBlockEntity(pos) as PlacedFuelLamp)?.Until ?? 0);
        return stacks!;
    }
}

public sealed class FuelOilLamp : BlockOilLamp, IFuelLamp, IGroundStoredParticleEmitter
{
    bool IGroundStoredParticleEmitter.ShouldSpawnGSParticles(IWorldAccessor world, ItemStack stack) =>
        LampFuel.Until(stack) > world.Calendar.TotalHours;

    public override void OnAsyncClientParticleTick(IAsyncParticleManager manager, BlockPos pos, float wind, float seconds)
    {
        if (GetLightHsv(manager.BlockAccess, pos)[2] > 0) base.OnAsyncClientParticleTick(manager, pos, wind, seconds);
    }
    public override byte[] GetLightHsv(IBlockAccessor ba, BlockPos pos, ItemStack stack = null!) => LampFuel.Light(this, api, ba, pos, stack);
    public override void GetHeldItemInfo(ItemSlot slot, StringBuilder text, IWorldAccessor world, bool debug)
    { base.GetHeldItemInfo(slot, text, world, debug); LampFuel.Info(slot, text, world); }
    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent entity, BlockSelection block, EntitySelection target, bool first, ref EnumHandHandling handling)
    { if (block != null || target != null || !LampFuel.TryRefuel(slot, entity, first, ref handling)) base.OnHeldInteractStart(slot, entity, block, target, first, ref handling); }
    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos)
    {
        var stack = base.OnPickBlock(world, pos);
        LampFuel.Stamp(stack, (world.BlockAccessor.GetBlockEntity(pos) as PlacedFuelLamp)?.Until ?? 0);
        return stack;
    }
    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer player, float multiplier = 1)
    {
        var stacks = base.GetDrops(world, pos, player, multiplier);
        foreach (var stack in stacks) LampFuel.Stamp(stack, (world.BlockAccessor.GetBlockEntity(pos) as PlacedFuelLamp)?.Until ?? 0);
        return stacks;
    }
}

public sealed class PlacedFuelLamp : BlockEntity
{
    internal double Until { get; private set; }
    public override void OnBlockPlaced(ItemStack stack = null!)
    {
        base.OnBlockPlaced(stack);
        Until = LampFuel.Until(stack);
        MarkDirty();
        if (Api != null && Until > 0) RegisterDelayedCallback(_ => RefreshLight(), 1);
    }
    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);
        if (api.Side == EnumAppSide.Server) RegisterGameTickListener(_ =>
        {
            if (Until > 0 && Until <= api.World.Calendar.TotalHours)
            {
                Until = 0;
                RefreshLight();
                MarkDirty();
            }
        }, 2000);
    }
    private void RefreshLight()
    {
        var ba = Api.World.BlockAccessor;
        if (ba.GetBlockEntity(Pos) != this) return;
        if (LampFuel.LampColors.TryGetValue(Block, out var color)) ba.RemoveBlockLight(color, Pos);
        ba.ExchangeBlock(Block.Id, Pos);
    }
    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    { base.FromTreeAttributes(tree, world); Until = tree.GetDouble(LampFuel.Key); }
    public override void ToTreeAttributes(ITreeAttribute tree)
    { base.ToTreeAttributes(tree); tree.SetDouble(LampFuel.Key, Until); }
}
