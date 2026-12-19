using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationSimulation;

// Saved with the territory. A missing chunk is not evidence that its fields
// were harvested. Keep only counts, never references to chunks or entities.
internal sealed class HarvestBatch
{
    public int Harvested { get; set; }
    public Dictionary<long, int> RipeByChunk { get; set; } = [];
}

public sealed partial class VscnCivilizationModSystem
{
    private const string HarvestPrefix = "vsscsmod:harvest/";
    private long nextHarvestScan;
    private bool harvestChanged;

    private void StartTaskHud()
    {
        // A scythe can break several crops for one player input. Observe each
        // actual crop break once, including those without a DidBreakBlock event.
        respawnHarmony!.Patch(AccessTools.Method(typeof(BlockCrop), nameof(BlockCrop.OnBlockBroken)),
            prefix: new HarmonyMethod(typeof(VscnCivilizationModSystem), nameof(BeforeCropBreak)),
            postfix: new HarmonyMethod(typeof(VscnCivilizationModSystem), nameof(AfterCropBreak)));
        taskListener = sapi!.Event.RegisterGameTickListener(FlushTasks, 150);
    }

    private static bool Ripe(BlockCrop crop) =>
        crop.CropProps is { GrowthStages: > 0 } props && crop.CurrentCropStage >= props.GrowthStages;

    private static void BeforeCropBreak(BlockCrop __instance, IWorldAccessor __0, BlockPos __1, IPlayer? __2,
        float __3, out RectangularTerritorySite? __state)
    {
        __state = null;
        var system = instance;
        if (__0.Side != EnumAppSide.Server || system == null || system.disposed || !system.config.Territory.HarvestTasksEnabled
            || __2 is not IServerPlayer player || player.WorldData.CurrentGameMode != EnumGameMode.Survival
            || __3 <= 0 || !Ripe(__instance) || __0.BlockAccessor.GetBlock(__1).Id != __instance.Id) return;

        var soil = __1.DownCopy();
        if (__0.BlockAccessor.GetBlockEntity(soil) is not BlockEntityFarmland) return;
        __state = system.TerritoryAt(soil)?.Sites.FirstOrDefault(site =>
            site.Contains(new(soil.X, soil.Y, soil.Z), soil.dimension)
            && site.Contains(new(__1.X, __1.Y, __1.Z), __1.dimension));
    }

    private static void AfterCropBreak(BlockCrop __instance, IWorldAccessor __0, BlockPos __1, RectangularTerritorySite? __state)
    {
        if (__state == null || instance is not { } system || __0.BlockAccessor.GetBlock(__1).Id == __instance.Id) return;
        string code = __instance.Code.ToString();
        if (!__state.HarvestBatches.TryGetValue(code, out var batch)) return;
        long key = system.sapi!.WorldManager.ChunkIndex3D(__1.X >> 5, (__1.InternalY - 1) >> 5, __1.Z >> 5);
        if (!batch.RipeByChunk.TryGetValue(key, out int count)) return;
        batch.Harvested++;
        if (count > 1) batch.RipeByChunk[key] = count - 1;
        else batch.RipeByChunk.Remove(key);
        if (batch.RipeByChunk.Count == 0) __state.HarvestBatches.Remove(code);
        system.harvestChanged = true;
    }

    private static TaskHudRow HarvestRow(BlockCrop crop, int count, int target)
    {
        // Read registered drops only. Rolling GetDrops a second time can trigger
        // mod effects and produce a different yield from the real harvest.
        var produce = crop.Drops?.FirstOrDefault(drop => drop.Code != null
            && !drop.Code.Path.StartsWith("seeds-", StringComparison.Ordinal));
        return new() { Id = HarvestPrefix + crop.Code, Harvest = true, Title = crop.Code.ToString(),
            IconCode = (produce?.Code ?? crop.Code).ToString(), Progress = count, Target = target };
    }

