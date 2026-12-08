using System.Runtime.CompilerServices;
using SeraphCivilizationSimulation;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.Config;
using Vintagestory.Server;

static class LampFuelChecks
{
    private sealed class TestSlot(InventoryBase inventory) : ItemSlot(inventory)
    {
        public override void MarkDirty() { }
    }

    private sealed class Player : ServerPlayer, IServerPlayer
    {
        private Player() : base(null!, null!) { }
        public new IPlayerInventoryManager InventoryManager { get; set; } = null!;
        public new void SendIngameError(string code, string message = null!, params object[] args) { }
    }

    public static void Run()
    {
        Lang.AvailableLanguages["en"] = Proxy.Make<ITranslationService>((m, args) => m.Name switch {
            "HasTranslation" => true, "Get" => args![0], _ => null });
        Lang.ChangeLanguage("en");
        var actor = new EntityPlayer();
        var inv = new InventoryGeneric(3, "hotbar", "test", null, (_, owner) => new TestSlot(owner));
        var player = (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player));
        player.InventoryManager = Proxy.Make<IPlayerInventoryManager>((m, _) => m.Name == "GetHotbarInventory" ? inv : null);
        double now = 100;
        var calendar = Proxy.Make<IGameCalendar>((m, _) => m.Name == "get_TotalHours" ? now : null);
        var world = Proxy.Make<IWorldAccessor>((m, _) => m.Name switch {
            "get_Calendar" => calendar, "get_Side" => EnumAppSide.Server, "PlayerByUid" => player, _ => null });
        var system = new PackLightingSystem();
        var mods = Proxy.Make<IModLoader>((m, _) => m.Name == "GetModSystem" ? system : null);
        actor.World = world;
        actor.Api = Proxy.Make<ICoreAPI>((m, _) => m.Name == "get_ModLoader" ? mods : null);
        actor.Controls.Sneak = true;
        var lamp = new FuelLampItem { Code = new("shipwright:shiplantern-copper-lit") };
        inv[0].Itemstack = new ItemStack(lamp);
        inv[1].Itemstack = new ItemStack(new Item { Code = new("game:candle") }, 2);
        void Use()
        {
            var handling = EnumHandHandling.NotHandled;
            lamp.OnHeldInteractStart(inv[0], actor, null!, null!, true, ref handling);
            if (handling != EnumHandHandling.PreventDefault) throw new Exception("Refuelling action was not handled");
        }
        Use();
        if (inv[1].StackSize != 1 || inv[0].Itemstack!.Attributes.GetDouble("vsscpmod:fuelUntil") != 532)
            throw new Exception("Expected one paid beeswax charge");
        Use();
        if (inv[1].StackSize != 1) throw new Exception("Repeat interaction consumed extra fuel");
        now = 540;
        inv[0].Itemstack!.StackSize = 2;
        Use();
        if (inv[1].StackSize != 1) throw new Exception("A single charge fuelled a stack");
        inv[0].Itemstack!.StackSize = 1;
        inv[1].Itemstack = new ItemStack(new Item { Code = new("game:fat-rendered") });
        Use();
        if (!inv[1].Empty || inv[0].Itemstack!.Attributes.GetDouble("vsscpmod:fuelUntil") != 756)
            throw new Exception("Expired lamp did not accept one tallow charge");
        Console.WriteLine("Lamp refuelling, duplicate use, stacked lamps and expiry checks passed.");
    }
}
