using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeraphCivilizationSimulation;

public sealed partial class VscnCivilizationModSystem
{
    private readonly Dictionary<string, Guid> pendingSpawns = [];
    private readonly Dictionary<string, (int Index, long Order)> pendingSequentialAssignments = [];
    private long nextAssignmentOrder;
    private long lastCommittedAssignmentOrder;
    private bool generating;

    private void InitializeClusters()
    {
        if (sapi!.ModLoader.IsModEnabled("clusterspawns")) throw new InvalidOperationException("Remove ClusterSpawns before installing Seraph Civilization Simulation; both write the same spawn state.");
        if (state.Clusters.Count > 0)
        {
            clustersReady = true; RebuildClusterCounts();
            if (config.Clusters.Enabled && state.PendingClusterTarget > state.Clusters.Count) GenerateClusters(false);
            return;
        }
        if (!config.Clusters.Enabled) return;
        if (config.Clusters.ManualClusters.Count > 0)
        {
            if (config.Clusters.ManualClusters.Any(c => !WithinWorld(c.X, c.Z))) throw new ArgumentException("Manual cluster coordinates outside the world.");
            state.Clusters = config.Clusters.ManualClusters.Select(p => new ClusterPoint { X = p.X, Y = p.Y, Z = p.Z }).ToList();
            CompleteInitialization();
        }
        else GenerateClusters(false);
    }

    private void CompleteInitialization()
    {
        clustersReady = state.Clusters.Count > 0;
        RebuildClusterCounts(); SaveClusterState();
        foreach (var p in sapi!.World.AllOnlinePlayers.OfType<IServerPlayer>()) HandleVerifiedPlayer(p);
    }

