using Vintagestory.API.Client;
using SeraphCivilizationSimulation;

internal static class TerritoryRendererChecks
{
    public static void Run(Action<bool, string> check)
    {
        var volume = new TribeBoundaryView { RegionId = "room", Revision = 7, X = 32, Y = 96, Z = 32,
            Cells = [new() { X = 33, Y = 100, Z = 33, Length = 2 }] };
        var building = TerritoryRenderer.BuildBuildingMeshData(volume, true);
        check(building.GetMode() == EnumDrawMode.Triangles && building.IndicesCount == 10 * 6
            && building.Indices.Take(building.IndicesCount).All(i => i >= 0 && i < building.VerticesCount), "Two adjacent cells should have ten exposed faces.");
        for (int i = 0; i < building.VerticesCount; i++)
            check(building.xyz[i * 3] is >= 1 and <= 3 && building.xyz[i * 3 + 1] is >= 4 and <= 5
                && building.xyz[i * 3 + 2] is >= 1 and <= 2, "Building outline must preserve actual voxel height and chunk-relative coordinates.");
        using (var stream = new MemoryStream())
        {
            ProtoBuf.Serializer.Serialize(stream, new CivilizationSnapshotPacket { Boundaries = [volume],
                Regions = [new() { Id = "room", Dimension = 1, Revision = 7 }], TerritoryArea = 2, TerritoryBudget = 384, HasMainHall = true });
            stream.Position = 0; var received = ProtoBuf.Serializer.Deserialize<CivilizationSnapshotPacket>(stream);
            check(received.Boundaries.Single().Cells.Single().Length == 2 && received.Regions.Single().Dimension == 1
                && received.HasMainHall && received.TerritoryBudget == 384, "Building territory protocol lost geometry or budget.");
        }
        var tribe = new TribeRecord { X = 10000000, Y = 110, Z = -10000000 };
        FixedTerritoryRules.Apply(tribe);
        var edges = VscnCivilizationModSystem.FixedTerritoryEdges(tribe, 384);
        var boundary = new TribeBoundaryView { X = tribe.X, Z = tribe.Z, RegionId = "own:fixed",
            Edges = [edges[0], edges[2], edges[1], edges[3]] };
        var walls = TerritoryRenderer.BuildBuildingMeshData(boundary, true);
        check(walls.GetMode() == EnumDrawMode.Triangles && walls.IndicesCount > 0 && walls.IndicesCount % 3 == 0
            && walls.Indices.Take(walls.IndicesCount).All(i => i >= 0 && i < walls.VerticesCount),
            "Fixed territory must use indexed surfaces without vertical lines.");
        var vertices = Enumerable.Range(0, walls.VerticesCount)
            .Select(i => (X: walls.xyz[3*i], Y: walls.xyz[3*i+1], Z: walls.xyz[3*i+2], Alpha: walls.Rgba[4*i+3])).ToArray();
        check(vertices.All(v => Math.Abs(v.X) <= 8 && Math.Abs(v.Z) <= 8 && v.Y is >= 100 and <= 383 && v.Alpha is > 0 and < 255)
            && vertices.Any(v => v.Y == 383) && vertices.Any(v => v.Y == 100)
            && vertices.Any(v => v.Y is > 110 and < 111 && v.Alpha > 150) && vertices.Any(v => v.Alpha < 60),
            "Translucent walls must retain the given vertical extent and a brighter surface border.");
        var rim = vertices.Where(v => v.Y == 100).GroupBy(v => (v.X, v.Z)).ToArray();
        check(rim.Length > 12 && rim.All(group => group.Count() == 2)
            && rim.Any(group => group.Key.X is > 7.6f and < 8 && group.Key.Z is > 7.6f and < 8)
            && rim.All(group => Math.Abs(group.Key.X) < 8 || Math.Abs(group.Key.Z) < 8),
            "Shuffled edges must form a closed, rounded perimeter even at large world coordinates.");
        foreach (int radius in new[] { 1, 50, 1000 })
        {
            var mesh = TerritoryRenderer.BuildBoundaryMeshData(radius, true);
            check(mesh.GetMode() == EnumDrawMode.Triangles && mesh.IndicesCount > 0 && mesh.IndicesCount % 3 == 0,
                "Circular territory ranges must use triangle surfaces.");
            check(mesh.Indices.Take(mesh.IndicesCount).All(index => index >= 0 && index < mesh.VerticesCount),
                "Territory boundary indices must stay inside the generated mesh.");
            for (int i = 0; i < mesh.VerticesCount; i++)
            {
                float x = mesh.xyz[i * 3];
                float y = mesh.xyz[i * 3 + 1];
                float z = mesh.xyz[i * 3 + 2];
                double radiusError = Math.Abs((double)x * x + (double)z * z - (double)radius * radius);
                check(float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z)
                    && Math.Abs(x) <= radius + 0.01 && Math.Abs(z) <= radius + 0.01
                    && radiusError <= Math.Max(0.05, radius * 0.002) && y is >= 0 and <= 10,
                    "Territory boundary geometry must be finite, lie on the configured circle and use the expected height.");
            }
        }

        var own = TerritoryRenderer.BuildBoundaryMeshData(50, true);
        check(own.Rgba.AsSpan(0, 4).SequenceEqual(new byte[] { 55, 220, 85, 180 }),
            "The shader must receive green RGBA for own territory.");
        var other = TerritoryRenderer.BuildBoundaryMeshData(50, false);
        check(other.Rgba.AsSpan(0, 4).SequenceEqual(new byte[] { 235, 70, 70, 180 }),
            "The shader must receive red RGBA for other territory.");
        check(TerritoryRenderer.GetBoundarySegmentCount(50) is >= 24 and <= 512
            && TerritoryRenderer.GetBoundarySegmentCount(1000) == 512,
            "Territory boundary geometry must retain a small-radius detail floor and cap large-radius mesh complexity.");
    }
}
