using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationSimulation;

public sealed class PackLightingSystem : ModSystem
{
    // This name is sent in item packets and predates the move to vsscsmod.
    internal const string LampItemClass = "VsscpLampItem";

    internal static bool EnsureLampItem(ICoreAPI api)
    {
        try
        {
            var mapped = api.ClassRegistry.GetItemClass(LampItemClass);
            if (mapped == null)
            {
                api.RegisterItemClass(LampItemClass, typeof(FuelLampItem));
                mapped = api.ClassRegistry.GetItemClass(LampItemClass);
            }
            if (mapped == typeof(FuelLampItem)) return true;
            api.Logger.Error("[vsscsmod] {0} expected {1} to map to FuelLampItem, found {2}. Check duplicate mods and restart completely.",
                api.Side, LampItemClass, mapped?.AssemblyQualifiedName ?? "<unregistered>");
        }
        catch (Exception ex)
        {
            api.Logger.Error("[vsscsmod] {0} failed to register {1}. Check duplicate mods and restart completely. {2}", api.Side, LampItemClass, ex);
        }
        return false;
    }

    private readonly Dictionary<int, byte[]> oldLights = new();
    private ICoreServerAPI? server;
    private Harmony? harmony;
    public sealed class Hours
    {
        public double BeeswaxBurnHours { get; set; } = 432;
        public double TallowBurnHours { get; set; } = 216;
    }
    internal Hours FuelHours { get; private set; } = new();

    public override void Start(ICoreAPI api)
    {
        EnsureLampItem(api);
        api.RegisterBlockClass("VsscpWoodLamp", typeof(FuelWoodLamp));
        api.RegisterBlockClass("VsscpOilLamp", typeof(FuelOilLamp));
        api.RegisterBlockEntityClass("VsscpLamp", typeof(PlacedFuelLamp));
        api.RegisterBlockEntityBehaviorClass("VsscpStoredLamp", typeof(StoredLampLight));
        if (!api.ModLoader.IsModEnabled("candela")) return;
        if (api.Side == EnumAppSide.Server)
        {
            FuelHours = api.LoadModConfig<Hours>("candela.json") ?? new();
            if (!double.IsFinite(FuelHours.BeeswaxBurnHours) || FuelHours.BeeswaxBurnHours <= 0) FuelHours.BeeswaxBurnHours = 432;
            if (!double.IsFinite(FuelHours.TallowBurnHours) || FuelHours.TallowBurnHours <= 0) FuelHours.TallowBurnHours = 216;
        }
        harmony = new Harmony("vsscsmod.lampfuel." + api.Side);
        // In singleplayer both sides share the same methods. The ship hook is installed once.
        if (api.Side == EnumAppSide.Server && api.ModLoader.IsModEnabled("shipwright") &&
            AccessTools.TypeByName("shipwright.CollectibleBehaviorInteractibleAttachment") is Type ship)
            harmony.Patch(AccessTools.Method(ship, "OnInteract"), prefix: Hook(nameof(BeforeSwitch)), postfix: Hook(nameof(AfterSwitch)));
        // Candela handles placed flames. Its fallback for a carried candle block is its constant block light.
        if (api.Side == EnumAppSide.Server && AccessTools.TypeByName("candela.BlockCandelaCandles") is Type candle)
            harmony.Patch(AccessTools.DeclaredMethod(candle, "GetLightHsv"), prefix: Hook(nameof(CandleLight)));
        if (api.Side == EnumAppSide.Client)
        {
            if (AccessTools.TypeByName("candela.BlockCandelaCandles") is Type clientCandle)
                harmony.Patch(AccessTools.DeclaredMethod(clientCandle, "GetLightHsv"), prefix: Hook(nameof(CandleLight)));
            harmony.Patch(AccessTools.Method(typeof(EntityBehaviorContainer), "OnTesselation"), postfix: Hook(nameof(GearChanged)));
            harmony.Patch(AccessTools.Method(typeof(EntityBehaviorContainer), "OnGameTick"), postfix: Hook(nameof(GearTick)));
        }
    }

    private static HarmonyMethod Hook(string name) => new(typeof(PackLightingSystem), name);

    private static bool CandleLight(Block __instance, BlockPos? pos, ref byte[] __result)
    {
        if (pos != null || __instance.Code.Domain != "candela") return true;
        __result = LampFuel.Dark;
        return false;
    }

