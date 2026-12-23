using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using SeraphCivilizationSimulation;

internal static class LegacyMapRetirementChecks
{
    public static void Run(Action<bool, string> check)
    {
        bool full = false, threadAvailable = true;
        var returned = new List<ItemStack>();
        var dropped = new List<ItemStack>();
        var thread = new Item { ItemId = 1, Code = new AssetLocation("game:flaxtwine"), MaxStackSize = 64 };
        var map = new Item { ItemId = 2, Code = new AssetLocation("immersivemaps:map-papyrus"), MaxStackSize = 1 };
        var needle = new Item { ItemId = 3, Code = new AssetLocation("butchering:needle-bone"), MaxStackSize = 1 };
        var entity = new EntityPlayer();
        var manager = Proxy.Make<IPlayerInventoryManager>((m, a) =>
        {
            if (m.Name == "TryGiveItemstack" && !full)
            { var stack = (ItemStack)a![0]!; returned.Add(stack.Clone()); stack.StackSize = 0; return true; }
            return null;
        });
        var player = Proxy.Make<IPlayer>((m, a) => m.Name switch
        { "get_PlayerUID" => "test", "get_Entity" => entity, "get_InventoryManager" => manager, _ => null });
        var world = Proxy.Make<IWorldAccessor>((m, a) =>
        {
            if (m.Name == "SpawnItemEntity") dropped.Add(((ItemStack)a![0]!).Clone());
            return m.Name switch
            { "GetItem" => a?[0] is int id ? id == 2 ? map : id == 3 ? needle : thread
                : threadAvailable ? thread : null, "PlayerByUid" => player, _ => null };
        });
        var registry = Proxy.Make<IClassRegistryAPI>((m, a) => m.Name == "CreateInvNetworkUtil" ? Proxy.Make<IInventoryNetworkUtil>((m, a) => null) : null);
        var api = Proxy.Make<ICoreAPI>((m, a) => m.Name switch
        { "get_Side" => EnumAppSide.Server, "get_World" => world, "get_ClassRegistry" => registry, _ => null });
        CivilizationMapInventory Load()
        {
            var inv = new CivilizationMapInventory("vscncsmap-test", api);
            inv[0].Itemstack = new ItemStack(map); inv[1].Itemstack = new ItemStack(map);
            inv[CivilizationMapInventory.NeedleSlot].Itemstack = new ItemStack(needle);
            inv[CivilizationMapInventory.ThreadSlot].Itemstack = new ItemStack(thread, 31);
            var saved = new TreeAttribute(); inv.ToTreeAttributes(saved);
            saved.SetString("vscncsStitchLedger", "[{\"A\":0,\"B\":1,\"SheetA\":\"a\",\"SheetB\":\"b\"}]");
            var loaded = new CivilizationMapInventory("vscncsmap-test", api); loaded.FromTreeAttributes(saved);
            return loaded;
        }
        foreach (bool overflow in new[] { false, true })
        {
            returned.Clear(); dropped.Clear(); full = overflow;
            var inv = Load(); inv.Retire(player);
            var all = returned.Concat(dropped).ToArray();
            check(all.Where(s => s.Item == thread).Sum(s => s.StackSize) == 32, "Retirement must refund sewn thread and remaining thread exactly once.");
            check(all.Count(s => s.Item == map) == 2 && all.Count(s => s.Item == needle) == 1 && inv.Empty && inv.StitchCount == 0,
                "Legacy retirement must return every saved map and tool, including full-inventory drops.");
            int count = all.Length; inv.Retire(player);
            check(returned.Count + dropped.Count == count, "Repeated login/disconnect retirement must not duplicate items.");
            check(!inv[0].CanHold(new DummySlot(new ItemStack(map))), "Retired inventories must reject new map deposits.");
        }
        returned.Clear(); dropped.Clear(); full = false; threadAvailable = false;
        var debt = Load(); debt.Retire(player); threadAvailable = true; debt.Retire(player);
        check(returned.Where(s => s.Item == thread).Sum(s => s.StackSize) == 32, "Unavailable refund items must preserve debt for a later retry.");

        var originals = new TreeAttribute();
        originals.SetInt("version", 1);
        originals.SetInt("count", 2);
        foreach (var name in new[] { "0", "1" })
        {
            var sheet = new ItemStack(map);
            sheet.Attributes.SetString("mapName", name);
            originals.SetItemstack(name, sheet);
        }
        var stitched = new ItemStack(map);
        stitched.Attributes["vscncsAtlas"] = originals;
        stitched.Attributes.SetBytes("waypoints", [1, 2, 3]);
        foreach (bool overflow in new[] { false, true })
        {
            returned.Clear(); dropped.Clear(); full = overflow;
            var slot = new DummySlot(new ItemStack(stitched.ToBytes()));
            slot.Itemstack!.ResolveBlockOrItem(world);
            slot.Itemstack.Attributes.SetString("mapLockedBy", "test");
            LegacyMapBundle.Recover(slot, player, world);
            check(!slot.Empty && returned.Count + dropped.Count == 0, "A locked bundle must remain intact.");
            slot.Itemstack.Attributes.RemoveAttribute("mapLockedBy");
            LegacyMapBundle.Recover(slot, player, world);
            LegacyMapBundle.Recover(slot, player, world);
            var recovered = overflow ? dropped : returned;
            check(slot.Empty && returned.Count + dropped.Count == 2
                && recovered.Select(s => s.Attributes.GetString("mapName")).SequenceEqual(["0", "1"])
                && recovered.All(s => !LegacyMapBundle.IsStitched(s) && s.Attributes.GetBytes("waypoints").SequenceEqual(new byte[] { 1, 2, 3 })),
                "Both original sheets must retain their names and current pins, exactly once, including overflow drops.");
        }

        dropped.Clear();
        var placed = new LegacyMapBundle { Block = new Block { Code = new("vsscsmod:groundmaps") } };
        var tree = new TreeAttribute();
        tree["sheets"] = originals;
        placed.FromTreeAttributes(tree, world);
        placed.Initialize(api);
        var savedGroup = new TreeAttribute();
        placed.ToTreeAttributes(savedGroup);
        placed.OnBlockUnloaded();
        check(dropped.Count == 0, "Unloading a chunk must preserve the bundle.");
        var loadedGroup = new LegacyMapBundle { Block = placed.Block };
        loadedGroup.FromTreeAttributes(savedGroup, world);
        loadedGroup.Initialize(api);
        loadedGroup.OnBlockRemoved();
        loadedGroup.OnBlockRemoved();
        check(dropped.Count == 2, "Breaking a saved group must release the stored sheets only once.");
    }
}
