using HarmonyLib;
using SeraphCivilizationSimulation;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

internal static class BlankMapChecks
{
    public static void Drawing(Item native, Item pencil, Action<bool, string> check)
    {
        var blank = new ItemBlankMap { Code = new("vsscsmod:blankmap-" + native.LastCodePart()), ItemId = 112 };
        var world = Proxy.Make<IWorldAccessor>((m, a) => m.Name switch
        {
            "get_Side" => EnumAppSide.Server,
            "GetItem" when native.Code.Equals(a![0]) => native,
            _ => null
        });
        var artist = new EntityAgent { World = world, LeftHandItemSlot = new DummySlot() };
        artist.Pos.SetPos(45, 67, 89);
        var slot = new DummySlot(new ItemStack(blank));
        var old = new DummySlot(new ItemStack(native));
        var handling = EnumHandHandling.NotHandled;
        var other = (Item)Activator.CreateInstance(pencil.GetType())!;
        other.Code = new("other:charcoal-pencil");
        foreach (var tool in new Item?[] { null, other })
        {
            artist.LeftHandItemSlot.Itemstack = tool == null ? null : new ItemStack(tool);
            blank.OnHeldInteractStart(slot, artist, null!, null!, true, ref handling);
            native.OnHeldIdle(old, artist);
            ImmersiveMapCompatibility.Call(native, "DrawStroke", old.Itemstack, artist);
            check(slot.Itemstack!.Item == blank && !old.Itemstack!.Attributes.HasAttribute("mapRotation")
                && !old.Itemstack.Attributes.HasAttribute("mapPositionX")
                && ImmersiveMapCompatibility.Call(native, "CanRedraw", old.Itemstack, artist.LeftHandItemSlot) is false,
                "First use must reject empty hands and substitute drawing tools, including old stacks.");
        }
        var toolStack = artist.LeftHandItemSlot.Itemstack = new ItemStack(pencil);
        native.OnHeldIdle(old, artist);
        check(!old.Itemstack!.Attributes.HasAttribute("mapRotation"), "Holding a pencil must not auto-initialize paper.");
        blank.OnHeldInteractStart(slot, artist, null!, null!, true, ref handling);
        blank.OnHeldInteractStart(slot, artist, null!, null!, false, ref handling);
        native.OnHeldInteractStep(.2f, slot, artist, null!, null!);
        check(slot.Itemstack!.Item == native && slot.Itemstack.Attributes.HasAttribute("mapRotation")
            && slot.Itemstack.Attributes.GetInt("mapPositionX") == 45 && slot.Itemstack.Attributes.GetInt("mapPositionZ") == 89
            && pencil.GetRemainingDurability(toolStack) == 499, "Draw the correct material once at the holder's position.");
        native.OnHeldInteractStart(old, artist, null!, null!, true, ref handling);
        native.OnHeldInteractStep(.2f, old, artist, null!, null!);
        check(old.Itemstack.Attributes.HasAttribute("mapRotation") && old.Itemstack.Attributes.GetInt("mapPositionX") == 45
            && pencil.GetRemainingDurability(toolStack) == 498, "An old map must initialize with one native stroke.");
        UseSheet(native.LastCodePart(), check);
        UseSheet(native.LastCodePart(), check, native, pencil);
        MountedPrintChecks.Run(native, pencil, check);
    }