    private bool GenerateClusters(bool replace)
    {
        if (generating) return false;
        var settings = config.Clusters;
        // GenBlockLayersFlat sets SeaLevel to the layer count and every terrain
        // height to count - 1. Neither the center nor any land sample can pass
        // a strict above-sea-level test, even after loading 20,000 distant columns.
        if (sapi!.WorldManager.SaveGame.WorldType == "superflat" &&
            (settings.AvoidOceans || settings.MinLandRatio > 0))
        {
            sapi.Logger.Notification("Seraph Civilization Simulation: skipped automatic cluster generation on superflat. Terrain is below sea level everywhere. Existing assignments are unchanged. Use Clusters.ManualClusters to specify spawn locations.");
            return false;
        }
        generating = true;
        var found = replace ? new List<ClusterPoint>() : state.Clusters;
        int target = !replace && state.PendingClusterTarget > 0 ? state.PendingClusterTarget : settings.TotalClusters;
        if (!replace) state.PendingClusterTarget = target;
        long generationStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        int attempts = 0;
        long minimumSquared = (long)settings.MinDistanceBetween * settings.MinDistanceBetween;
        bool TooClose(int x, int z)
        {
            foreach (var point in found)
            {
                long dx = (long)x - point.X, dz = (long)z - point.Z;
                if (dx * dx + dz * dz < minimumSquared) return true;
            }
            return false;
        }
        int originX = sapi.WorldManager.MapSizeX / 2, originZ = sapi.WorldManager.MapSizeZ / 2;
        bool finished = false;
        void Finish(bool success)
        {
            if (finished) return;
            finished = true;
            generating = false;
            if (disposed) return;
            if (!success)
            {
                if (!clustersReady)
                {
                    var waiting = clusterWaits.Keys.ToHashSet();
                    CancelClusterArrivals();
                    foreach (var player in sapi.World.AllOnlinePlayers.OfType<IServerPlayer>())
                        if (waiting.Contains(player.PlayerUID)) ClusterMessages.Send(player, "err-arrival");
                }
                sapi!.Logger.Error("Seraph Civilization Simulation cluster generation failed: {0}/{1}. Published clusters and assignments retained; incomplete initial generation resumes on restart. Widen layout/climate settings or use ManualClusters.", found.Count, target);
                return;
            }
            state.Clusters = found;
            if (replace)
            {
                foreach (var player in sapi!.World.AllOnlinePlayers.OfType<IServerPlayer>())
                    ClusterMessages.Send(player, "reroll-broadcast");
                state.PlayerAssignments.Clear(); CancelClusterArrivals();
                state.CurrentActiveIndex = 0; state.CurrentClusterPlayerCount = 0;
            }
            state.PendingClusterTarget = 0;
            if (replace || !clustersReady) CompleteInitialization();
            else
            {
                state.ClusterPlayerCounts.TryAdd(found.Count - 1, 0);
                SaveClusterState();
            }
            sapi!.Logger.Notification("Seraph Civilization Simulation generated {0} clusters in {1} attempts ({2:0.0}s); initial clusters were available as soon as validated.",
                found.Count, attempts, System.Diagnostics.Stopwatch.GetElapsedTime(generationStarted).TotalSeconds);
        }
        void Next()
        {
            if (disposed) { generating = false; return; }
            if (found.Count >= target) { Finish(true); return; }
            int x, z, batchStart = attempts;
            do
            {
                if (attempts >= 20000) { Finish(false); return; }
                if (attempts - batchStart >= 128)
                {
                    sapi.Event.RegisterCallback(_ => Next(), 1);
                    return;
                }
                attempts++;
                x = originX + random.Next(-settings.GlobalRadius, settings.GlobalRadius);
                z = originZ + random.Next(-settings.GlobalRadius, settings.GlobalRadius);
            } while (!WithinWorld(x, z) || TooClose(x, z));
            void Continue()
            {
                // A warm map can reject thousands of candidates without an async load.
                if (attempts % 16 == 0) sapi.Event.RegisterCallback(_ => Next(), 1);
                else sapi.Event.EnqueueMainThreadTask(Next, "vsscsmod-next-cluster");
            }
            void Sample()
            {
                try
                {
                    var pos = new BlockPos(x, 0, z);
                    int y = sapi.World.BlockAccessor.GetTerrainMapheightAt(pos);
                    if (y <= 0 || (settings.AvoidOceans && y <= sapi.World.SeaLevel)) { Continue(); return; }
                    pos.Y = y;
                    if (settings.AvoidExtremeClimate && sapi.World.BlockAccessor.GetClimateAt(pos, EnumGetClimateMode.WorldGenValues) is { } climate
                        && (climate.Temperature < settings.MinTemperature || climate.Temperature > settings.MaxTemperature))
                    { Continue(); return; }
                    ValidateLand(x, z, settings, valid =>
                    {
                        if (valid)
                        {
                            found.Add(new ClusterPoint { X = x, Y = y, Z = z });
                            if (found.Count >= target) { Finish(true); return; }
                            if (!replace)
                            {
                                // Publish append-only indices. Only the first point unblocks waiting players.
                                if (!clustersReady) CompleteInitialization();
                                else
                                {
                                    state.ClusterPlayerCounts[found.Count - 1] = 0;
                                    SaveClusterState();
                                }
                                sapi.Logger.Notification("Seraph Civilization Simulation cluster #{0} ready after {1:0.0}s ({2}/{3}).",
                                    found.Count - 1, System.Diagnostics.Stopwatch.GetElapsedTime(generationStarted).TotalSeconds, found.Count, target);
                            }
                        }
                        Continue();
                    }, () => Finish(false));
                }
                catch (Exception ex) { sapi.Logger.Error("Seraph Civilization Simulation cluster sampling failed: {0}", ex); Finish(false); }
            }
            try
            {
                if (sapi.WorldManager.GetMapChunk(x / GlobalConstants.ChunkSize, z / GlobalConstants.ChunkSize)?.CurrentPass == EnumWorldGenPass.Done)
                    Sample();
                else
                {
                    var complete = WatchClusterRequest(() => Finish(false));
                    LoadColumn(x, z, () => { if (complete()) Sample(); });
                }
            }
            catch (Exception ex) { sapi.Logger.Error("Seraph Civilization Simulation could not load cluster candidate: {0}", ex); Finish(false); }
        }
        Next();
        return true;
    }

    // Only one generation request is outstanding. Ignore late results after a timeout.
    private Func<bool> WatchClusterRequest(Action failed)
    {
        bool pending = true;
        long timer = sapi!.Event.RegisterCallback(_ =>
        {
            if (!pending || disposed) return;
            pending = false;
            failed();
        }, ClusterCallbackTimeoutMs);
        return () =>
        {
            if (!pending || disposed) return false;
            pending = false;
            sapi.Event.UnregisterCallback(timer);
            return true;
        };
    }

