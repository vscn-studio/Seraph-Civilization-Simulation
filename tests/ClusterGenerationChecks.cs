using HarmonyLib;
using Newtonsoft.Json;
using SeraphCivilizationSimulation;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

internal static class ClusterGenerationChecks
{
    private sealed class SpawnEntity : EntityPlayer
    {
        public int Teleports;
        public bool Delay;
        public Action? Complete;
        public override void TeleportToDouble(double x, double y, double z, Action? callback = null)
        {
            Teleports++;
            Complete = () => { Pos.SetPos(x, y, z); callback?.Invoke(); };
            if (!Delay) Complete();
        }
    }
    private sealed class Fixture
    {
        public readonly VscnCivilizationModSystem System = new();
        public readonly Queue<ChunkLoadOptions> Loads = new();
        public readonly Queue<Action> Main = new();
        public readonly Dictionary<string, byte[]> Saved = [];
        public readonly SpawnEntity Entity = new();
        public readonly List<string> Messages = [];
        public IServerPlayer Player = null!;
        public bool FailLoad, MapsAvailable = true;
        public bool Solid = true, MapReady;
        public int MissingMaps, SpawnWrites, GroundChecks;
        public bool Protected => Entity.WatchedAttributes.GetBool("vsscsClusterWaiting");
        public readonly Dictionary<long, Action<float>> Timers = [];
        private long nextTimer;
        public int Peeks;
        public readonly Queue<ChunkPeekOptions> PeekRequests = new();
        public Fixture(bool online = false, bool superflat = false)
        {
            var air = new Block { Replaceable = 10000 };
            var blocks = Proxy.Make<IBlockAccessor>((m,a) => m.Name switch
            { "GetTerrainMapheightAt" => superflat ? 2 : 120, "GetClimateAt" => new ClimateCondition { Temperature = 20 },
                "IsSideSolid" => ++GroundChecks > 0 && Solid, "GetBlock" => air, _ => null });
            var player = Player = Proxy.Make<IServerPlayer>((m,a) =>
            {
                if (m.Name == "SendMessage") Messages.Add((string)a![1]!);
                if (m.Name == "SetSpawnPosition") SpawnWrites++;
                return m.Name switch
                { "get_PlayerUID" or "get_PlayerName" => "arrival", "get_Entity" => Entity, "get_LanguageCode" => "en", _ => null };
            });
            var world = Proxy.Make<IServerWorldAccessor>((m,a) => m.Name switch
            { "get_AllOnlinePlayers" => online ? new IPlayer[] { player } : Array.Empty<IPlayer>(),
                "get_BlockAccessor" => blocks, "get_SeaLevel" => superflat ? 3 : 100, _ => null });
            Entity.World = world;
            Entity.WatchedAttributes.SetString("playerUID", "arrival");
            var save = Proxy.Make<ISaveGame>((m,a) =>
            {
                if (m.Name == "get_WorldType") return superflat ? "superflat" : "standard";
                if (m.Name == "StoreData") Saved[(string)a![0]!] = (byte[])a[1]!;
                return null;
            });
            var heights = Enumerable.Repeat((ushort)120, 1024).ToArray();
            var map = Proxy.Make<IServerMapChunk>((m,a) => m.Name switch {
                "get_WorldGenTerrainHeightMap" => heights, "get_CurrentPass" when MapReady => EnumWorldGenPass.Done, _ => null });
            var manager = Proxy.Make<IWorldManagerAPI>((m,a) =>
            {
                if (m.Name == "LoadChunkColumnPriority")
                { if (FailLoad) throw new IOException("test load failure"); Loads.Enqueue((ChunkLoadOptions)a![2]!); }
                if (m.Name == "PeekChunkColumn") { Peeks++; PeekRequests.Enqueue((ChunkPeekOptions)a![2]!); }
                return m.Name switch { "get_SaveGame" => save, "get_MapSizeX" or "get_MapSizeZ" => 100000,
                    "get_MapSizeY" => 384, "GetMapChunk" => MapsAvailable && MissingMaps-- <= 0 ? map : null, _ => null };
            });
            var events = Proxy.Make<IServerEventAPI>((m,a) =>
            {
                if (m.Name == "EnqueueMainThreadTask") Main.Enqueue((Action)a![0]!);
                if (m.Name == "RegisterCallback") { Timers[++nextTimer] = (Action<float>)a![0]!; return nextTimer; }
                if (m.Name == "UnregisterCallback") Timers.Remove((long)a![0]!);
                return null;
            });
            var logger = Proxy.Make<ILogger>((m,a) => null);
            var loader = Proxy.Make<IModLoader>((m,a) => m.Name == "IsModEnabled" ? false : null);
            var api = Proxy.Make<ICoreServerAPI>((m,a) => m.Name switch
            { "get_World" => world, "get_WorldManager" => manager, "get_Event" => events, "get_Logger" => logger, "get_ModLoader" => loader, _ => null });
            Set("sapi", api);
            System.Config.Clusters.TotalClusters = 3;
            System.Config.Clusters.MinDistanceBetween = 0;
            if (online)
            {
                ((HashSet<string>)AccessTools.Field(System.GetType(), "readyPlayers").GetValue(System)!).Add("arrival");
                ((HashSet<string>)AccessTools.Field(System.GetType(), "verifiedPlayers").GetValue(System)!).Add("arrival");
            }
        }
        public void Set(string field, object value) => AccessTools.Field(System.GetType(), field).SetValue(System, value);
        public object? Call(string method, params object[] args) => AccessTools.Method(System.GetType(), method).Invoke(System, args);
        public bool Ready => (bool)AccessTools.Field(System.GetType(), "clustersReady").GetValue(System)!;
        public bool Generating => (bool)AccessTools.Field(System.GetType(), "generating").GetValue(System)!;
        public void PumpMain() { for (int i = 0; Main.Count > 0 && i < 100; i++) Main.Dequeue()(); }
        public void LoadOne() { Loads.Dequeue().OnLoaded(); PumpMain(); }
        public void StartManual()
        {
            System.Config.Clusters.ClusterRadius = 4;
            System.Config.Clusters.ManualClusters.Add(new() { X = 50000, Y = 120, Z = 50000 });
            Call("InitializeClusters");
        }
        public VscnState Snapshot() => JsonConvert.DeserializeObject<VscnState>(global::System.Text.Encoding.UTF8.GetString(Saved["clusterSpawnsState"]))!;
    }
    public static void Run(Action<bool, string> check)
    {
        Vintagestory.API.Config.Lang.AvailableLanguages["en"] = Proxy.Make<Vintagestory.API.Config.ITranslationService>((m,a) => m.Name.StartsWith("Get") ? a?[0] : null);
        CheckArrival(check);
        foreach (var (avoidOceans, ratio) in new[] { (true, .6f), (false, .6f), (true, 0f) })
        {
            var flat = new Fixture(online: true, superflat: true);
            flat.System.Config.Clusters.AvoidOceans = avoidOceans;
            flat.System.Config.Clusters.MinLandRatio = ratio;
            flat.Call("InitializeClusters");
            check(!flat.Ready && !flat.Generating && flat.Loads.Count == 0 && flat.Peeks == 0 &&
                flat.System.State.PendingClusterTarget == 0 && flat.Entity.Teleports == 0,
                "Impossible superflat filters must leave native spawn intact without requesting any columns.");
        }
        var manual = new Fixture(superflat: true);
        manual.System.Config.Clusters.ManualClusters.Add(new() { X = 50000, Y = 2, Z = 50000 });
        manual.Call("InitializeClusters");
        check(manual.Ready && manual.Snapshot().Clusters.Single().Y == 2 && manual.Loads.Count == 0,
            "Manual coordinates must remain available on superflat.");
        var savedFlat = new Fixture(superflat: true);
        savedFlat.System.State.Clusters.Add(new() { X = 50000, Y = 2, Z = 50000 });
        savedFlat.System.State.PendingClusterTarget = 3;
        savedFlat.System.State.PlayerAssignments["existing"] = 0;
        savedFlat.Call("InitializeClusters");
        var reroll = (TextCommandResult)savedFlat.Call("HandleClusterCommand", "reroll", new CmdArgs(), savedFlat.Player, "en")!;
        check(savedFlat.Ready && !savedFlat.Generating && savedFlat.Loads.Count == 0 && reroll.Status == EnumCommandStatus.Error &&
            savedFlat.System.State.PendingClusterTarget == 3 && savedFlat.System.State.PlayerAssignments["existing"] == 0,
            "Resuming or rerolling an impossible superflat layout must preserve the published assignments.");
        var allowed = new Fixture(superflat: true);
        allowed.System.Config.Clusters.AvoidOceans = false;
        allowed.System.Config.Clusters.MinLandRatio = 0;
        allowed.Call("InitializeClusters");
        allowed.LoadOne();
        check(allowed.Ready && allowed.Snapshot().Clusters.Single().Y == 2, "Superflat generation must work when both sea-level filters are off.");

        var first = new Fixture(online: true); first.Call("InitializeClusters");
        check(!first.Ready && first.Loads.Count == 1, "No unvalidated cluster may become available.");
        first.LoadOne();
        check(first.Ready && first.Generating && first.System.State.Clusters.Count == 1, "First valid cluster must become usable while remaining generation is pending.");
        check(first.Snapshot().PendingClusterTarget == 3 && first.Snapshot().Clusters.Count == 1, "First cluster and unfinished target must be persisted immediately.");
        check(first.Peeks == 0, "Loaded terrain maps must not be regenerated for land validation.");
        first.LoadOne();
        check(first.Entity.Teleports == 1 && first.System.State.Clusters.Count == 1 && first.System.State.PlayerAssignments["arrival"] == 0,
            "A waiting player must land before the second cluster finishes.");
        var partial = first.Snapshot();
        check(first.Messages.Count(m => m == "vsscsmod:cluster.join") == 1, "First successful assignment must display cluster information once.");
        first.Messages.Clear();
        first.Call("HandleVerifiedPlayer", first.Player);
        check(first.Messages.Count == 0, "An assigned player must not receive cluster information on reconnect.");
        int count = first.System.State.CurrentClusterPlayerCount;
        while (first.Loads.Count > 0) first.LoadOne();
        check(!first.Generating && first.System.State.Clusters.Count == 3 && first.Snapshot().PendingClusterTarget == 0, "Background generation must finish and clear its resume marker.");
        check(first.Entity.Teleports == 1 && first.System.State.CurrentClusterPlayerCount == count, "Finishing background generation must not reassign players or reset sequential counts.");
        var resumed = new Fixture(online: true); resumed.Set("state", partial); resumed.Call("InitializeClusters");
        resumed.Call("HandleVerifiedPlayer", resumed.Player);
        check(resumed.Messages.Count == 0, "Saved assignments must suppress repeat greetings after server restart.");
        check(resumed.Ready && resumed.Generating && resumed.System.State.PlayerAssignments["arrival"] == 0, "Restart must keep published clusters usable and resume missing ones.");
        while (resumed.Loads.Count > 0) resumed.LoadOne();
        check(resumed.System.State.Clusters.Count == 3 && resumed.System.State.CurrentClusterPlayerCount == count, "Resume must preserve assignment counters.");
        var legacy = new Fixture(); legacy.System.State.Clusters.Add(new() { X = 50000, Y = 120, Z = 50000 }); legacy.Call("InitializeClusters");
        check(legacy.Ready && legacy.Loads.Count == 0, "Legacy worlds without a pending marker must not be regenerated.");
        var old = legacy.System.State.Clusters; legacy.System.State.PlayerAssignments["old"] = 0;
        legacy.Call("GenerateClusters", true); legacy.FailLoad = true; legacy.LoadOne();
        check(!legacy.Generating && ReferenceEquals(old, legacy.System.State.Clusters) && legacy.System.State.PlayerAssignments["old"] == 0,
            "Failed administrative reroll must retain the old layout and assignments atomically.");
        var failure = new Fixture(online: true) { MapsAvailable = false }; failure.Call("InitializeClusters");
        failure.Call("HandleVerifiedPlayer", failure.Player);
        failure.LoadOne();
        check(failure.Peeks == 1 && !failure.Ready, "Missing terrain must still be sampled before publishing.");
        failure.PeekRequests.Dequeue().OnGenerated(new()); failure.PumpMain();
        check(!failure.Generating && !failure.Ready && !failure.Protected, "Missing terrain must end generation and release waiting players.");
        var stalled = new Fixture(online: true);
        stalled.Call("InitializeClusters");
        stalled.Call("HandleVerifiedPlayer", stalled.Player);
        stalled.Timers.Values.Single()(0);
        stalled.LoadOne();
        check(!stalled.Generating && !stalled.Ready && !stalled.Protected && stalled.Loads.Count == 0,
            "A missing layout callback must release players and a late result must be ignored.");

        var warm = new Fixture { MapReady = true, MissingMaps = 0 };
        warm.System.Config.Clusters.TotalClusters = 1;
        warm.Call("InitializeClusters");
        check(warm.Ready && warm.Loads.Count == 0 && warm.Peeks == 0, "A completed map must not trigger a full column load.");
        var partialMaps = new Fixture { MissingMaps = 6 };
        partialMaps.Call("InitializeClusters"); partialMaps.LoadOne();
        check(partialMaps.Ready && partialMaps.Peeks == 0, "Check available land before requesting missing samples.");
        var tight = new Fixture();
        tight.System.Config.Clusters.GlobalRadius = 1;
        tight.System.Config.Clusters.MinDistanceBetween = 20;
        tight.Call("InitializeClusters"); tight.LoadOne();
        check(tight.Ready && tight.Generating && tight.Loads.Count == 0 && tight.Timers.Count == 1,
            "Impossible spacing must yield to the game loop after a bounded batch.");
    }

