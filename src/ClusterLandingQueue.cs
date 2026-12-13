using Vintagestory.API.Config;

namespace SeraphCivilizationSimulation;

public sealed partial class VscnCivilizationModSystem
{
    private sealed record LandingRequest(Func<bool> Active, Action Loaded, Action Failed);
    private readonly Dictionary<(int X, int Z), List<LandingRequest>> landingColumns = [];
    private readonly Queue<(int X, int Z)> queuedColumns = [];
    private int loadingColumns;
    private bool pumpingColumns;

    // All queue mutations run on the server thread. A busy login wave shares at
    // most two priority column loads, plus the single background layout search.
    private void RequestLandingColumn((int X, int Z) column, Func<bool> active, Action loaded, Action failed)
    {
        if (!landingColumns.TryGetValue(column, out var requests))
        {
            landingColumns[column] = requests = [];
            queuedColumns.Enqueue(column);
        }
        requests.Add(new(active, loaded, failed));
        PumpLandingColumns();
    }

    private void PumpLandingColumns()
    {
        if (pumpingColumns || disposed) return;
        pumpingColumns = true;
        try
        {
            while (loadingColumns < 2 && queuedColumns.TryDequeue(out var column))
            {
                var requests = landingColumns[column];
                if (!requests.Any(r => r.Active()))
                {
                    landingColumns.Remove(column);
                    continue;
                }
                loadingColumns++;
                long timeout = 0;
                void Complete(bool loaded)
                {
                    if (disposed || !landingColumns.TryGetValue(column, out var current) || current != requests) return;
                    if (timeout != 0) sapi!.Event.UnregisterCallback(timeout);
                    landingColumns.Remove(column);
                    loadingColumns--;
                    try
                    {
                        foreach (var request in requests)
                            if (request.Active()) (loaded ? request.Loaded : request.Failed)();
                    }
                    finally { PumpLandingColumns(); }
                }
                try
                {
                    timeout = sapi!.Event.RegisterCallback(_ => Complete(false), ClusterCallbackTimeoutMs);
                    LoadColumn(column.X * GlobalConstants.ChunkSize, column.Z * GlobalConstants.ChunkSize, () => Complete(true));
                }
                catch (Exception ex)
                {
                    sapi!.Logger.Warning("Seraph Civilization Simulation could not load spawn column {0}: {1}", column, ex.Message);
                    Complete(false);
                }
            }
        }
        finally { pumpingColumns = false; }
    }
}