    private void ValidateLand(int x, int z, ClusterConfig settings, Action<bool> done, Action failed)
    {
        int needed = RequiredLandSamples(settings.MinLandRatio);
        if (needed == 0) { done(true); return; }
        int r = settings.LandValidationRadius, sea = sapi!.World.SeaLevel, land = 0, remaining = 25;
        const int size = GlobalConstants.ChunkSize;
        // Count every available sample before generating any missing columns. Repeated
        // offsets at small radii retain their weight in the original 5 by 5 grid.
        Dictionary<(int X, int Z), List<int>>? missing = null;
        for (int i = 0; i < 25; i++)
        {
            int px = x + (int)(-r + 2.0 * r * (i / 5) / 4), pz = z + (int)(-r + 2.0 * r * (i % 5) / 4);
            if (WithinWorld(px, pz))
            {
                int cx = px / size, cz = pz / size, offset = pz % size * size + px % size;
                var heights = sapi.WorldManager.GetMapChunk(cx, cz)?.WorldGenTerrainHeightMap;
                if (heights == null || offset >= heights.Length || heights[offset] == 0)
                {
                    missing ??= [];
                    if (!missing.TryGetValue((cx, cz), out var offsets)) missing[(cx, cz)] = offsets = [];
                    offsets.Add(offset);
                    continue;
                }
                if (heights[offset] > sea) land++;
            }
            remaining--;
            if (land >= needed || land + remaining < needed) { done(land >= needed); return; }
        }
        var requests = missing!.GetEnumerator();
        void Next()
        {
            if (disposed) { generating = false; return; }
            if (land >= needed || land + remaining < needed || !requests.MoveNext()) { done(land >= needed); return; }
            var ((cx, cz), offsets) = requests.Current;
            var complete = WatchClusterRequest(failed);
            sapi.WorldManager.PeekChunkColumn(cx, cz, new ChunkPeekOptions
            {
                UntilPass = EnumWorldGenPass.Terrain,
                OnGenerated = columns =>
                {
                    // The generator owns the height map. Pass only the count to the main thread.
                    int count = -1;
                    if (columns.TryGetValue(new Vec2i(cx, cz), out var chunks) && chunks.Length > 0
                        && chunks[0]?.MapChunk?.WorldGenTerrainHeightMap is { } heights)
                    {
                        count = 0;
                        foreach (int offset in offsets)
                        {
                            if (offset >= heights.Length || heights[offset] == 0) { count = -1; break; }
                            if (heights[offset] > sea) count++;
                        }
                    }
                    sapi.Event.EnqueueMainThreadTask(() =>
                    {
                        if (!complete()) return;
                        try
                        {
                            if (count < 0) throw new InvalidDataException($"No terrain heights for column {cx}, {cz}.");
                            land += count;
                            remaining -= offsets.Count;
                            Next();
                        }
                        catch (Exception ex) { sapi.Logger.Error("Seraph Civilization Simulation terrain sampling failed: {0}", ex); failed(); }
                    }, "vsscsmod-cluster-sample");
                }
            });
        }
        Next();
    }

    internal static int RequiredLandSamples(float ratio)
    {
        for (int count = 0; count <= 25; count++) if (count / 25f >= ratio) return count;
        return 26;
    }

    private void LoadColumn(int x, int z, Action action)
    {
        sapi!.WorldManager.LoadChunkColumnPriority(x / GlobalConstants.ChunkSize, z / GlobalConstants.ChunkSize,
            new ChunkLoadOptions { KeepLoaded = false, OnLoaded = () => sapi.Event.EnqueueMainThreadTask(() => { if (!disposed) action(); }, "vscncs-column") });
    }

    private bool WithinWorld(int x, int z) => x >= 2 && z >= 2 && x < sapi!.WorldManager.MapSizeX - 2 && z < sapi.WorldManager.MapSizeZ - 2;

