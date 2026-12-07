using BbEeArchipelagoMod.Bootstrap;
using BbEeArchipelagoMod.Bosses;
using BbEeArchipelagoMod.Adoption;
using BbEeArchipelagoMod.Characters;
using BbEeArchipelagoMod.Clear;
using BbEeArchipelagoMod.Client;
using BbEeArchipelagoMod.Colours;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.DeathLink;
using BbEeArchipelagoMod.Difficulty;
#if BBEE_DIAGNOSTICS
using BbEeArchipelagoMod.Diagnostics;
#endif
using BbEeArchipelagoMod.Fillers;
using BbEeArchipelagoMod.Items;
using BbEeArchipelagoMod.Mind;
using BbEeArchipelagoMod.Potential;
using BbEeArchipelagoMod.Reborn;
using BbEeArchipelagoMod.Saves;
using BbEeArchipelagoMod.Tactics;
using BbEeArchipelagoMod.Traps;
using BbEeArchipelagoMod.UI;
using BbEeArchipelagoMod.Zones;
using UnityEngine.SceneManagement;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>One-line diagnostics shared by the F1 fallback hotkey and startup logs.</summary>
public static class ApDiagnostics
{
    public static void LogSummary(string reason)
    {
        string scene;
        try
        {
            scene = SceneManager.GetActiveScene().name;
        }
        catch
        {
            scene = "<unavailable>";
        }

        var js = ApRuntimeHost.JsLoader;
        ApLog.Info(
            "Diag",
            $"summary reason={reason} {ApVersion.Describe()} " +
            $"mode=enabled:{ApMode.Enabled} armed:{ApMode.IsArmed} " +
            $"seed={(string.IsNullOrEmpty(ApMode.Seed) ? "<unset>" : ApMode.Seed)} " +
            $"save={ApSaveIsolation.State} " +
            $"apDir={(string.IsNullOrEmpty(ApSaveIsolation.ApRoot) ? "<unset>" : ApSaveIsolation.ApRoot)} " +
            $"saveBlock={(string.IsNullOrEmpty(ApSaveIsolation.BlockReason) ? "none" : ApSaveIsolation.BlockReason)} " +
            $"jsFiles={js?.Count ?? 0} scene={scene} " +
            $"jsReady={ApJsBridge.IsReady} jsEnvs={ApJsBridge.InstalledEnvCount}/{ApJsBridge.KnownEnvCount} " +
            $"jsBlock={(string.IsNullOrEmpty(ApJsBridge.BlockingError) ? "none" : ApJsBridge.BlockingError)} " +
            $"lateInstall={ApJsBridge.LateInstall} events={ApEventBus.PendingCount} " +
            $"client={ApClient.Describe()} " +
            $"ledger={ApItemApplier.Describe()} " +
            $"adoption={ApAdoptionService.Describe()} " +
            $"characters={ApCharacterService.Describe()} " +
            $"colours={ApColoursWatcher.Describe()} " +
            $"bootstrap={ApBootstrapService.Describe()} " +
            $"difficulty={ApDifficultyService.Describe()} " +
            $"mind={ApMindWatcher.Describe()} " +
            $"potential={ApPotentialWatcher.Describe()} " +
            $"zones={ApZonesWatcher.Describe()} " +
            $"bosses={ApBossesWatcher.Describe()} " +
            $"tactics={ApTacticsWatcher.Describe()} " +
            $"tacticRarity={ApTacticRarityWatcher.Describe()} " +
            $"traps={ApTrapsWatcher.Describe()} " +
            $"fillers={ApFillerWatcher.Describe()} " +
            $"reborn={ApRebornWatcher.Describe()} " +
            $"deathlink={ApDeathLinkWatcher.Describe()} " +
            $"clear={ApClearWatcher.Describe()} " +
            $"progress={ApProgressService.Describe()} " +
#if BBEE_DIAGNOSTICS
            $"godmode={BreedGodMode.Describe()} " +
            $"rebornProbe={BreedRebornProbe.Describe()} " +
#endif
            $"saveLoaded={GameGate.IsSaveLoaded} " +
            $"breed={ApGuards.Describe(ApGuards.BreedRunProbe, nameof(ApGuards.BreedRunProbe))} " +
            $"title={ApGuards.Describe(ApGuards.TitleScreenProbe, nameof(ApGuards.TitleScreenProbe))} " +
            $"gameReady={ApGuards.Describe(ApGuards.GameReadyProbe, nameof(ApGuards.GameReadyProbe))} " +
            $"modal={ApGuards.Describe(ApGuards.ModalUiProbe, nameof(ApGuards.ModalUiProbe))} " +
            $"ui={ApUiHost.Instance?.IsBuilt ?? false} uiQueue={ApUiEvents.PendingCount} " +
            $"settings={ApUiHost.IsSettingsOpen} log={ApUiHost.IsLogOpen} chat={ApUiHost.IsChatOpen} " +
            $"logState={ApUiLog.Describe()} logTab={ApUiLogPanel.CurrentTabName} " +
            $"chatState={ApUiEvents.Chat.Describe()} restart={ApMode.RestartRequired} " +
            $"uiBlock={ApUiBlocking.Blocking}/{ApUiBlocking.Transitioning} " +
            $"uiTop={(string.IsNullOrEmpty(ApUiBlocking.TopWindowName) ? "none" : ApUiBlocking.TopWindowName)} " +
            $"jsDir={ApPaths.JsDirectory}");
    }
}