    private void ScanFarmland(RectangularTerritorySite site, int minY)
    {
        var manager = sapi!.WorldManager;
        var blocks = sapi.World.BlockAccessor;
        var batches = site.HarvestBatches;
        int offset = site.Dimension * GlobalConstants.DimensionSizeInChunks;
        int top = (manager.MapSizeY - 1) >> 5;
        var counts = new Dictionary<BlockCrop, int>();
        var pos = new BlockPos(site.Dimension);

        // Count only farmland entities in loaded chunks. This also finds crops
        // that matured before login, without walking every block in the volume.
        for (int cx = site.Bounds.MinX >> 5; cx <= site.Bounds.MaxX >> 5; cx++)
        for (int cz = site.Bounds.MinZ >> 5; cz <= site.Bounds.MaxZ >> 5; cz++)
        for (int cy = Math.Max(0, minY) >> 5; cy <= top; cy++)
        {
            var chunk = blocks.GetChunk(cx, cy + offset, cz);
            if (chunk == null || chunk.Disposed || chunk.BlockEntities is not { } entities) continue;
            long key = manager.ChunkIndex3D(cx, cy + offset, cz);
            counts.Clear();
            bool checkedAbove = false, complete = true;
            foreach (var entity in entities.Values)
            {
                if (entity is not BlockEntityFarmland || entity.Pos is not { } soil
                    || !site.Contains(new(soil.X, soil.Y, soil.Z), soil.dimension)
                    || !site.Contains(new(soil.X, soil.Y + 1, soil.Z), soil.dimension)) continue;
                // At a chunk boundary the plant can be unloaded while its soil
                // is still present. Keep the previous count until both are known.
                if ((soil.Y & 31) == 31 && !checkedAbove)
                {
                    if (cy == top) continue;
                    checkedAbove = true;
                    if (blocks.GetChunk(cx, cy + offset + 1, cz) is not { Disposed: false })
                    {
                        complete = false;
                        break;
                    }
                }
                pos.Set(soil.X, soil.Y + 1, soil.Z);
                if (blocks.GetBlock(pos) is BlockCrop crop && Ripe(crop))
                    counts[crop] = counts.GetValueOrDefault(crop) + 1;
            }
            if (!complete) continue;
            foreach (var batch in batches.Values) batch.RipeByChunk.Remove(key);
            foreach (var (crop, count) in counts)
            {
                string code = crop.Code.ToString();
                if (!batches.TryGetValue(code, out var batch)) batches[code] = batch = new();
                batch.RipeByChunk[key] = count;
            }
        }
        foreach (var (code, batch) in batches)
            if (batch.RipeByChunk.Count == 0) batches.Remove(code);
    }

    private void RefreshHarvestTasks(bool scan, long now)
    {
        if (disposed || readyPlayers.Count == 0) return;
        var members = Online.Where(p => readyPlayers.Contains(p.PlayerUID)).ToDictionary(p => p.PlayerUID);
        foreach (var tribe in tribeState.Tribes)
        {
            if (!tribe.Members.Any(members.ContainsKey)) continue;
            var rows = new List<TaskHudRow>();
            if (config.Territory.HarvestTasksEnabled)
            {
                foreach (var site in tribe.Sites)
                {
                    if (scan) ScanFarmland(site, tribe.Y - site.Below);
                    foreach (var (code, batch) in site.HarvestBatches)
                    {
                        if (sapi!.World.GetBlock(new AssetLocation(code)) is not BlockCrop crop) continue;
                        int ripe = batch.RipeByChunk.Values.Sum();
                        rows.Add(HarvestRow(crop, batch.Harvested, batch.Harvested + ripe));
                    }
                }
            }
            foreach (string uid in tribe.Members)
                if (members.Remove(uid, out var player)) SyncHarvestRows(player, rows, now);
        }
        foreach (var player in members.Values) SyncHarvestRows(player, [], now);
    }

    private void SyncHarvestRows(IServerPlayer player, List<TaskHudRow> rows, long now)
    {
        if (taskBoards.TryGetValue(player.PlayerUID, out var board))
        {
            for (int i = board.Rows.Count - 1; i >= 0; i--)
            {
                var old = board.Rows[i];
                if (old.Harvest && !rows.Any(row => row.Id == old.Id)) board.Remove(old.Id);
            }
        }
        foreach (var row in rows) Board(player).Set(row, now);
    }
}
