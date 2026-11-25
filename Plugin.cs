using System;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Data;
using BbEeArchipelagoMod.Runtime;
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

        // Must run before the game's account-path resolution reads anything. This
        // issue only snapshots the mode; #71 installs the actual path hooks.
        ApMode.Initialize(Configuration);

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
    }

    public override bool Unload()
    {
        ApLog.Info("Core", "unloading plugin");
        ApRuntimeHost.Shutdown();
        Host = null;
        return true;
    }

    private static string PathForLog(string path)
        => string.IsNullOrEmpty(path) ? "<unset>" : path;
}
