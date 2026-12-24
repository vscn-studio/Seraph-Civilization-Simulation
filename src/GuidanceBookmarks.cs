using Vintagestory.API.Client;

namespace SeraphCivilizationSimulation;

// Local reading position only. The server remains the sole authority on naming.
internal sealed record GuidancePosition(string Page, int Revealed);

internal sealed class GuidanceBookmarks
{
    private const string FileName = "SeraphCivilizationDialogue.json";
    private readonly ICoreClientAPI api;
    private readonly string? key;
    private readonly Dictionary<string, GuidancePosition> positions = new();
    internal GuidancePosition? Current => key == null ? null : positions.GetValueOrDefault(key);

    internal GuidanceBookmarks(ICoreClientAPI api)
    {
        this.api = api;
        string? world = api.World.SavegameIdentifier;
        string? player = api.World.Player?.PlayerUID;
        if (string.IsNullOrEmpty(world) || string.IsNullOrEmpty(player)) return;
        key = world + "/" + player;
        try { positions = api.LoadModConfig<Dictionary<string, GuidancePosition>>(FileName) ?? new(); }
        catch (Exception ex) { api.Logger.Warning("Could not read conversation progress: {0}", ex.Message); }
    }

    internal void Save(GuidancePosition? position)
    {
        if (key == null || Current == position) return;
        if (position == null) positions.Remove(key);
        else positions[key] = position;
        try { api.StoreModConfig(positions, FileName); }
        catch (Exception ex) { api.Logger.Warning("Could not save conversation progress: {0}", ex.Message); }
    }
}
