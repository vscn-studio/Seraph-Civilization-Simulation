using System.IO.Compression;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeraphCivilizationSimulation;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.Client;
using Vintagestory.Client.NoObf;
using Vintagestory.Common;
using Vintagestory.ModDb;

internal static class LampRegistrationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const string name = "VsscpLampItem";
        var registry = new ClassRegistry();
        var classes = new ClassRegistryAPI(null!, registry);
        bool enabled = true, channelReady = true, fail = false;
        int registrations = 0, errors = 0;
        var logger = Proxy.Make<ILogger>((method, _) => { if (method.Name == "Error") errors++; return null; });
        var mods = Proxy.Make<IModLoader>((method, args) => method.Name == "IsModEnabled"
            && enabled && (string)args![0]! is "vsscsmod" or "shipwright");
        var channel = Proxy.Make<INetworkChannel>((_, _) => null);
        var network = Proxy.Make<INetworkAPI>((method, args) => channelReady && method.Name == "GetChannel"
            && (string)args![0]! == "vsscsmod.channel" ? channel : null);
        var api = Proxy.Make<ICoreAPI>((method, args) =>
        {
            if (method.Name == "RegisterItemClass")
            {
                registrations++;
                if (fail) throw new InvalidOperationException("Simulated registry failure");
                registry.RegisterItemClass((string)args![0]!, (Type)args[1]!);
            }
            return method.Name switch
            {
                "get_ClassRegistry" => classes, "get_Logger" => logger, "get_Side" => EnumAppSide.Client,
                "get_ModLoader" => mods, "get_Network" => network, _ => null
            };
        });
        new PackLightingSystem().Start(api);
        check(registry.CreateItem(name) is FuelLampItem && typeof(FuelLampItem).Assembly.GetName().Name == "vsscsmod",
            "The native item factory must resolve the legacy name without Candela.");
        List<ModId> required = [new() { Id = "vsscsmod", RequiredOnClient = true }];
        check(ClientModRestartGuard.CheckJoin(api, required) == null && registrations == 1, "Valid registration was repeated.");
        registry.ItemClassToTypeMapping.Remove(name);
        enabled = false;
        check(ClientModRestartGuard.CheckJoin(api, []) == null && ClientModRestartGuard.CheckJoin(api, required) == "vsscsmod",
            "Missing client assembly must block only servers that require it.");
        enabled = true;
        channelReady = false;
        check(ClientModRestartGuard.CheckJoin(api, required) == "vsscsmod.channel" && registrations == 1, "Missing channel was ignored.");
        var clientNetwork = Proxy.Make<IClientNetworkAPI>((_, _) => null);
        new VscnClientModSystem().StartClientSide(Proxy.Make<ICoreClientAPI>((m, _) => m.Name switch
        {
            "get_Network" => clientNetwork, "get_Logger" => logger, _ => null
        }));
        check(errors == 1, "Missing channel must stop client initialization with a diagnostic.");
        channelReady = true;
        fail = true;
        check(ClientModRestartGuard.CheckJoin(api, required) == name && errors == 2, "Registration exception did not block joining.");
        fail = false;
        check(ClientModRestartGuard.CheckJoin(api, required) == null && registry.CreateItem(name) is FuelLampItem,
            "Missing item registration was not restored before sync.");
        registry.RegisterItemClass(name, typeof(Item));
        check(ClientModRestartGuard.CheckJoin(api, required) == name && registry.GetItemClass(name) == typeof(Item),
            "Conflicting registration was overwritten or allowed.");
        var ship = new Asset(new AssetLocation("shipwright:itemtypes/attachments/shiplantern.json")) { Data = "{}"u8.ToArray() };
        var assets = Proxy.Make<IAssetManager>((m, a) => m.Name == "TryGet" && ship.Location.Equals(a![0]) ? ship : null);
        var serverMods = Proxy.Make<IModLoader>((m, a) => m.Name == "IsModEnabled" && (string)a![0]! is "candela" or "shipwright");
        var server = Proxy.Make<ICoreAPI>((m, _) => m.Name switch
        {
            "get_ClassRegistry" => classes, "get_Logger" => logger, "get_Side" => EnumAppSide.Server,
            "get_Assets" => assets, "get_ModLoader" => serverMods, _ => null
        });
        new PackLightingAssets().AssetsLoaded(server);
        check(ship.ToText() == "{}", "Server published a lamp class with a conflicting registration.");
        registry.RegisterItemClass(name, typeof(FuelLampItem));
        new PackLightingAssets().AssetsLoaded(server);
        check(ship.ToText().Contains(name), "Valid ship lamp patch was skipped.");
        CheckRestart(check);
        Console.WriteLine("Lamp class, server asset, client join and restart checks passed.");
    }

    private static void CheckRestart(Action<bool, string> check)
    {
        var logger = Proxy.Make<ILogger>((m, args) =>
        {
            if (m.Name == "Error") throw new Exception(string.Format((string)args![0]!, (object[])args[1]!));
            return null;
        });
        ClientModRestartGuard.Install(logger);
        ClientModRestartGuard.Install(logger);
        foreach (var method in new[] { AccessTools.Method(typeof(ScreenManager), nameof(ScreenManager.StartGame)),
            AccessTools.Method(typeof(ModDbUtil), nameof(ModDbUtil.DownloadModAsync)),
            AccessTools.Method(typeof(ClientMain), nameof(ClientMain.SendRequestJoin)) })
            check(Harmony.GetPatchInfo(method)?.Owners.Count(id => id == "vsscsmod.clientrestart") == 1, "Client guard missing or repeated.");
        check(AccessTools.Method(typeof(ScreenManager), "OfferRestart") != null, "Game restart dialog missing.");
        var restart = AccessTools.Field(typeof(ClientModRestartGuard), "restartRequired");
        var directory = Directory.CreateTempSubdirectory("vsscsmod-lamps-");
        try
        {
            Exception? Download(string file, Exception? error = null) =>
                ClientModRestartGuard.CheckDownload(Task.FromResult(error), directory.FullName, file, logger).GetAwaiter().GetResult();
            var failure = new IOException();
            check(Download("mod.dll", failure) == failure && !(bool)restart.GetValue(null)!, "Failed download triggered restart.");
            using (var zip = ZipFile.Open(Path.Combine(directory.FullName, "assets.zip"), ZipArchiveMode.Create))
                zip.CreateEntry("assets/example.json");
            check(Download("assets.zip") == null && !(bool)restart.GetValue(null)!, "Asset update triggered restart.");
            using (var zip = ZipFile.Open(Path.Combine(directory.FullName, "mod.zip"), ZipArchiveMode.Create))
                zip.CreateEntry("lib/vsscsmod.DLL");
            check(Download("mod.zip") == null && (bool)restart.GetValue(null)!, "DLL update allowed hot reconnect.");
            var screen = (ScreenManager)RuntimeHelpers.GetUninitializedObject(typeof(ScreenManager));
            for (int i = 0; i < 2; i++)
            {
                screen.StartGame(false, null!, null!);
                check(ScreenManager.MainThreadTasks.TryDequeue(out var dialog) && dialog.Method.Name.Contains("OfferRestart"),
                    "Reconnect should queue the native restart dialog every time until process exit.");
            }
        }
        finally
        {
            directory.Delete(true);
            restart.SetValue(null, false);
        }
    }
}
