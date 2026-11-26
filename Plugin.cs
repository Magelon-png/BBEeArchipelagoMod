using System;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Data;
using BbEeArchipelagoMod.Hooks;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.Saves;
using BbEeArchipelagoMod.UI;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace BbEeArchipelagoMod;

/// <summary>
/// Production plugin entry point. Configuration and the static AP mode snapshot are
/// read first, before the game resolves account paths; the Unity-side work lives in
/// <see cref="ApRuntimeHost"/>.
/// </summary>
[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BasePlugin
{
    internal static new ManualLogSource Log = null!;

    public static Plugin Instance { get; private set; } = null!;
    public static ApConfig Configuration { get; private set; } = null!;
    public static ApRuntimeHost? Host { get; private set; }
    public static ApUiHost? UiHost { get; private set; }

    public override void Load()
    {
        Instance = this;
        Log = base.Log;

        ApLog.Initialize(Log);
        ApPaths.Initialize();

        Configuration = new ApConfig(Config);

        ApLog.Info("Core", $"loading {ApVersion.Describe()}");
        ApLog.Info("Core", $"plugin directory={ApPaths.PluginDirectory}");
        ApLog.Info("Core", $"config file={PathForLog(Configuration.File.ConfigFilePath)}");
        ApLog.Info("Core", Configuration.Summary());
        ApDataFiles.VerifyEmbedded();

        // Must run before the game's account-path resolution reads anything. The mode
        // decides whether save IO is redirected; the hooks below implement the rewrite.
        ApMode.Initialize(Configuration);

        // Installs the Ap/<seed>/ namespace decision and then the two account-path
        // prefixes. Both must be in place before TsConfigDataManager.Start.
        ApSaveIsolation.Initialize();
        if (!SavePaths.Install() && ApMode.IsArmed)
        {
            ApSaveIsolation.NotifyHookUnavailable(
                "the account writable-path hooks could not be installed; AP saves cannot " +
                "be isolated and no AP state may be applied");
        }

        ApRuntimeHost.Configure(Configuration);

        try
        {
            Host = AddComponent<ApRuntimeHost>();
            if (Host == null)
            {
                ApLog.Error("Core", "ApRuntimeHost creation returned null; the mod is inert.");
                return;
            }

            // The BepInEx manager object is not guaranteed to survive a scene change;
            // the validated POC pattern makes the host root persistent explicitly.
            UnityEngine.Object.DontDestroyOnLoad(Host.gameObject);
            ApLog.Info("Core", $"runtime host created ({Host.GetInstanceID()}).");
        }
        catch (Exception exception)
        {
            ApLog.Exception("Core", "ApRuntimeHost creation failed; the mod is inert", exception);
        }

        // The display-only UI is a separate persistent component. It waits for
        // GameGlobal/UIManager/TMP before building, so it is safe to add here.
        try
        {
            UiHost = AddComponent<ApUiHost>();
            if (UiHost == null)
            {
                ApLog.Error("UI", "ApUiHost creation returned null; the in-game UI is unavailable.");
            }
            else
            {
                UnityEngine.Object.DontDestroyOnLoad(UiHost.gameObject);
                ApLog.Info("Core", $"UI host created ({UiHost.GetInstanceID()}).");
            }
        }
        catch (Exception exception)
        {
            UiHost = null;
            ApLog.Exception("UI", "ApUiHost creation failed; the in-game UI is unavailable", exception);
        }

        // Preserve the #69 diagnostics fallback if the UI host could not be created.
        if (UiHost == null && ApHotkeys.TryParse(Configuration.Hotkey.Value, out var fallbackKey))
        {
            ApHotkeys.Register(
                "core.diagnostics",
                fallbackKey,
                () => ApDiagnostics.LogSummary("hotkey"),
                ApGuards.NotBlockedByModal);
        }
    }

    public override bool Unload()
    {
        ApLog.Info("Core", "unloading plugin");
        SavePaths.Uninstall();
        ApSaveIsolation.Shutdown();
        ApUiHost.Shutdown();
        ApRuntimeHost.Shutdown();
        Host = null;
        UiHost = null;
        return true;
    }

    private static string PathForLog(string path)
        => string.IsNullOrEmpty(path) ? "<unset>" : path;
}