    public static void Placement(Action<bool, string> check)
    {
        var hit = new Vec3d(2.5 / 16, 11.5 / 16, 7.5 / 16);
        foreach (int size in new[] { 12, 16 })
        foreach (var face in BlockFacing.ALLFACES)
        foreach (int direction in Enumerable.Range(0, 4))
        {
            var sheet = MountedMap.At(face, hit, -direction * MathF.PI / 2, size)!;
            var b = sheet.Bounds;
            var matrix = MountedMapRenderer.ModelMatrix(sheet);
            var normal = face.Normali;
            var paperUp = face.IsHorizontal ? BlockFacing.UP.Normali : BlockFacing.HORIZONTALS[(direction + (face == BlockFacing.UP ? 0 : 2)) % 4].Normali;
            var right = new Vec3i(paperUp.Y * normal.Z - paperUp.Z * normal.Y, paperUp.Z * normal.X - paperUp.X * normal.Z, paperUp.X * normal.Y - paperUp.Y * normal.X);
            float half = size / 32f;
            check(matrix[0] == right.X * half && matrix[1] == right.Y * half && matrix[2] == right.Z * half
                && matrix[4] == -paperUp.X * half && matrix[5] == -paperUp.Y * half && matrix[6] == -paperUp.Z * half,
                $"The hand quad must read from top left to bottom right on {face} at heading {direction}.");
            int x = 2, y = 11, z = 7;
            if (face.IsHorizontal)
            {
                y += 1 - size;
                if (face == BlockFacing.NORTH) x += 1 - size;
                if (face == BlockFacing.EAST) z += 1 - size;
            }
            else
            {
                bool up = face == BlockFacing.UP;
                if (direction == 2 || direction == (up ? 1 : 3)) x += 1 - size;
                if (direction == 3 || direction == (up ? 2 : 0)) z += 1 - size;
            }
            var n = face.Normali;
            bool Axis(int normal, double target, int cell, float start, float length)
                => normal == 0 ? start * 16 == cell && length * 16 == size
                    : start == target - normal - (normal < 0 ? 1f / 64 : 0) && length == 1f / 64;
            check(Axis(n.X, hit.X, x, b.X1, b.XSize) && Axis(n.Y, hit.Y, y, b.Y1, b.YSize)
                && Axis(n.Z, hit.Z, z, b.Z1, b.ZSize), $"Incorrect top-left voxel for {face} at heading {direction}.");
        }
        var edge = MountedMap.At(BlockFacing.UP, new Vec3d(1, 1, 0), 0, 16)!.Bounds;
        check(edge.X1 == 15f / 16 && edge.X2 == 31f / 16 && edge.Z1 == 0 && edge.Z2 == 1 && edge.Y1 == 0,
            "A sheet on the last voxel must extend beyond the block without clipping or recentering.");
        check(MountedMap.At(BlockFacing.UP, new Vec3d(double.NaN, 1, 0), 0, 16) == null, "Reject invalid hit positions.");
        foreach (var material in new[] { "papyrus", "parchment" }) UseSheet(material, check);
    }