    private void InvalidatePendingSpawn(string uid)
    {
        pendingSpawns.Remove(uid);
        pendingSequentialAssignments.Remove(uid);
        ReleaseClusterArrival(uid);
    }
    private void AssignIfNeeded(IServerPlayer p)
    {
        string uid = p.PlayerUID;
        if (pendingSpawns.ContainsKey(uid) || !readyPlayers.Contains(uid)) return;
        bool validationPending = config.ModPolicy.Enabled && pendingReports.ContainsKey(uid);
        if (!config.Clusters.Enabled || (!clustersReady && !generating) || p.Entity?.Alive != true
            || state.PlayerAssignments.ContainsKey(uid) || tribeState.FindMember(uid) != null
            || (!verifiedPlayers.Contains(uid) && !validationPending))
        {
            ReleaseClusterArrival(uid);
            return;
        }
        if (clustersReady) AssignAndTeleport(p);
        else
        {
            ProtectClusterArrival(p);
            ClusterMessages.Send(p, "waiting");
        }
    }

    private IEnumerable<(int X, int Z)> SpawnCandidates(int centerX, int centerZ, int radius)
    {
        var seen = new HashSet<(int X, int Z)>();
        for (int i = 0; i < 20; i++)
        {
            double angle = random.NextDouble() * Math.PI * 2;
            double distance = Math.Sqrt(random.NextDouble()) * radius;
            var point = (centerX + (int)(Math.Cos(angle) * distance), centerZ + (int)(Math.Sin(angle) * distance));
            if (WithinWorld(point.Item1, point.Item2) && seen.Add(point)) yield return point;
        }
        foreach (int distance in new[] { 0, Math.Max(1, radius / 2), radius })
        for (int sample = 0; sample < (distance == 0 ? 1 : 8); sample++)
        {
            double angle = Math.PI * 2 * sample / 8;
            var point = (centerX + (int)(Math.Cos(angle) * distance), centerZ + (int)(Math.Sin(angle) * distance));
            if (WithinWorld(point.Item1, point.Item2) && seen.Add(point)) yield return point;
        }
    }

    private IEnumerable<(int X, int Z)> NearbyCandidates(int cx, int cz)
    {
        var seen = new HashSet<(int X, int Z)>();
        if (WithinWorld(cx, cz) && seen.Add((cx, cz))) yield return (cx, cz);
        for (int i = 0; i < 20; i++)
        {
            var point = (cx + random.Next(-15, 16), cz + random.Next(-15, 16));
            if (WithinWorld(point.Item1, point.Item2) && seen.Add(point)) yield return point;
        }
    }

    private IEnumerable<TerritoryCell> MainTerritorySurface(TribeRecord tribe) =>
        tribe.Sites.Where(s => s.Dimension == tribe.Dimension).SelectMany(s => s.Surface());
    private bool IsReincarnationOutside(TribeRecord tribe, int x, int z)
    {
        if (tribe.Dimension != 0 || !WithinWorld(x, z)) return false;
        var floor = MainTerritorySurface(tribe).ToArray();
        if (floor.Length == 0) return false;
        double distance = floor.Min(p => Math.Sqrt(Math.Pow(x - p.X, 2) + Math.Pow(z - p.Z, 2)));
        var blocks = sapi!.World.BlockAccessor;
        int y = blocks.GetTerrainMapheightAt(new BlockPos(x, 0, z)) + 1;
        return distance > 0 && distance <= config.Respawn.ReincarnationOutsideRange
            && !tribeState.Tribes.Any(t => WithinTerritory(t, x + .5, y, z + .5, tribe.Dimension));
    }
    private IEnumerable<(int X, int Z)> ReincarnationCandidates(TribeRecord tribe)
    {
        if (tribe.Dimension != 0) yield break;
        var surface = MainTerritorySurface(tribe).ToArray();
        if (surface.Length == 0) yield break;
        var footprint = surface.Select(p => (p.X, p.Z)).ToHashSet();
        var edge = surface.Where(p => !footprint.Contains((p.X + 1, p.Z)) || !footprint.Contains((p.X - 1, p.Z))
            || !footprint.Contains((p.X, p.Z + 1)) || !footprint.Contains((p.X, p.Z - 1))).ToArray();
        var seen = new HashSet<(int, int)>();
        for (int i = 0; i < 96 && edge.Length > 0; i++)
        {
            var p = edge[i % edge.Length]; double angle = i * Math.PI * 2 / 16;
            double distance = Math.Max(1, config.Respawn.ReincarnationOutsideRange * (1 + i % 3) / 3.0);
            var point = (p.X + (int)Math.Round(Math.Cos(angle) * distance), p.Z + (int)Math.Round(Math.Sin(angle) * distance));
            if (seen.Add(point) && WithinWorld(point.Item1, point.Item2) && !footprint.Contains(point)) yield return point;
        }
    }

