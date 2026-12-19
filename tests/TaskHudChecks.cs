using HarmonyLib;
using Newtonsoft.Json;
using ProtoBuf;
using SeraphCivilizationSimulation;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

internal static class TaskHudChecks
{
    private sealed class Soil : BlockEntityFarmland
    {
        public override void OnCropBlockBroken() { }
    }

    private sealed class TestBreak(Block block) : BlockBehavior(block)
    {
        public bool Protected;
        public override void OnBlockBroken(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier, ref EnumHandling handling)
        {
            handling = EnumHandling.PreventSubsequent;
            if (!Protected) world.BlockAccessor.SetBlock(0, pos);
        }
    }

    public static void Run(Action<bool,string> check)
    {
        var system = new VscnCivilizationModSystem();
        var type = system.GetType();
        object? Field(string name) => AccessTools.Field(type, name).GetValue(system);
        void Set(string name, object? value) => AccessTools.Field(type, name).SetValue(system, value);
        var crop = new BlockCrop { BlockId = 42, Code = new("game:crop-carrot-7"), CropProps = new() { GrowthStages = 7 },
            Drops = [new() { Code = new("game:seeds-carrot"), Type = EnumItemClass.Item },
                new() { Code = new("game:vegetable-carrot"), Type = EnumItemClass.Item }] };
        var behavior = new TestBreak(crop);
        crop.BlockBehaviors = [behavior];
        var pos = new BlockPos(100, 101, 100, 0);
        var air = new Block { BlockId = 0 };
        var young = new BlockCrop { BlockId = 43, Code = new("game:crop-carrot-6"), CropProps = crop.CropProps };
        var rye = new BlockCrop { BlockId = 44, Code = new("game:crop-rye-9"), CropProps = new() { GrowthStages = 9 },
            Drops = [new() { Code = new("game:grain-rye"), Type = EnumItemClass.Item }] };
        var plants = new Dictionary<BlockPos, Block>();
        var soils = new Dictionary<BlockPos, BlockEntity>();
        var chunks = new Dictionary<(int,int,int), IWorldChunk>();
        int cropReads = 0;
        bool loaded = true;
        void Plant(BlockPos at, Block plant, bool farm = true)
        {
            plants[at] = plant;
            if (!farm) return;
            var soil = at.DownCopy();
            soils[soil] = new Soil { Pos = soil };
            var key = (soil.X >> 5, soil.InternalY >> 5, soil.Z >> 5);
            if (!chunks.ContainsKey(key))
            {
                var entities = new Dictionary<BlockPos, BlockEntity>();
                chunks[key] = Proxy.Make<IWorldChunk>((m,a) => m.Name == "get_BlockEntities" ? entities : null);
            }
            chunks[key].BlockEntities[soil] = soils[soil];
        }
        var blocks = Proxy.Make<IBlockAccessor>((m,a) =>
        {
            if (m.Name == "SetBlock") plants.Remove((BlockPos)a![1]!);
            if (m.Name == "GetBlock") { cropReads++; return plants.GetValueOrDefault((BlockPos)a![0]!, air); }
            if (m.Name == "GetChunk" && loaded) return chunks.GetValueOrDefault(((int)a![0]!, (int)a[1]!, (int)a[2]!));
            return m.Name == "GetBlockEntity" ? soils.GetValueOrDefault((BlockPos)a![0]!) : null;
        });
        var mode = EnumGameMode.Survival;
        var data = Proxy.Make<IWorldPlayerData>((m,a) => m.Name == "get_CurrentGameMode" ? mode : null);
        IServerPlayer Player(string uid) => Proxy.Make<IServerPlayer>((m,a) => m.Name switch
            { "get_PlayerUID" => uid, "get_WorldData" => data, _ => null });
        var player = Player("farmer");
        var helper = Player("helper");
        var guest = Player("guest");
        var world = Proxy.Make<IServerWorldAccessor>((m,a) => m.Name switch
            { "get_BlockAccessor" => blocks, "get_Side" => EnumAppSide.Server,
              "get_AllOnlinePlayers" => new IPlayer[] { player, helper, guest },
              "GetBlock" => a![0]!.ToString() == rye.Code.ToString() ? rye : crop, _ => null });
        var manager = Proxy.Make<IWorldManagerAPI>((m,a) => m.Name switch
            { "get_MapSizeY" => 384, "ChunkIndex3D" => ((long)(int)a![1]! << 40) + ((long)(int)a[2]! << 20) + (int)a[0]!, _ => null });
        Action<float>? tick = null;
        var events = Proxy.Make<IServerEventAPI>((m,a) =>
        {
            if (m.Name == "RegisterGameTickListener") tick = (Action<float>)a![0]!;
            return null;
        });
        var api = Proxy.Make<ICoreServerAPI>((m,a) => m.Name switch { "get_World" => world, "get_Event" => events, "get_WorldManager" => manager, _ => null });
        var sent = new List<TaskHudPacket>();
        var shared = new List<TaskHudPacket>();
        Set("channel", Proxy.Make<IServerNetworkChannel>((m,a) =>
        {
            if (m.Name == "SendPacket" && a![0] is TaskHudPacket packet)
            {
                var recipient = ((IServerPlayer[])a[1]!).Single();
                check(recipient == player || recipient == helper && packet.Rows.All(r => r.Harvest),
                    "Guests and other members must not receive private tasks.");
                using var stream = new MemoryStream();
                Serializer.Serialize(stream, packet); stream.Position = 0;
                (recipient == player ? sent : shared).Add(Serializer.Deserialize<TaskHudPacket>(stream));
            }
            return null;
        }));
        Set("sapi", api);
        var tribes = (TribeState)Field("tribeState")!;
        var tribe = new TribeRecord { LeaderUid = "farmer", Members = ["farmer", "helper"], X = 100, Y = 100, Z = 100 };
        FixedTerritoryRules.Apply(tribe); tribes.Tribes.Add(tribe);
        ((HashSet<string>)Field("readyPlayers")!).UnionWith(["farmer", "guest", "helper"]);
        var boards = (Dictionary<string, PlayerTaskBoard>)Field("taskBoards")!;
        var previous = Field("instance");
        var harmony = new Harmony("vsscsmod.tests.tasks");
        Set("instance", system);
        Set("respawnHarmony", harmony);
        void Refresh()
        {
            AccessTools.Method(type, "ReindexTerritories").Invoke(system, null);
            Set("nextHarvestScan", 0L);
            tick!(0);
        }
        try
        {
            AccessTools.Method(type, "StartTaskHud").Invoke(system, null);
            var tasks = system.Tasks;
            check(tasks.RegisterTask(player, "build:wood", "Gather logs", "game:firewood", 5)
                && !tasks.RegisterTask(player, "build:wood", "Duplicate", "game:firewood", 5)
                && !tasks.RegisterTask(player, "bad", "Invalid", "game:firewood", 0)
                && !tasks.RegisterTask(player, "vsscsmod:harvest/test", "Invalid", "game:firewood", 5)
                && tasks.UpdateTask(player, "build:wood", 3) && !tasks.UpdateTask(Player("guest"), "build:wood", 5),
                "Provider registration, validation and isolation failed.");
            tick!(0); tick(0);
            check(sent.Count == 1 && sent[0].Rows is [{ Progress:3, Target:5, Title:"Gather logs" }],
                "Coalesced updates should make one delivery.");
            check(!tasks.UpdateTask(player, "build:wood", 3) && tasks.CompleteTask(player, "build:wood"),
                "Progress must be idempotent and completion explicit.");
            tick(0);
            check(sent.Last().Rows.Single().Completed && boards["farmer"].Flush(Environment.TickCount64 + 4100)?.Rows.Count == 0,
                "Completed tasks should disappear after four seconds.");
            check(tasks.RegisterTask(player, "trade:bread", "Trade", "game:firewood", 10)
                && tasks.RemoveTask(player, "trade:bread") && !tasks.RemoveTask(player, "trade:bread"), "Removal must be idempotent.");
            tick(0);
            check(sent.Last().Rows.Count == 0, "An empty task snapshot must clear the client.");
            int before = sent.Count;
            check(new TerritoryConfig().HarvestTasksEnabled
                && !JsonConvert.DeserializeObject<TerritoryConfig>("{\"HarvestTaskTarget\":0}")!.HarvestTasksEnabled
                && JsonConvert.DeserializeObject<TerritoryConfig>("{\"HarvestTaskTarget\":16}")!.HarvestTasksEnabled
                && !JsonConvert.SerializeObject(new TerritoryConfig()).Contains("HarvestTaskTarget"),
                "Live harvesting should default to on and preserve the legacy opt-out.");
            check(JsonConvert.DeserializeObject<TerritoryConfig>("{\"HarvestTasksEnabled\":true,\"HarvestTaskTarget\":0}")!.HarvestTasksEnabled
                && !JsonConvert.DeserializeObject<TerritoryConfig>("{\"HarvestTaskTarget\":16,\"HarvestTasksEnabled\":false}")!.HarvestTasksEnabled,
                "Explicit live harvest settings should win in either JSON property order.");
            Plant(pos, young);
            Plant(pos.WestCopy(), crop, false);
            Plant(new(108,101,100,0), crop);
            Plant(new(100,101,100,1), crop);
            Plant(new(100,90,100,0), crop);
            Refresh();
            check(sent.Count == before && shared.Count == 0 && cropReads == 1,
                "Unripe, wild, outside, below and other-dimension crops must stay hidden. Scan each field just once per tribe.");

            Plant(pos, crop);
            Plant(pos.EastCopy(), crop);
            Plant(new(95,101,100,0), crop);
            Plant(pos.NorthCopy(), rye);
            Refresh();
            TaskHudRow Carrots() => sent.Last().Rows.Single(r => r.IconCode == "game:vegetable-carrot");
            check(sent.Count == before + 1 && sent.Last().Rows.Count == 2 && Carrots() is {Harvest:true, Progress:0, Target:3}
                && sent.Last().Rows.Any(r => r.IconCode == "game:grain-rye" && r.Progress == 0 && r.Target == 1)
                && sent.Last().Rows.SequenceEqual(shared.Last().Rows),
                "Mature crops must appear automatically for all members before the first harvest.");
            Refresh();
            check(sent.Count == before + 1 && shared.Count == 1, "Unchanged fields should not create new packets.");
            behavior.Protected = true;
            crop.OnBlockBroken(world, pos, player); tick(0);
            check(sent.Count == before + 1, "An absorbed harvest attempt must not count.");
            behavior.Protected = false;
            crop.OnBlockBroken(world, pos, helper);
            crop.OnBlockBroken(world, pos, helper);
            tick(0);
            check(Carrots() is { Progress:1, Target:3 } && sent.Last().Rows.SequenceEqual(shared.Last().Rows),
                "A teammate's actual harvest must advance the whole tribe exactly once.");
            Plant(pos.SouthCopy(), crop);
            plants.Remove(pos.NorthCopy());
            Refresh();
            check(sent.Last().Rows is [{Progress:1, Target:4}], "New ripe plants join the current batch. Lost crops do not count as harvests.");
            loaded = false;
            int current = sent.Count;
            Refresh();
            check(sent.Count == current, "Unloading fields must not complete the harvest.");
            boards.Clear();
            tribe = JsonConvert.DeserializeObject<TribeRecord>(JsonConvert.SerializeObject(tribe))!;
            tribes.Tribes[0] = tribe;
            Refresh();
            check(sent.Count == current + 1 && Carrots() is { Progress:1, Target:4 }, "Rejoining must restore shared crop progress.");
            loaded = true;
            Refresh();
            check(Carrots() is { Progress:1, Target:4 }, "Loading a known field must not inflate crop counts.");
            mode = EnumGameMode.Creative;
            crop.OnBlockBroken(world, pos.SouthCopy(), player); Refresh();
            check(Carrots() is { Progress:1, Target:3 }, "Creative removal should reduce pending plants without awarding harvests.");
            mode = EnumGameMode.Survival;
            crop.OnBlockBroken(world, pos.EastCopy(), player);
            crop.OnBlockBroken(world, new(95,101,100,0), helper);
            tick(0);
            check(sent.Last().Rows.Count == 0 && shared.Last().Rows.Count == 0, "Harvesting the last plants should hide the HUD immediately.");
            Plant(pos, crop); Refresh();
            check(Carrots() is { Progress:0, Target:1 }, "A later crop must start a new batch.");
            system.Config.Territory.HarvestTasksEnabled = false;
            Refresh();
            check(sent.Last().Rows.Count == 0 && shared.Last().Rows.Count == 0, "Disabling harvest tasks must clear existing rows.");
            system.Config.Territory.HarvestTasksEnabled = true;
            Refresh();
            check(Carrots() is { Progress:0, Target:1 }, "Enabling live tasks must discover already ripe plants.");
            var upper = new BlockPos(100, 128, 100, 0);
            var upperKey = (upper.X >> 5, upper.InternalY >> 5, upper.Z >> 5);
            Plant(upper, crop);
            chunks[upperKey] = Proxy.Make<IWorldChunk>((m,a) => m.Name == "get_BlockEntities" ? new Dictionary<BlockPos, BlockEntity>() : null);
            Refresh();
            check(Carrots() is { Progress:0, Target:2 }, "Farmland on a chunk's top layer must include the crop above.");
            chunks.Remove(upperKey, out var upperChunk);
            plants.Remove(upper);
            Refresh();
            check(Carrots() is { Progress:0, Target:2 }, "An unloaded crop chunk must not erase its soil chunk's count.");
            chunks[upperKey] = upperChunk!;
            Refresh();
            check(Carrots() is { Progress:0, Target:1 }, "Reloading both chunks must reconcile the count.");
            Plant(upper, crop);
            Refresh();
            crop.OnBlockBroken(world, upper, helper);
            tick(0);
            check(Carrots() is { Progress:1, Target:2 }, "A harvest across the chunk boundary should update the soil chunk exactly once.");
            tasks.RegisterTask(player, "build:wood", "Gather logs", "game:firewood", 5);
            tribes.RemoveMember(tribe, "farmer", true);
            Refresh();
            check(sent.Last().Rows is [{Id:"build:wood"}] && shared.Last().Rows is [{ Harvest:true }],
                "Leaving a tribe should clear only that member's farm rows.");
        }
        finally { harmony.UnpatchAll(harmony.Id); Set("instance", previous); }
    }
}
