using System.IO.Compression;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.Client;
using Vintagestory.Client.NoObf;
using Vintagestory.ModDb;

namespace SeraphCivilizationSimulation;

internal static class ClientModRestartGuard
{
    // The download screen runs after world disposal. Keep only process state, never a world or API.
    private static readonly Harmony Patches = new("vsscsmod.clientrestart");
    private static bool installed;
    private static volatile bool restartRequired;

    internal static void Install(ILogger logger)
    {
        if (installed) return;
        try
        {
            Patches.Patch(AccessTools.Method(typeof(ClientMain), nameof(ClientMain.SendRequestJoin)),
                prefix: new HarmonyMethod(typeof(ClientModRestartGuard), nameof(BeforeJoin)));
            Patches.Patch(AccessTools.Method(typeof(ScreenManager), nameof(ScreenManager.StartGame)),
                prefix: new HarmonyMethod(typeof(ClientModRestartGuard), nameof(BeforeStartGame)));
            Patches.Patch(AccessTools.Method(typeof(ModDbUtil), nameof(ModDbUtil.DownloadModAsync)),
                postfix: new HarmonyMethod(typeof(ClientModRestartGuard), nameof(AfterDownload)));
            installed = true;
        }
        catch (Exception ex)
        {
            Patches.UnpatchAll(Patches.Id);
            logger.Error("[vsscsmod] Could not install client restart checks. Restart after updating DLLs. {0}", ex);
        }
    }

    private static void AfterDownload(ref Task<Exception?> __result, ICoreAPI ___api, string ___installPath, string fileName)
    {
        if (___api.Side == EnumAppSide.Client)
            __result = CheckDownload(__result, ___installPath, fileName, ___api.Logger);
    }

    // The native download screen enables Join as soon as the returned tasks finish.
    internal static async Task<Exception?> CheckDownload(Task<Exception?> download, string directory, string fileName, ILogger logger)
    {
        var error = await download.ConfigureAwait(false);
        if (error != null || restartRequired) return error;
        try
        {
            if (fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(Path.Combine(directory, fileName));
                if (!zip.Entries.Any(entry => entry.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))) return null;
            }
            else if (!fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return null;
            restartRequired = true;
            logger.Notification("[vsscsmod] Downloaded {0} with DLLs. A full client restart is required.", fileName);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            logger.Warning("[vsscsmod] Could not inspect downloaded mod {0}. {1}", fileName, ex.Message);
            return ex;
        }
        return null;
    }

    private static bool BeforeStartGame(ScreenManager __instance)
    {
        if (!restartRequired) return true;
        var message = Lang.CurrentLocale.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? "已下载含 DLL 的模组。请完全退出游戏，重新启动后再进入世界。"
            : "A mod containing DLLs was downloaded. Exit the game completely and restart before joining.";
        AccessTools.Method(typeof(ScreenManager), "OfferRestart").Invoke(__instance, [message]);
        return false;
    }

    // The server sends class names immediately after RequestJoin, before PlayerJoin can intervene.
    private static bool BeforeJoin(ClientMain __instance, List<ModId>? ___ServerMods)
    {
        if (__instance.IsSingleplayer || ___ServerMods == null) return true;
        var failure = CheckJoin(__instance.api, ___ServerMods);
        if (failure == null) return true;
        __instance.Logger.Error("[vsscsmod] Join cancelled before asset sync. Missing or invalid registration: {0}", failure);
        __instance.exitReason = "vsscsmod registration failed";
        __instance.disconnectReason = Lang.CurrentLocale.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? $"模组加载失败（{failure}）。请完全退出游戏并重新启动。若仍失败，请检查重复安装的模组。"
            : $"Mod loading failed ({failure}). Exit the game completely and restart. If this persists, check for duplicate mods.";
        __instance.DestroyGameSession(true, EnumExitMode.SoftExit);
        return false;
    }

    internal static string? CheckJoin(ICoreAPI api, List<ModId> serverMods)
    {
        if (!serverMods.Any(mod => mod.RequiredOnClient && mod.Id == "vsscsmod")) return null;
        if (!api.ModLoader.IsModEnabled("vsscsmod")) return "vsscsmod";
        if (api.Network.GetChannel(VscnCivilizationModSystem.ChannelName) == null) return VscnCivilizationModSystem.ChannelName;
        return PackLightingSystem.EnsureLampItem(api) ? null : PackLightingSystem.LampItemClass;
    }
}