    private static void BeforeSwitch(ItemSlot bagSlot, out ItemStack? __state) => __state = bagSlot.Itemstack;
    private static void AfterSwitch(ItemSlot bagSlot, ItemStack? __state, Action onRequireSave)
    {
        if (__state?.Collectible is not FuelLampItem || ReferenceEquals(__state, bagSlot.Itemstack) || bagSlot.Itemstack?.Collectible is not FuelLampItem) return;
        double until = LampFuel.Until(__state);
        if (until <= 0) return;
        LampFuel.Stamp(bagSlot.Itemstack, until);
        bagSlot.MarkDirty();
        onRequireSave?.Invoke();
    }

    private sealed class GearExpiry { public double Next; }
    private static readonly ConditionalWeakTable<EntityBehaviorContainer, GearExpiry> Expiries = new();
    private static void GearChanged(EntityBehaviorContainer __instance)
    {
        if (__instance.entity.World.Side != EnumAppSide.Client || __instance.Inventory == null) return;
        bool managed = false;
        double now = __instance.entity.World.Calendar.TotalHours;
        double next = double.PositiveInfinity;
        byte[] brightest = LampFuel.Dark;
        foreach (var slot in __instance.Inventory)
        {
            if (slot.Empty) continue;
            var stack = slot.Itemstack;
            if (LampFuel.IsLamp(stack.Collectible))
            {
                managed = true;
                double until = LampFuel.Until(stack);
                if (until > now) next = Math.Min(next, until);
            }
            var light = stack.Collectible.GetLightHsv(__instance.entity.World.BlockAccessor, null, stack);
            if (light != null && light[2] > brightest[2]) brightest = light;
        }
        Expiries.Remove(__instance);
        if (!managed) return;
        __instance.entity.LightHsv = brightest;
        if (double.IsFinite(next)) Expiries.GetOrCreateValue(__instance).Next = next;
    }
    private static void GearTick(EntityBehaviorContainer __instance)
    {
        if (Expiries.TryGetValue(__instance, out var expiry) && __instance.entity.World.Calendar.TotalHours >= expiry.Next)
            GearChanged(__instance);
    }

    public override void AssetsFinalize(ICoreAPI api)
    {
        foreach (var obj in api.World.Collectibles)
        {
            if (obj?.Code == null) continue;
            if (obj is IFuelLamp && obj.Attributes?[LampFuel.ColorKey].AsArray<byte>() is { Length: 3 } synced)
            {
                LampFuel.LampColors.GetValue(obj, _ => synced);
                obj.LightHsv = LampFuel.Dark;
                continue;
            }
            if (obj.LightHsv[2] == 0) continue;
            byte[] old = obj.LightHsv;
            string domain = obj.Code.Domain, code = obj.Code.Path;
            bool glass = domain == "bricklayers" && (code.StartsWith("glassluminous-") || code.StartsWith("glassbatchluminous-"));
            bool passive = domain is "primitivesurvival" or "chiseltools" or "butchering" or "em";
            bool active = obj is IFuelLamp || code.StartsWith("chiseledfirepit");
            if (!glass && (!passive || active || old[2] <= 3) && obj is not IFuelLamp) continue;
            if (obj is Block block) oldLights[block.Id] = old;
            if (obj is IFuelLamp)
            {
                obj.Attributes ??= new JsonObject(new JObject());
                obj.Attributes.Token![LampFuel.ColorKey] = new JArray(old.Select(b => (int)b));
                LampFuel.LampColors.GetValue(obj, _ => old);
                obj.LightHsv = LampFuel.Dark;
                continue;
            }
            obj.LightHsv = new byte[] {old[0], old[1], glass ? (byte)0 : (byte)3};
        }
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        server = api;
        api.Event.ChunkColumnLoaded += MigrateColumn;
    }

    private void MigrateColumn(Vec2i column, IWorldChunk[] chunks)
    {
        // The load event fires before these chunks enter the world block accessor.
        server!.Event.EnqueueMainThreadTask(() => RelightColumn(column, chunks), "vsscsmod-relight");
    }

