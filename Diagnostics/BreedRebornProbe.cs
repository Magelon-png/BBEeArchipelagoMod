using System;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using BbEeArchipelagoMod.UI;
using GamePlay;
using UnityEngine;

namespace BbEeArchipelagoMod.Diagnostics;

/// <summary>
/// Diagnostics-only hotkey for the DeathLink reborn test (#85). It adds one reborn stack
/// to the current individual Breed run by raising <c>ActorAttrMgr.ExtraRebornCount</c>.
///
/// <para>
/// A reborn is consumed by <c>PlayerObj.OnHPZero</c> before the final
/// <c>NotifyPlayerDie</c> edge, so this probe is how the test proves that a revive does not
/// send a DeathLink. It only acts in an individual Breed run with a loaded save, writes
/// nothing to the save, and is disabled by default
/// (<c>Diagnostics/RebornProbe</c>). Never enable it in normal play.
/// </para>
/// </summary>
public static class BreedRebornProbe
{
    private const string HotkeyId = "diagnostics.rebornStack";

    private static int _added;
    private static string _lastError = string.Empty;

    public static int Added => _added;

    public static string Describe()
        => $"added={_added} lastError={(_lastError.Length == 0 ? "none" : _lastError)}";

    public static void Register(ApConfig config)
    {
        if (!config.RebornProbe.Value)
            return;

        if (!ApHotkeys.TryParse(config.RebornProbeKey.Value, out var key))
        {
            ApLog.Warn(
                "RebornProbe",
                $"invalid Diagnostics/RebornProbeKey '{config.RebornProbeKey.Value}'; " +
                "falling back to F5.");
            key = KeyCode.F5;
        }

        ApHotkeys.Register(
            HotkeyId,
            key,
            AddOne,
            () => GameGate.IsSaveLoaded && GameGate.IsIndividualBreedRun);

        ApLog.Warn(
            "RebornProbe",
            $"reborn stack probe enabled on {key}; diagnostics only (adds one " +
            "ExtraRebornCount to the current individual Breed player).");
    }

    public static void Unregister() => ApHotkeys.Unregister(HotkeyId);

    private static void AddOne()
    {
        try
        {
            if (!GameGate.IsIndividualBreedRun)
            {
                _lastError = "not in an individual Breed run";
                ApLog.Warn("RebornProbe", $"reborn stack probe ignored: {_lastError}");
                return;
            }

            var battle = BattleBase.Cur;
            if (battle == null)
            {
                _lastError = "no current battle";
                ApLog.Warn("RebornProbe", $"reborn stack probe ignored: {_lastError}");
                return;
            }

            var self = battle.PlayerSelf;
            if (self == null)
            {
                _lastError = "no player self";
                ApLog.Warn("RebornProbe", $"reborn stack probe ignored: {_lastError}");
                return;
            }

            var attr = self.Attr;
            if (attr == null)
            {
                _lastError = "the player has no ActorAttrMgr";
                ApLog.Warn("RebornProbe", $"reborn stack probe ignored: {_lastError}");
                return;
            }

            var extraBefore = attr.ExtraRebornCount;
            var maxBefore = attr.RebornMax;
            var remainBefore = attr.RebornRemain;
            var usedBefore = attr.RebornUseCount;

            attr.SetExtraRebornCount(extraBefore + 1);

            var extraAfter = attr.ExtraRebornCount;
            var maxAfter = attr.RebornMax;
            var remainAfter = attr.RebornRemain;
            var usedAfter = attr.RebornUseCount;

            _added++;
            _lastError = string.Empty;

            ApLog.Info(
                "RebornProbe",
                $"added one reborn stack extra={extraBefore}->{extraAfter} " +
                $"max={maxBefore}->{maxAfter} remain={remainBefore}->{remainAfter} " +
                $"used={usedBefore}->{usedAfter}");

            ApUiEvents.ShowToast(
                $"Debug: reborn +1 (max {maxAfter}, remain {remainAfter})",
                force: true);
        }
        catch (Exception exception)
        {
            _lastError = $"{exception.GetType().Name}: {exception.Message}";
            ApLog.Exception("RebornProbe", "reborn stack probe failed", exception);
            ApUiEvents.ShowToast("Debug: reborn +1 failed", force: true);
        }
    }
}