    private static void UseSheet(string material, Action<bool, string> check, Item? native = null, Item? pencil = null)
    {
        var actor = new EntityPlayer();
        var blank = new ItemBlankMap { Code = new("vsscsmod:blankmap-" + material), ItemId = 13 };
        var block = new BlockMountedMap { Code = new("vsscsmod:mountedmap-" + material), BlockId = 17,
            CollisionBoxes = [], EntityClass = "VsscsMountedMap" };
        var air = new Block { Replaceable = 10000 };
        var wall = new Block { BlockId = 11 };
        var support = new BlockPos(11, 10, 12, 0);
        var anchor = support.UpCopy();
        var far = anchor.AddCopy(1, 0, 1);
        var entities = new Dictionary<BlockPos, BlockEntityMountedMap>();
        var slot = new DummySlot(new ItemStack(native ?? blank));
        var original = slot.Itemstack!;
        var hotbar = new InventoryGeneric(12, "hotbar", "maptest", null);
        if (native != null)
        {
            original.Attributes.SetInt("mapPositionX", 34);
            original.Attributes.SetInt("mapPositionZ", 45);
            original.Attributes.SetFloat("mapRotation", 1.37f);
            original.Attributes.SetBytes("waypoints", [8, 5]);
            original.Attributes.SetString("mapName", "Test map");
            original.Attributes.SetBytes(MapDrawingDocument.Attribute, [1, 3, 5]);
            hotbar[11].Itemstack = new ItemStack(pencil!);
        }
        var returned = new List<ItemStack>();
        var manager = Proxy.Make<IPlayerInventoryManager>((m, a) =>
        {
            if (m.Name == "TryGiveItemstack") { returned.Add((ItemStack)a![0]!); return true; }
            return m.Name switch { "get_ActiveHotbarSlot" => slot, "GetHotbarInventory" => hotbar, _ => null };
        });
        var data = Proxy.Make<IWorldPlayerData>((m, a) => m.Name == "get_CurrentGameMode" ? EnumGameMode.Survival : null);
        var player = Proxy.Make<IServerPlayer>((m, a) => m.Name switch
        {
            "get_Entity" => actor, "get_WorldData" => data, "get_InventoryManager" => manager,
            "get_LanguageCode" => "en", _ => null
        });
        bool deny = true, occupied = false;
        var claims = Proxy.Make<ILandClaimAPI>((m, a) => m.Name == "TryAccess" ? !deny || !far.Equals(a![1]) : null);
        var accessor = Proxy.Make<IBlockAccessor>((m, a) =>
        {
            if (m.Name == "IsValidPos") return true;
            if (m.Name == "GetBlock" && a![0] is BlockPos pos)
            {
                if (pos.Equals(support) || occupied && pos.Equals(far)) return wall;
                return entities.ContainsKey(pos) ? block : air;
            }
            if (m.Name == "GetBlockEntity") return entities.GetValueOrDefault((BlockPos)a![0]!);
            if (m.Name == "SetBlock")
            {
                var cell = (BlockPos)a![1]!;
                if ((int)a[0]! == 0) block.OnBlockRemoved(actor.World, cell);
                else entities[cell] = new BlockEntityMountedMap { Block = block, Pos = cell };
            }
            if (m.Name == "RemoveBlockEntity") entities.Remove((BlockPos)a![0]!);
            return null;
        });
        actor.World = Proxy.Make<IWorldAccessor>((m, a) => m.Name switch
        {
            "get_Side" => EnumAppSide.Server, "PlayerByUid" => player, "get_BlockAccessor" => accessor,
            "GetBlock" => block, "GetItem" when blank.Code.Equals(a![0]) => blank,
            "GetItem" when native?.Code.Equals(a![0]) == true => native, "get_Claims" => claims, _ => null
        });
        actor.Pos.SetPos(11, 12, 12);
        var target = new BlockSelection { Position = support, Face = BlockFacing.UP, HitPosition = new Vec3d(.6, 1, .6) };
        void Place()
        {
            var handling = EnumHandHandling.NotHandled;
            original.Item.OnHeldInteractStart(slot, actor, target, null!, true, ref handling);
        }
        if (native == null) Place();
        check(!slot.Empty && entities.Count == 0, "An unmodified right click must not attach a sheet.");
        actor.Controls.CtrlKey = true;
        Place();
        check(!slot.Empty && entities.Count == 0, "Denying any crossed cell must preserve the sheet and all blocks.");
        deny = false; occupied = true; Place();
        check(!slot.Empty && entities.Count == 0, "An obstruction in the far corner must prevent placement.");
        occupied = false; Place();
        check(slot.Empty && entities.Count == 4 && target.Position.Equals(support), "One sheet must span four cells without changing the hit.");
        foreach (var (cell, entity) in entities.ToArray())
        {
            var saved = new TreeAttribute();
            entity.ToTreeAttributes(saved);
            var restored = new BlockEntityMountedMap { Block = block };
            restored.FromTreeAttributes(saved, actor.World);
            entities[cell] = restored;
            var box = block.GetSelectionBoxes(accessor, cell).Single();
            check(restored.Parts.Single().Anchor.Equals(anchor) && restored.Parts.Single().Sheet.Face == BlockFacing.UP
                && box.X1 + cell.X == 9f / 16 + anchor.X && box.XSize == (material == "papyrus" ? .75f : 1),
                "All parts must point to the same top-left voxel after reloading.");
        }
        var cube = CubeMeshUtil.GetCube(.5f, .5f, new Vec3f(.5f, .5f, .5f));
        var tesselator = Proxy.Make<ITesselatorManager>((m, a) => m.Name == "GetDefaultBlockMesh" ? cube : null);
        var client = Proxy.Make<ICoreClientAPI>((m, a) => m.Name == "get_TesselatorManager" ? tesselator : null);
        var meshes = new List<MeshData>();
        var pool = Proxy.Make<ITerrainMeshPool>((m, a) =>
        {
            if (m.Name == "AddMeshData") meshes.Add((MeshData)a![0]!);
            return null;
        });
        foreach (var entity in entities.Values)
        {
            entity.Api = client;
            check(entity.OnTesselation(pool, null!), "Suppress the default cube for every covered cell.");
        }
        var blankParts = entities[anchor].Parts;
        if (native == null)
        {
            var vertices = meshes.Single().xyz.Chunk(3).ToArray();
            float side = material == "papyrus" ? .75f : 1;
            check(vertices.Min(v => v[0]) == 9f / 16 && vertices.Max(v => v[0]) == 9f / 16 + side
                && vertices.Min(v => v[2]) == 9f / 16 && vertices.Max(v => v[2]) == 9f / 16 + side
                && vertices.Min(v => v[1]) == 0 && vertices.Max(v => v[1]) == 1f / 64,
                "The single blank sheet must match the targeted voxel, size and contact plane.");
            blankParts[0].Drawing = new TreeAttribute();
            meshes.Clear();
            check(entities[anchor].OnTesselation(pool, null!) && meshes.Count == 0,
                "Drawn paper must not render a second blank sheet beneath the native map layers.");
            blankParts[0].Drawing = null;
            blankParts[0].Print = new PaperPrint("test", material, new TreeAttribute(), blankParts[0].Sheet.Forward, 0, 0);
            check(entities[anchor].OnTesselation(pool, null!) && meshes.Count == 1,
                "Printed fragments must keep a blank paper background around clipped map data.");
            blankParts[0].Print = null;
        }
        else check(meshes.Count == 0,
            "A directly mounted map must render only its native terrain and marker layers.");
        var api = Proxy.Make<ICoreAPI>((m, a) => m.Name switch
        { "get_World" => actor.World, "get_Side" => EnumAppSide.Server, _ => null });
        AccessTools.Field(typeof(Block), "api").SetValue(block, api);
        foreach (var entity in entities.Values) entity.Api = api;
        var drop = block.GetDrops(actor.World, far, player).Single();
        check(drop.Item == original.Item && ImmersiveMapCompatibility.Fingerprint(drop) == ImmersiveMapCompatibility.Fingerprint(original),
            "Support loss must drop the exact paper, complete with rotation, markers and overlays.");
        if (native != null) CheckRenderer(actor, anchor, entities[anchor].Parts.Single().Sheet, drop, check);
        actor.Controls.CtrlKey = false;
        block.OnBlockBroken(actor.World, far, player);
        check(block.OnGettingBroken(player, target, slot, 1, .1f, 1) > 0 && entities.Count == 4 && returned.Count == 0,
            "Ordinary left-click must leave all four parts intact.");
        actor.Controls.CtrlKey = true;
        deny = true;
        block.OnBlockBroken(actor.World, far, player);
        check(entities.Count == 4 && returned.Count == 0, "Pickup must respect claim permissions.");
        deny = false;
        check(block.OnGettingBroken(player, target, slot, 1, .1f, 1) == 0, "Ctrl + left click must take the map immediately.");
        block.OnBlockBroken(actor.World, far, player);
        check(returned.Single().Item == original.Item
            && ImmersiveMapCompatibility.Fingerprint(returned.Single()) == ImmersiveMapCompatibility.Fingerprint(original),
            "Return exactly one original map from the far corner.");
        if (native != null) check(pencil!.GetRemainingDurability(actor.LeftHandItemSlot.Itemstack) == 500,
            "Mounting a drawn map must not spend pencil durability.");
        check(entities.Count == 0, "Removing a corner must remove the entire paper.");
    }

