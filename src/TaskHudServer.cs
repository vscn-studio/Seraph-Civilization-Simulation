using ProtoBuf;
using Vintagestory.API.Server;

namespace SeraphCivilizationSimulation;

/// <summary>Server main thread API. Use a mod-prefixed ID and an item or block asset code.
/// Progress is absolute. Each provider restores its own tasks when a player reconnects.</summary>
public interface ITaskHud
{
    bool RegisterTask(IServerPlayer player, string id, string title, string iconCode, int target, int progress = 0);
    bool UpdateTask(IServerPlayer player, string id, int progress);
    bool CompleteTask(IServerPlayer player, string id);
    bool RemoveTask(IServerPlayer player, string id);
}

[ProtoContract]
internal sealed class TaskHudPacket
{
    [ProtoMember(1)] public List<TaskHudRow> Rows { get; set; } = [];
}

[ProtoContract]
internal sealed record TaskHudRow
{
    [ProtoMember(1)] public string Id { get; init; } = "";
    [ProtoMember(2)] public string Title { get; init; } = "";
    [ProtoMember(3)] public string IconCode { get; init; } = "";
    [ProtoMember(4)] public int Progress { get; init; }
    [ProtoMember(5)] public int Target { get; init; }
    [ProtoMember(6)] public bool Harvest { get; init; }
    public bool Completed => Progress >= Target;
}

// Most recently changed tasks appear first. Batch multi-block harvests and send
// an empty snapshot when the last row disappears.
internal sealed class PlayerTaskBoard(IServerPlayer player)
{
    internal readonly List<TaskHudRow> Rows = [];
    private readonly Dictionary<string, long> expires = [];
    private bool dirty;
    internal IServerPlayer Player => player;

    internal bool Set(TaskHudRow row, long now)
    {
        int index = Rows.FindIndex(r => r.Id == row.Id);
        if (index >= 0 && Rows[index] == row) return false;
        if (index >= 0) Rows.RemoveAt(index);
        Rows.Insert(0, row);
        if (row.Completed) expires[row.Id] = now + 4000;
        else expires.Remove(row.Id);
        dirty = true;
        return true;
    }

    internal bool Remove(string id)
    {
        if (Rows.RemoveAll(row => row.Id == id) == 0) return false;
        expires.Remove(id);
        dirty = true;
        return true;
    }

    internal TaskHudPacket? Flush(long now)
    {
        foreach (var (id, deadline) in expires)
            if (now >= deadline) Remove(id);
        if (!dirty) return null;
        dirty = false;
        return new() { Rows = [.. Rows] };
    }
}

public sealed partial class VscnCivilizationModSystem : ITaskHud
{
    private readonly Dictionary<string, PlayerTaskBoard> taskBoards = [];
    private long taskListener;
    public ITaskHud Tasks => this;

    private PlayerTaskBoard Board(IServerPlayer player)
    {
        if (!taskBoards.TryGetValue(player.PlayerUID, out var board))
            taskBoards[player.PlayerUID] = board = new(player);
        return board;
    }

    private void FlushTasks(float dt)
    {
        long now = Environment.TickCount64;
        if (now >= nextHarvestScan || harvestChanged)
        {
            bool scan = now >= nextHarvestScan;
            if (scan) nextHarvestScan = now + 1000;
            harvestChanged = false;
            RefreshHarvestTasks(scan, now);
        }
        foreach (var (uid, board) in taskBoards)
        {
            if (readyPlayers.Contains(uid) && board.Flush(now) is { } packet)
                channel!.SendPacket(packet, board.Player);
        }
    }

    private static bool ProviderId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160
        && !id.StartsWith(HarvestPrefix, StringComparison.Ordinal);

    public bool RegisterTask(IServerPlayer player, string id, string title, string iconCode, int target, int progress = 0)
    {
        if (disposed || sapi == null || !ProviderId(id) || string.IsNullOrWhiteSpace(title) || title.Length > 200
            || string.IsNullOrWhiteSpace(iconCode) || iconCode.Length > 256 || target <= 0 || progress < 0) return false;
        var board = Board(player);
        if (board.Rows.Any(row => row.Id == id)) return false;
        return board.Set(new() { Id = id, Title = title, IconCode = iconCode, Target = target,
            Progress = Math.Min(target, progress) }, Environment.TickCount64);
    }

    public bool UpdateTask(IServerPlayer player, string id, int progress)
    {
        if (disposed || !ProviderId(id) || progress < 0 || !taskBoards.TryGetValue(player.PlayerUID, out var board)
            || board.Rows.Find(row => row.Id == id) is not { Completed: false } task) return false;
        return board.Set(task with { Progress = Math.Min(task.Target, progress) }, Environment.TickCount64);
    }

    public bool CompleteTask(IServerPlayer player, string id) => UpdateTask(player, id, int.MaxValue);

    public bool RemoveTask(IServerPlayer player, string id) => ProviderId(id)
        && taskBoards.TryGetValue(player.PlayerUID, out var board) && board.Remove(id);
}