    private int? SafeLandingY(int x, int z)
    {
        var blocks = sapi!.World.BlockAccessor;
        int surfaceY = blocks.GetTerrainMapheightAt(new BlockPos(x, 0, z));
        if (surfaceY <= 1 || surfaceY >= sapi.WorldManager.MapSizeY - 3) return null;
        if (!blocks.IsSideSolid(x, surfaceY, z, BlockFacing.UP)) return null;

        var ground = new BlockPos(x, surfaceY, z);
        var feet = new BlockPos(x, surfaceY + 1, z);
        var head = new BlockPos(x, surfaceY + 2, z);
        if (blocks.GetBlock(ground, 2).IsLiquid() || blocks.GetBlock(feet, 2).IsLiquid() || blocks.GetBlock(head, 2).IsLiquid()) return null;
        if (blocks.GetBlock(feet).Replaceable < 6000 || blocks.GetBlock(head).Replaceable < 6000) return null;
        return surfaceY + 1;
    }

    private void FindSafeLanding(IEnumerable<(int X, int Z)> candidates, Func<bool> active,
        Action<int, int, int> onFound, Action onFailed, System.Func<int, int, bool>? accept = null)
    {
        const int size = GlobalConstants.ChunkSize;
        // Keep the first (random or requested) column first. Check all its candidates
        // while it is resident, without requesting it again for another nearby point.
        var columns = candidates.GroupBy(p => (X: p.X / size, Z: p.Z / size)).GetEnumerator();
        void TryNext()
        {
            if (!active()) { columns.Dispose(); return; }
            if (!columns.MoveNext()) { columns.Dispose(); onFailed(); return; }
            var group = columns.Current;
            var (cx, cz) = group.Key;
            void CheckColumn()
            {
                if (!active()) { columns.Dispose(); return; }
                foreach (var (x, z) in group)
                {
                    int? y;
                    try
                    {
                        y = SafeLandingY(x, z);
                        if (!y.HasValue || (accept != null && !accept(x, z))) continue;
                    }
                    catch (Exception ex)
                    {
                        sapi!.Logger.Warning("Seraph Civilization Simulation rejected spawn candidate ({0},{1}): {2}", x, z, ex.Message);
                        continue;
                    }
                    columns.Dispose();
                    onFound(x, y.Value, z);
                    return;
                }
                TryNext();
            }
            if (accept == null)
            {
                RequestLandingColumn((cx, cz), active, CheckColumn, TryNext);
                return;
            }
            // Reincarnation has its own session and territory revalidation.
            try { LoadColumn(cx * size, cz * size, CheckColumn); }
            catch (Exception ex)
            {
                sapi!.Logger.Warning("Seraph Civilization Simulation could not load spawn column ({0},{1}): {2}", cx, cz, ex.Message);
                TryNext();
            }
        }
        TryNext();
    }

    private void AssignAndTeleport(IServerPlayer player, int? fixedCluster = null, int? nearX = null, int? nearZ = null)
    {
        if (!clustersReady || state.Clusters.Count == 0 || player.Entity == null || !readyPlayers.Contains(player.PlayerUID)) return;
        string uid = player.PlayerUID;
        pendingSequentialAssignments.Remove(uid);
        int index = fixedCluster ?? ChooseCluster();
        var center = state.Clusters[index];
        long order = 0;
        if (!fixedCluster.HasValue && config.Clusters.AssignmentMode == ClusterAssignmentMode.Sequential)
        {
            order = ++nextAssignmentOrder;
            pendingSequentialAssignments[uid] = (index, order);
        }
        var candidates = nearX.HasValue && nearZ.HasValue
            ? NearbyCandidates(nearX.Value, nearZ.Value)
            : SpawnCandidates(center.X, center.Z, config.Clusters.ClusterRadius);
        long startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        TeleportToCluster(player, index, candidates, (x, y, z) =>
        {
            player.SetSpawnPosition(new PlayerSpawnPos(x, y, z));
            bool firstAssignment = !state.PlayerAssignments.TryGetValue(uid, out int previous);
            if (!firstAssignment && previous != index && state.ClusterPlayerCounts.ContainsKey(previous))
                state.ClusterPlayerCounts[previous]--;
            if (firstAssignment || previous != index)
                state.ClusterPlayerCounts[index] = state.ClusterPlayerCounts.GetValueOrDefault(index) + 1;
            state.PlayerAssignments[uid] = index;
            if (order > lastCommittedAssignmentOrder)
            {
                CommitClusterAssignment(index, fixedCluster.HasValue);
                lastCommittedAssignmentOrder = order;
            }
            SaveClusterState();
            if (firstAssignment)
                ClusterMessages.Send(player, "join", index, config.Clusters.ClusterRadius, state.ClusterPlayerCounts[index]);
            else ClusterMessages.Send(player, "landed", index);
            if (guidanceOffers.ContainsKey(uid)) SendGuidance(player);
            sapi!.Logger.Notification("Seraph Civilization Simulation assigned {0} to cluster #{1} in {2:0.0}s.",
                player.PlayerName, index, System.Diagnostics.Stopwatch.GetElapsedTime(startedAt).TotalSeconds);
        });
    }