    private void RelightColumn(Vec2i column, IWorldChunk[] chunks)
    {
        if (server == null) return;
        var world = server.World;
        int size = GlobalConstants.ChunkSize;
        for (int cy = 0; cy < chunks.Length; cy++)
        {
            var chunk = chunks[cy];
            if (chunk == null || chunk.LightPositions.Count == 0 || chunk.GetModdata("vsscpmod:lampMigration1") != null) continue;
            int dimension = chunk.BlockEntities.Values.FirstOrDefault()?.Pos.dimension ?? 0;
            var origin = new BlockPos(column.X * size, cy * size, column.Y * size, dimension);
            if (!ReferenceEquals(world.BlockAccessor.GetChunkAtBlockPos(origin), chunk)) continue;
            bool migrated = false;
            foreach (int index in chunk.LightPositions.ToArray())
            {
                var pos = new BlockPos(column.X * size + index % size, cy * size + index / (size * size), column.Y * size + index / size % size, dimension);
                var block = world.BlockAccessor.GetBlock(pos);
                var be = world.BlockAccessor.GetBlockEntity(pos);
                if (!oldLights.TryGetValue(block.Id, out var old))
                {
                    if (be is BlockEntityMicroBlock micro && micro.BlockIds?.Any(oldLights.ContainsKey) == true ||
                        be is BlockEntityGroundStorage pile && pile.Inventory.Any(s => !s.Empty && (LampFuel.IsLamp(s.Itemstack.Collectible) ||
                        s.Itemstack.Collectible.Code.Domain == "bricklayers" && s.Itemstack.Collectible.Code.Path.Contains("luminous"))))
                        old = new byte[] { 0, 0, 31 };
                    else continue;
                }
                if (block is IFuelLamp && be == null) world.BlockAccessor.SpawnBlockEntity("VsscpLamp", pos);
                migrated = true;
                world.BlockAccessor.RemoveBlockLight(old, pos);
                world.BlockAccessor.ExchangeBlock(block.Id, pos);
            }
            if (!migrated) continue;
            chunk.SetModdata("vsscpmod:lampMigration1", new byte[] { 1 });
            chunk.MarkModified();
        }
    }
    public override void Dispose()
    {
        if (server != null) server.Event.ChunkColumnLoaded -= MigrateColumn;
        harmony?.UnpatchAll(harmony.Id);
        base.Dispose();
    }
}

public sealed class StoredLampLight : BlockEntityBehavior
{
    public StoredLampLight(BlockEntity owner) : base(owner) { }
    private BlockEntityGroundStorage? pile;
    private byte[] previous = LampFuel.Dark;
    private long listener;
    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);
        if (api.Side != EnumAppSide.Server || Blockentity is not BlockEntityGroundStorage storage) return;
        pile = storage;
        pile.Inventory.SlotModified += Changed;
        // A calendar deadline may have passed while this chunk was unloaded.
        Blockentity.RegisterDelayedCallback(_ =>
        {
            if (pile.Inventory.Any(s => s.Itemstack != null && LampFuel.IsLamp(s.Itemstack.Collectible)
                && LampFuel.Until(s.Itemstack) > 0 && LampFuel.Until(s.Itemstack) <= api.World.Calendar.TotalHours))
            {
                api.World.BlockAccessor.RemoveBlockLight(new byte[] { 0, 0, 31 }, Blockentity.Pos);
                api.World.BlockAccessor.ExchangeBlock(Blockentity.Block.Id, Blockentity.Pos);
            }
            Changed(0);
        }, 1);
    }
    private void Changed(int slot)
    {
        if (pile == null) return;
        bool wasBurning = listener != 0;
        bool burning = pile.Inventory.Any(s => !s.Empty && LampFuel.IsLamp(s.Itemstack.Collectible) &&
            LampFuel.Until(s.Itemstack) > Api.World.Calendar.TotalHours);
        if (burning && listener == 0) listener = Blockentity.RegisterGameTickListener(_ => Changed(0), 2000);
        if (!burning && listener != 0)
        {
            Blockentity.UnregisterGameTickListener(listener);
            listener = 0;
        }
        if (!burning && !wasBurning) { previous = LampFuel.Dark; return; }
        var light = pile.GetLightHsv() ?? LampFuel.Dark;
        if (previous[2] > 0 && !previous.SequenceEqual(light))
        {
            Api.World.BlockAccessor.RemoveBlockLight(previous, Blockentity.Pos);
            Api.World.BlockAccessor.ExchangeBlock(Blockentity.Block.Id, Blockentity.Pos);
        }
        previous = light;
    }
    public override void OnBlockRemoved() { if (pile != null) pile.Inventory.SlotModified -= Changed; base.OnBlockRemoved(); }
    public override void OnBlockUnloaded() { if (pile != null) pile.Inventory.SlotModified -= Changed; base.OnBlockUnloaded(); }
}