    private static void CheckArrival(Action<bool, string> check)
    {
        var f = new Fixture(online: true);
        f.System.Config.Respawn.Enabled = false;
        f.Entity.Pos.SetPos(15, 120, 25);
        f.Entity.Delay = true;
        f.Call("InitializeClusters");
        f.Call("PrepareClusterArrival", f.Player);
        check(f.Protected && !f.Ready, "Joining before the first settlement is ready must protect the player.");
        var behavior = new VscnRespawnBehavior(f.Entity);
        AccessTools.Method(typeof(VscnRespawnBehavior), "Bind").Invoke(behavior, [f.System]);
        f.Entity.Pos.SetPos(50, 50, 50);
        f.Entity.Pos.Motion.Set(1, 1, 1);
        behavior.OnGameTick(.05f);
        check(f.Entity.Pos.X == 15 && f.Entity.Pos.Y == 120 && f.Entity.Pos.Z == 25 && f.Entity.Pos.Motion.LengthSq() == 0,
            "The server must hold a waiting player in place.");
        float damage = 5, healing = 3;
        behavior.OnEntityReceiveDamage(new DamageSource { IgnoreInvFrames = true }, ref damage);
        behavior.OnEntityReceiveDamage(new DamageSource { Type = EnumDamageType.Heal }, ref healing);
        check(damage == 0 && healing == 3, "Cluster protection must allow healing and work independently of revival protection.");
        var physics = new Vintagestory.GameContent.EntityBehaviorPlayerPhysics(f.Entity);
        bool CanMove() => (bool)AccessTools.Method(typeof(VscnClientModSystem), "BeforeClusterPhysics").Invoke(null, [physics])!;
        check(!CanMove(), "Client physics must pause during the search.");
        f.LoadOne(); f.LoadOne();
        check(f.Entity.Teleports == 1 && f.Protected && f.SpawnWrites == 0 && f.System.State.PlayerAssignments.Count == 0,
            "A teleport request must not release the player or persist an assignment before arrival.");
        f.Entity.Complete!();
        behavior.OnGameTick(.05f);
        damage = 5;
        behavior.OnEntityReceiveDamage(new DamageSource(), ref damage);
        check(CanMove() && !f.Protected && damage == 5 && f.SpawnWrites == 1 && f.Entity.Pos.Y == 121 && f.Snapshot().ClusterPlayerCounts[0] == 1,
            "The teleport callback must release movement and damage and commit exactly once.");
        check(f.Saved.Count == 1, "Cluster publication and landing must not serialize unrelated state.");
        f.Call("PrepareClusterArrival", f.Player);
        check(!f.Protected, "Returning players must not be held.");

        var stale = new Fixture(online: true);
        stale.Entity.Delay = true;
        stale.StartManual(); stale.LoadOne();
        stale.Call("InvalidatePendingSpawn", "arrival");
        check(!stale.Protected, "Cancelling a pending arrival must release the lock.");
        stale.Call("HandleVerifiedPlayer", stale.Player);
        stale.Entity.Complete!();
        check(stale.Protected && stale.SpawnWrites == 0, "An old callback must not release or commit a newer session.");
        stale.LoadOne();
        stale.Timers.Values.Single()(0);
        stale.Entity.Complete!();
        check(!stale.Protected && stale.SpawnWrites == 0 && stale.System.State.PlayerAssignments.Count == 0,
            "A stalled teleport must release the player and a late callback must not commit.");

        var unsafeGround = new Fixture(online: true) { Solid = false };
        unsafeGround.StartManual(); unsafeGround.LoadOne();
        check(unsafeGround.GroundChecks > 1 && unsafeGround.Loads.Count == 0 && !unsafeGround.Protected && unsafeGround.SpawnWrites == 0,
            "Unsafe candidates in one column must use a single load and release protection on failure.");

        var wave = new Fixture();
        int arrivals = 0;
        foreach (int x in new[] { 1, 1, 2, 3 })
            wave.Call("RequestLandingColumn", (x, 1), (Func<bool>)(() => true), (Action)(() => arrivals++), (Action)(() => throw new Exception()));
        check(wave.Loads.Count == 2, "Concurrent landing searches must share a two-column budget.");
        wave.LoadOne();
        check(arrivals == 2 && wave.Loads.Count == 2, "Players waiting on the same column should share its load.");
        wave.LoadOne(); wave.LoadOne();
        check(arrivals == 4 && wave.Timers.Count == 0, "The landing queue must drain and release callbacks.");
    }
}