    private void TeleportToCluster(IServerPlayer player, int index, IEnumerable<(int X, int Z)> candidates,
        Action<int, int, int>? landed)
    {
        string uid = player.PlayerUID;
        var entity = player.Entity;
        if (teleportTimeouts.Remove(uid, out long timer)) sapi!.Event.UnregisterCallback(timer);
        var token = pendingSpawns[uid] = Guid.NewGuid();
        bool Active()
        {
            if (disposed || !pendingSpawns.TryGetValue(uid, out var current) || current != token) return false;
            if (readyPlayers.Contains(uid) && player.Entity == entity) return true;
            InvalidatePendingSpawn(uid);
            return false;
        }
        void Failed(Exception? error = null)
        {
            if (!Active()) return;
            InvalidatePendingSpawn(uid);
            sapi!.Logger.Warning("Seraph Civilization Simulation could not land {0} at cluster #{1}: {2}",
                player.PlayerName, index, error?.Message ?? "no safe landing");
            ClusterMessages.Send(player, error == null ? "err-no-safe-spawn" : "err-arrival");
        }
        void Teleport(int x, int y, int z)
        {
            try
            {
                teleportTimeouts[uid] = sapi!.Event.RegisterCallback(_ => Failed(new TimeoutException("Teleport callback timed out.")), ClusterCallbackTimeoutMs);
                entity.TeleportToDouble(x + .5, y, z + .5, () =>
                {
                    if (!Active()) return;
                    InvalidatePendingSpawn(uid);
                    entity.Pos.Motion.Set(0, 0, 0);
                    try { landed?.Invoke(x, y, z); }
                    catch (Exception ex) { sapi!.Logger.Error("Seraph Civilization Simulation landing failed for {0}: {1}", player.PlayerName, ex); }
                });
            }
            catch (Exception ex) { Failed(ex); }
        }
        try
        {
            ProtectClusterArrival(player);
            if (landed != null) ClusterMessages.Send(player, "assigning", index);
            FindSafeLanding(candidates, Active, Teleport, () => Failed());
        }
        catch (Exception ex) { Failed(ex); }
    }

    private int ChooseCluster()
    {
        if (config.Clusters.AssignmentMode == ClusterAssignmentMode.Random) return random.Next(state.Clusters.Count);
        if (config.Clusters.AssignmentMode == ClusterAssignmentMode.Balanced) return Enumerable.Range(0, state.Clusters.Count).OrderBy(i => state.ClusterPlayerCounts.GetValueOrDefault(i)).First();
        int index = Math.Clamp(state.CurrentActiveIndex, 0, state.Clusters.Count - 1);
        int count = state.CurrentClusterPlayerCount;
        foreach (var pending in pendingSequentialAssignments.Values.Where(p => p.Order > lastCommittedAssignmentOrder).OrderBy(p => p.Order))
        {
            if (pending.Index == index) count++;
            else { index = pending.Index; count = 1; }
        }
        return count >= config.Clusters.MaxPlayersPerCluster
            ? (index + 1) % state.Clusters.Count : index;
    }

