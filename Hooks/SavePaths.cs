using System;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.Saves;
using HarmonyLib;
using NOAH.Asset;

namespace BbEeArchipelagoMod.Hooks;

/// <summary>
/// Installs the two account-writable-path prefixes that move the save tree under
/// <c>Ap/&lt;seed&gt;/</c> (discovery 06 §3.3). The patch is installed at
/// <see cref="Plugin.Load"/>, before <c>TsConfigDataManager.Start</c> resolves
/// <c>PlayerData</c> and <c>Save/CloudData</c>; both methods must be patched or the
/// active archive leaks between namespaces.
/// </summary>
public static class SavePaths
{
    private static Harmony? _harmony;

    public static bool IsInstalled => _harmony != null;

    public static bool Install()
    {
        if (_harmony != null)
            return true;

        var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID + ".save-paths");

        try
        {
            var tryGet = AccessTools.Method(
                typeof(AssetManagerBase),
                nameof(AssetManagerBase.TryGetAccountWritablePath));
            var tryMake = AccessTools.Method(
                typeof(AssetManagerBase),
                nameof(AssetManagerBase.TryMakeAccountWritablePath));

            if (tryGet == null || tryMake == null)
            {
                ApLog.Error(
                    "Save",
                    "a save-path method is missing on NOAH.Asset.AssetManagerBase " +
                    $"(TryGet={tryGet != null}, TryMake={tryMake != null}); " +
                    "the game build is not supported.");
                return false;
            }

            _harmony = harmony;
            harmony.Patch(tryGet, prefix: new HarmonyMethod(typeof(SavePaths), nameof(TryGetPrefix)));
            harmony.Patch(tryMake, prefix: new HarmonyMethod(typeof(SavePaths), nameof(TryMakePrefix)));

            ApLog.Info("Save", "account writable-path hooks installed (TryGet + TryMake).");
            return true;
        }
        catch (Exception exception)
        {
            ApLog.Exception("Save", "failed to install the account writable-path hooks", exception);

            try
            {
                harmony.UnpatchSelf();
            }
            catch
            {
                // Best effort; a partial patch must not be considered installed.
            }

            _harmony = null;
            return false;
        }
    }

    public static void Uninstall()
    {
        var harmony = _harmony;
        if (harmony == null)
            return;

        try
        {
            harmony.UnpatchSelf();
            ApLog.Info("Save", "account writable-path hooks removed.");
        }
        catch (Exception exception)
        {
            ApLog.Exception("Save", "failed to remove the account writable-path hooks", exception);
        }
        finally
        {
            _harmony = null;
        }
    }

    // HarmonyX/IL2CPP validated shape (discovery 06 §3.3): rewrite the first argument
    // and let the original method keep its success/failure semantics.
    private static void TryGetPrefix(ref string __0) => Rewrite(ref __0);

    private static void TryMakePrefix(ref string __0) => Rewrite(ref __0);

    private static void Rewrite(ref string relativePath)
    {
        try
        {
            relativePath = ApSavePaths.Rewrite(relativePath);
        }
        catch (Exception exception)
        {
            // Never let a path-rewrite bug break the game's save IO.
            ApLog.RateLimited(
                "save-rewrite",
                TimeSpan.FromSeconds(30),
                "Save",
                $"path rewrite failed; using the original key: {exception.GetType().Name}: {exception.Message}");
        }
    }
}
