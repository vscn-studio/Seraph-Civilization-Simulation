using HarmonyLib;
using SeraphCivilizationSimulation;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

internal static class MountedPrintChecks
{
    internal static void Run(Item native, Item pencil, Action<bool, string> check)
    {
        string material = native.LastCodePart();
        int size = material == "papyrus" ? 12 : 16;
        double width = size / 16d;
        var blank = new ItemBlankMap { ItemId = 231, Code = new("vsscsmod:blankmap-" + material) };
        var block = new BlockMountedMap { BlockId = 13, Code = new("vsscsmod:mountedmap-" + material), CollisionBoxes = [],
            EntityClass = "VsscsMountedMap" };
        var cells = new Dictionary<BlockPos, BlockEntityMountedMap>();
        var air = new Block { Replaceable = 10000 };
        var floor = new Block { BlockId = 24 };
        var actor = new EntityPlayer();
        var slot = new DummySlot(new ItemStack(blank));
        var bar = new InventoryGeneric(12, "hotbar", "print", null, (_, _) => new DummySlot());
        var returned = new List<ItemStack>();
        var manager = Proxy.Make<IPlayerInventoryManager>((m, a) =>
        {
            if (m.Name == "TryGiveItemstack") { returned.Add((ItemStack)a![0]!); return true; }
            return m.Name switch { "get_ActiveHotbarSlot" => slot, "GetHotbarInventory" => bar, _ => null };
        });
        BlockSelection? selection = null;
        var data = Proxy.Make<IWorldPlayerData>((m, a) => m.Name == "get_CurrentGameMode" ? EnumGameMode.Survival : null);
        var player = Proxy.Make<IServerPlayer>((m, a) => m.Name switch
        {
            "get_Entity" => actor, "get_WorldData" => data, "get_InventoryManager" => manager,
            "get_CurrentBlockSelection" => selection, "get_LanguageCode" => "en", _ => null
        });
        BlockPos? denied = null;
        var claims = Proxy.Make<ILandClaimAPI>((m, a) => m.Name == "TryAccess" ? !Equals(denied, a![1]) : null);
        var accessor = Proxy.Make<IBlockAccessor>((m, a) =>
        {
            if (m.Name == "IsValidPos") return true;
            if (m.Name == "GetBlock" && a![0] is BlockPos pos)
            {
                if (a.Length > 1 && Equals(a[1], BlockLayersAccess.Fluid)) return air;
                if (pos.Y == 10) return floor;
                return cells.ContainsKey(pos) ? block : air;
            }
            if (m.Name == "GetBlockEntity") return cells.GetValueOrDefault((BlockPos)a![0]!);
            if (m.Name == "SetBlock")
            {
                var cell = (BlockPos)a![1]!;
                if ((int)a[0]! == 0) block.OnBlockRemoved(actor.World, cell);
                else cells.Add(cell, new BlockEntityMountedMap { Block = block, Pos = cell });
            }
            if (m.Name == "RemoveBlockEntity") cells.Remove((BlockPos)a![0]!);
            return null;
        });
        actor.World = Proxy.Make<IWorldAccessor>((m, a) => m.Name switch
        {
            "get_Side" => EnumAppSide.Server, "PlayerByUid" => player, "get_BlockAccessor" => accessor,
            "GetBlock" => block, "GetItem" when blank.Code.Equals(a![0]) => blank,
            "GetItem" when native.Code.Equals(a![0]) => native, "get_Claims" => claims, _ => null
        });
        actor.Pos.SetPos(11, 12, 12);
        var api = Proxy.Make<ICoreAPI>((m, a) => m.Name switch
        { "get_World" => actor.World, "get_Side" => EnumAppSide.Server, _ => null });
        AccessTools.Field(typeof(Block), "api").SetValue(block, api);

        var anchor = new BlockPos(11, 11, 12, 0);
        BlockSelection Hit(double x, double z)
        {
            int dx = (int)Math.Floor(x), dz = (int)Math.Floor(z);
            var pos = anchor.AddCopy(dx, 0, dz);
            var hit = new Vec3d(x-dx, 1d/64, z-dz);
            var boxes = block.GetSelectionBoxes(accessor, pos);
            int index = Array.FindIndex(boxes, b => b.X1 < hit.X && b.X2 > hit.X && b.Z1 < hit.Z && b.Z2 > hit.Z);
            if (index < 0) throw new Exception($"No mounted paper at {x},{z}.");
            return new BlockSelection { Position = pos, HitPosition = hit, Face = BlockFacing.UP, SelectionBoxIndex = index };
        }
        List<MountedPaper> Owners() => cells.Values.SelectMany(c => c.Parts.Where(p => p.Anchor.Equals(c.Pos))).ToList();
        void Place(BlockSelection hit)
        {
            actor.Controls.CtrlKey = true; actor.Controls.ShiftKey = false;
            slot.Itemstack = new ItemStack(blank);
            var handling = EnumHandHandling.NotHandled;
            blank.OnHeldInteractStart(slot, actor, hit, null!, true, ref handling);
            check(slot.Empty, "A contiguous blank must consume one sheet, including shared cells.");
        }
        Place(new BlockSelection { Position = anchor.DownCopy(), HitPosition = new Vec3d(0,1,0), Face = BlockFacing.UP });
        actor.Pos.Yaw = MathF.PI / 2;
        Place(Hit(width-.01, .3));
        Place(Hit(.3, width-.01));
        actor.Pos.Yaw = 0;
        var origin = Owners()[0];
        check(Owners().All(p => p.Sheet.Forward == origin.Sheet.Forward), "Continuing from a new heading must preserve the established paper direction.");
        check(Owners().Count == 3 && PaperPrint.Covered(accessor, origin, size/2, size/2, size).Count == 1,
            "Edge-only contact must not spend durability on adjacent sheets.");
        var source = new ItemStack(native);
        source.Attributes.SetInt("mapPositionX", 342);
        source.Attributes.SetInt("mapPositionZ", 14);
        source.Attributes.SetFloat("mapRotation", 1.23f);
        source.Attributes.SetBytes("waypoints", [9, 1]);
        source.Attributes.SetBytes(MapDrawingDocument.Attribute, [2, 6]);
        string before = ImmersiveMapCompatibility.Fingerprint(source);
        void Copy(BlockSelection? destination = null)
        {
            slot.Itemstack = source;
            actor.Controls.CtrlKey = false; actor.Controls.ShiftKey = true;
            var hit = destination ?? Hit(width-.02, width-.02);
            selection = hit;
            var handling = EnumHandHandling.NotHandled;
            native.OnHeldInteractStart(slot, actor, hit, null!, true, ref handling);
            native.OnHeldInteractStart(slot, actor, hit, null!, false, ref handling);
            native.OnHeldInteractStep(.2f, slot, actor, hit, null!);
            check(handling == EnumHandHandling.PreventDefault && slot.Itemstack == source, "Copy must suppress native redraw and retain the held original.");
        }
        Copy();
        check(Owners().All(p => p.Print == null), "Copy requires a real charcoal pencil.");
        var pen = bar[11].Itemstack = new ItemStack(pencil);
        int Durability() => pencil.GetRemainingDurability(pen);
        pencil.SetDurability(pen, 2);
        Copy();
        check(Durability() == 2 && Owners().All(p => p.Print == null), "Do not partially draw with insufficient durability.");
        pencil.SetDurability(pen, 30);
        denied = anchor.AddCopy(1,0,0);
        Copy();
        check(Durability() == 30 && Owners().All(p => p.Print == null), "One denied sheet must cancel the entire print.");
        denied = null;
        source.Attributes.SetString("mapLockedBy", "other");
        Copy();
        check(Durability() == 30 && Owners().All(p => p.Print == null), "Locked source maps cannot be copied.");
        source.Attributes.RemoveAttribute("mapLockedBy");
        Copy();
        check(Durability() == 27 && Owners().All(p => p.Print != null), "One 3-sheet print must cost exactly three durability.");
        Place(Hit(width+.3, width-.01));
        check(Owners().Count == 4 && Owners().Count(p => p.Print == null) == 1, "Adding paper must not reveal cropped ink for free.");
        Copy();
        check(Durability() == 23 && Owners().All(p => p.Print != null), "Reprint on the completed rectangle must charge all four sheets.");
        Copy();
        check(Durability() == 19 && ImmersiveMapCompatibility.Fingerprint(source) == before, "Repeated identical copies must charge again and preserve source data.");
        foreach (var (pos, cell) in cells.ToArray())
        {
            var tree = new TreeAttribute(); cell.ToTreeAttributes(tree);
            var loaded = new BlockEntityMountedMap { Block = block };
            loaded.FromTreeAttributes(tree, actor.World);
            cells[pos] = loaded;
        }
        check(Owners().Count == 4 && Owners().Select(p => p.Print!.Id).Distinct().Count() == 1,
            "All fragments of a paid stroke must survive reloading.");
        var a = MountedPaper.Find(accessor, Hit(.2, .2))!.Print!;
        var b = MountedPaper.Find(accessor, Hit(width+.2, .2))!.Print!;
        float[] rotated = [.2f,.3f,.7f,.5f,.6f,.9f,.1f,.7f];
        var left = PrintMesh.Quad(a, size, 0, rotated);
        var right = PrintMesh.Quad(b, size, 0, rotated);
        check(Math.Abs(a.CenterX - (size/2 - .32)) < .0001 && Math.Abs(a.CenterY - (size/2 - .32)) < .0001
            && Math.Abs(left.Uv[2]-right.Uv[0]) < .0001 && Math.Abs(left.Uv[3]-right.Uv[1]) < .0001
            && left.xyz[3] == 1 && right.xyz[0] == -1, "A rotated map must join exactly at the seam and stay centered at the crosshair.");
        selection = Hit(.2, .2);
        actor.Controls.CtrlKey = true;
        block.OnBlockBroken(actor.World, selection.Position, player);
        check(Owners().Count == 3 && returned.Single().Item == native
            && ImmersiveMapCompatibility.Fingerprint(returned.Single()) == before, "Only the selected sheet returns as a drawn map with all original data.");
        Place(Hit(width+.01, .3));
        check(Owners().Count == 4 && Owners().Count(p => p.Print == null) == 1, "A replaced blank must stay blank.");

        var wallAnchor = anchor.UpCopy();
        var wallSheet = MountedMap.At(BlockFacing.NORTH, new Vec3d(.5, .5, .01), 0, size)!;
        var wallPaper = new MountedPaper(wallAnchor, wallSheet, material, Guid.NewGuid().ToString("N"));
        foreach (var pos in wallSheet.Cells(wallAnchor))
            cells[pos] = new BlockEntityMountedMap { Block = block, Pos = pos, Parts = [wallPaper] };
        var wallHit = new BlockSelection { Position = wallAnchor, Face = BlockFacing.NORTH,
            HitPosition = new Vec3d(.5, .5, 1.01), SelectionBoxIndex = 0 };
        check(MountedPaper.Find(accessor, wallHit)?.Same(wallPaper) == true,
            "A wall ray hit must resolve the sheet behind its thin wall-plane selection box.");
        Copy(wallHit);
        check(wallPaper.Print != null && Durability() < 19,
            $"Shift + right-click must copy map data onto a wall-mounted blank (print={wallPaper.Print != null}, durability={Durability()}).");
    }
}