    private void CommitClusterAssignment(int index, bool fixedCluster)
    {
        if (fixedCluster || config.Clusters.AssignmentMode != ClusterAssignmentMode.Sequential) return;
        if (state.CurrentActiveIndex == index) state.CurrentClusterPlayerCount++;
        else
        {
            state.CurrentActiveIndex = index;
            state.CurrentClusterPlayerCount = 1;
        }
    }

    private void RebuildClusterCounts()
    {
        state.ClusterPlayerCounts = Enumerable.Range(0, state.Clusters.Count).ToDictionary(i => i, _ => 0);
        foreach (int index in state.PlayerAssignments.Values) if (state.ClusterPlayerCounts.ContainsKey(index)) state.ClusterPlayerCounts[index]++;
    }

    public ClusterViewPacket BuildClusterView()
    {
        var spawn = sapi!.World.DefaultSpawnPosition.AsBlockPos;
        var online = sapi.World.AllOnlinePlayers.Select(p => p.PlayerUID).ToHashSet();
        var names = sapi.PlayerData.PlayerDataByUid;
        var view = new ClusterViewPacket { WorldSpawnX = spawn.X, WorldSpawnZ = spawn.Z };
        string mode = config.Clusters.AssignmentMode.ToString();
        foreach (var point in state.Clusters)
        {
            int index = view.Clusters.Count;
            view.Clusters.Add(new ClusterViewItem
            {
                Index = index, X = point.X, Y = point.Y, Z = point.Z, Radius = config.Clusters.ClusterRadius,
                Capacity = config.Clusters.MaxPlayersPerCluster, AssignmentMode = mode,
                Active = index == state.CurrentActiveIndex && config.Clusters.AssignmentMode == ClusterAssignmentMode.Sequential
            });
        }
        foreach (var (uid, index) in state.PlayerAssignments)
        {
            if ((uint)index >= view.Clusters.Count) continue;
            var item = view.Clusters[index];
            item.PlayerCount++;
            if (online.Contains(uid)) item.OnlineCount++;
            item.Players.Add(names.TryGetValue(uid, out var data) ? data.LastKnownPlayername : uid);
        }
        foreach (var item in view.Clusters) item.Players.Sort();
        return view;
    }

    private TextCommandResult ClusterInfo(IServerPlayer? player)
    {
        if (player == null) return TextCommandResult.Error(ClusterMessages.For(Lang.CurrentLocale, "err-only-player"));
        string language = player.LanguageCode;
        if (!state.PlayerAssignments.TryGetValue(player.PlayerUID, out int i))
            return TextCommandResult.Success(string.Join("\n", ClusterMessages.For(language, "info-title"),
                ClusterMessages.For(language, "info-total", state.Clusters.Count), ClusterMessages.For(language, "info-unassigned")));
        return TextCommandResult.Success(string.Join("\n", ClusterMessages.For(language, "info-title"),
            ClusterMessages.For(language, "info-assigned", i), ClusterMessages.For(language, "info-range", config.Clusters.ClusterRadius),
            ClusterMessages.For(language, "info-count", state.ClusterPlayerCounts.GetValueOrDefault(i))));
    }