    private static void CheckRenderer(EntityPlayer actor, BlockPos anchor, MountedMap sheet, ItemStack paper, Action<bool, string> check)
    {
        var viewer = Proxy.Make<IClientPlayer>((m, a) => m.Name == "get_Entity" ? actor : null);
        var world = Proxy.Make<IClientWorldAccessor>((m, a) => m.Name == "get_Player" ? viewer : null);
        var events = Proxy.Make<IClientEventAPI>((m, a) => null);
        var api = Proxy.Make<ICoreClientAPI>((m, a) => m.Name switch
        { "get_World" => world, "get_Event" => events, _ => null });
        var field = AccessTools.Field(paper.Item.GetType(), "_renderSystem");
        var system = Activator.CreateInstance(field.FieldType)!;
        AccessTools.Field(system.GetType(), "_capi").SetValue(system, api);
        var previous = field.GetValue(paper.Item);
        try
        {
            field.SetValue(paper.Item, system);
            var normal = sheet.Face.Normali;
            actor.CameraPos.Set(anchor.X + .5 + normal.X * 2, anchor.InternalY + .5 + normal.Y * 2,
                anchor.Z + .5 + normal.Z * 2);
            using var renderer = new MountedMapRenderer(api, anchor, sheet, paper);
            renderer.OnRenderFrame(.01f, EnumRenderStage.Opaque);
            var state = ImmersiveMapCompatibility.Call(system, "GetOrCreateState", paper.Item, paper)!;
            check(ImmersiveMapCompatibility.Property(state, "RequestedRotation") is 1.37f
                && ImmersiveMapCompatibility.Property(state, "RequestedX") is 34
                && ImmersiveMapCompatibility.Property(state, "RequestedZ") is 45
                && ImmersiveMapCompatibility.Property(state, "RequestedWaypoints") is byte[] points
                && points.SequenceEqual(new byte[] { 8, 5 }), "Native renderer must use the held rotation, center and waypoint data.");
            var wall = MountedMap.At(BlockFacing.NORTH, new Vec3d(.5, .5, 1), 0, 16)!;
            using var wallRenderer = new MountedMapRenderer(api, anchor, wall, paper);
            var n = wall.Face.Normali;
            actor.CameraPos.Set(anchor.X + .5 + n.X * 2, anchor.InternalY + .5 + n.Y * 2,
                anchor.Z + .5 + n.Z * 2);
            wallRenderer.OnRenderFrame(.01f, EnumRenderStage.Opaque);
            check(ImmersiveMapCompatibility.Property(state, "RequestedRotation") is 1.37f,
                "A wall-mounted map must request its native data from the front-facing wall view.");
        }
        finally { field.SetValue(paper.Item, previous); }
    }
}
