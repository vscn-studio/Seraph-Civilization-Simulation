using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationSimulation;

public sealed partial class VscnCivilizationModSystem
{
    internal const string ClusterWaiting = "vsscsClusterWaiting";
    private const int ClusterCallbackTimeoutMs = 60000;
    private readonly Dictionary<string, (EntityPlayer Entity, Vec3d Anchor)> clusterWaits = [];
    private readonly Dictionary<string, long> teleportTimeouts = [];

    private void PrepareClusterArrival(IServerPlayer player)
    {
        if (player.Entity is not { } entity) return;
        // Watched attributes can be restored from a previous server session.
        InvalidatePendingSpawn(player.PlayerUID);
        entity.WatchedAttributes.SetBool(ClusterWaiting, false);
        if (config.Clusters.Enabled && (clustersReady || generating) && entity.Alive
            && !state.PlayerAssignments.ContainsKey(player.PlayerUID) && tribeState.FindMember(player.PlayerUID) == null)
            ProtectClusterArrival(player);
    }

    private void ProtectClusterArrival(IServerPlayer player)
    {
        var entity = player.Entity;
        if (clusterWaits.TryGetValue(player.PlayerUID, out var wait) && wait.Entity == entity) return;
        ReleaseClusterArrival(player.PlayerUID);
        clusterWaits[player.PlayerUID] = (entity, entity.Pos.XYZ);
        entity.WatchedAttributes.SetBool(ClusterWaiting, true);
        StopMovement(entity);
    }

    internal static void StopMovement(EntityPlayer player)
    {
        player.Controls?.StopAllMovement();
        player.ServerControls?.StopAllMovement();
        player.Pos.Motion.Set(0, 0, 0);
        player.PositionBeforeFalling.Set(player.Pos.X, player.Pos.Y, player.Pos.Z);
    }

    internal void HoldClusterArrival(EntityPlayer player)
    {
        if (clusterWaits.Count == 0 || player.PlayerUID is not { } uid
            || !clusterWaits.TryGetValue(uid, out var wait) || wait.Entity != player) return;
        player.Pos.SetPos(wait.Anchor);
        StopMovement(player);
    }

    private void ReleaseClusterArrival(string uid)
    {
        if (teleportTimeouts.Remove(uid, out long timer)) sapi!.Event.UnregisterCallback(timer);
        if (clusterWaits.Remove(uid, out var wait))
            wait.Entity.WatchedAttributes.SetBool(ClusterWaiting, false);
    }

    private void CancelClusterArrivals()
    {
        foreach (string uid in clusterWaits.Keys.ToArray()) ReleaseClusterArrival(uid);
        pendingSpawns.Clear();
        pendingSequentialAssignments.Clear();
    }
}

public sealed partial class VscnClientModSystem
{
    // Skip local movement prediction, including gravity, while the server holds the player.
    private static bool BeforeClusterPhysics(EntityBehaviorPlayerPhysics __instance)
    {
        if (__instance.entity is not EntityPlayer player
            || !player.WatchedAttributes.GetBool(VscnCivilizationModSystem.ClusterWaiting)) return true;
        VscnCivilizationModSystem.StopMovement(player);
        return false;
    }
}