    private TextCommandResult HandleClusterCommand(string action, CmdArgs words, IServerPlayer? caller, string language)
    {
        string L(string key, params object[] args) => ClusterMessages.For(language, key, args);
        if (action is "list" or "infoall")
        {
            if (state.Clusters.Count == 0) return TextCommandResult.Error(L("err-no-clusters"));
            var view = BuildClusterView();
            if (action == "list") return TextCommandResult.Success(L("list-title", view.Clusters.Count) + "\n" +
                string.Join("\n", view.Clusters.Select(p => L("list-line", p.Index, p.X - view.WorldSpawnX, p.Z - view.WorldSpawnZ, p.X, p.Y, p.Z))));
            var lines = new List<string>
            {
                L("infoall-title"), L("infoall-mode", config.Clusters.AssignmentMode), L("infoall-ready", clustersReady),
                L("infoall-total", view.Clusters.Count), L("infoall-radius", config.Clusters.ClusterRadius),
                L("infoall-capacity", config.Clusters.MaxPlayersPerCluster), L("infoall-count", state.PlayerAssignments.Count)
            };
            lines.AddRange(view.Clusters.Select(p => L("infoall-line", p.Index, p.X - view.WorldSpawnX, p.Z - view.WorldSpawnZ,
                p.X, p.Y, p.Z, p.PlayerCount, p.OnlineCount, p.Active ? L("infoall-marker") : "")));
            if (config.Clusters.AssignmentMode == ClusterAssignmentMode.Sequential)
                lines.Add(L("infoall-current", state.CurrentClusterPlayerCount, config.Clusters.MaxPlayersPerCluster));
            return TextCommandResult.Success(string.Join("\n", lines));
        }
        if (action == "who")
        {
            string name = words.PopWord("");
            if (string.IsNullOrWhiteSpace(name)) return TextCommandResult.Error(L("err-no-name"));
            var online = FindOnline(name);
            string? uid = online?.PlayerUID ?? sapi!.PlayerData.GetPlayerDataByLastKnownName(name)?.PlayerUID;
            if (uid == null) return TextCommandResult.Error(L("err-not-found", name));
            return TextCommandResult.Success(state.PlayerAssignments.TryGetValue(uid, out int i)
                ? L("who-result", name, L(online == null ? "who-offline" : "who-online"), i, state.ClusterPlayerCounts.GetValueOrDefault(i))
                : L("who-unassigned", name));
        }
        if (action == "tp")
        {
            if (caller == null) return TextCommandResult.Error(L("err-only-player"));
            if (!int.TryParse(words.PopWord(""), out int index) || index < 0 || index >= state.Clusters.Count)
                return TextCommandResult.Error(L("err-range", state.Clusters.Count - 1));
            var point = state.Clusters[index];
            if (!readyPlayers.Contains(caller.PlayerUID) || caller.Entity == null || pendingSpawns.ContainsKey(caller.PlayerUID))
                return TextCommandResult.Error(L("err-not-ready"));
            TeleportToCluster(caller, index, SpawnCandidates(point.X, point.Z, config.Clusters.ClusterRadius), null);
            var origin = sapi!.World.DefaultSpawnPosition.AsBlockPos;
            return TextCommandResult.Success(L("tp-teleporting", index, point.X - origin.X, point.Z - origin.Z));
        }
        if (!config.Clusters.Enabled || !clustersReady) return TextCommandResult.Error(L("err-not-ready"));
        if (action == "assign")
        {
            var target = FindOnline(words.PopWord("")); var friend = FindOnline(words.PopWord(""));
            if (target == null || friend == null || target == friend || !state.PlayerAssignments.TryGetValue(friend.PlayerUID, out int index)) return TextCommandResult.Error(L("err-friend"));
            var spawn = friend.GetSpawnPosition(false);
            if (spawn == null) return TextCommandResult.Error(L("err-friend-spawn"));
            AssignAndTeleport(target, index, (int)spawn.X, (int)spawn.Z);
            var origin = sapi!.World.DefaultSpawnPosition.AsBlockPos;
            return TextCommandResult.Success(L("assign-teleporting", target.PlayerName, friend.PlayerName, index, (int)spawn.X - origin.X, (int)spawn.Z - origin.Z));
        }
        if (action == "reset")
        {
            var target = FindOnline(words.PopWord(""));
            if (target == null) return TextCommandResult.Error(L("err-player-offline"));
            if (!state.PlayerAssignments.ContainsKey(target.PlayerUID)) return TextCommandResult.Success(L("reset-no-record", target.PlayerName));
            AssignAndTeleport(target); return TextCommandResult.Success(L("reset-done", target.PlayerName));
        }
        if (action == "resetall")
        {
            int previous = state.PlayerAssignments.Count;
            state.PlayerAssignments.Clear(); CancelClusterArrivals(); state.CurrentActiveIndex = 0; state.CurrentClusterPlayerCount = 0;
            RebuildClusterCounts(); SaveClusterState();
            foreach (var p in sapi!.World.AllOnlinePlayers.OfType<IServerPlayer>()) AssignIfNeeded(p);
            return TextCommandResult.Success(L("resetall-done", previous));
        }
        if (action == "reroll")
        {
            if (generating) return TextCommandResult.Error(L("err-generating"));
            if (config.Clusters.ManualClusters.Count > 0) return TextCommandResult.Error(L("err-manual"));
            if (!GenerateClusters(true)) return TextCommandResult.Error(L("err-superflat"));
            return TextCommandResult.Success(L("reroll-started"));
        }
        return TextCommandResult.Error("未知出生聚落命令。");
    }
}
