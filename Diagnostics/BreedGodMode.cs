using System;
using System.IO;
using BbEeArchipelagoMod.Config;
using BbEeArchipelagoMod.Runtime;
using GamePlay;
using HarmonyLib;
using Unity.Mathematics.FixedPoint;
using UnityEngine;

namespace BbEeArchipelagoMod.Diagnostics;

/// <summary>
/// Diagnostics-only Breed God mode for testing long runs (#78 pass). It is the probe from
/// <c>docs/reference/god-mode.md</c>, re-added deliberately as a test aid:
///
/// <list type="bullet">
/// <item>individual Breed battles only (<c>BattleJsClass == GamePlay/Battle/BattleBreed</c>);</item>
/// <item>the main hero takes no HP loss; monsters take 5x HP/shield loss;</item>
/// <item><c>Diagnostics/GodMode</c> enables it, F8 toggles it at runtime;</item>
/// <item>an empty <c>godmode.off</c> file in the mod config folder is a kill switch.</item>
/// </list>
///
/// It never writes the save, never affects Explore/PvP/story fights and is disabled by
/// default. The player test is <see cref="PlayerObjType.MainHero"/>, not
/// <c>TryCast&lt;PlayerObj&gt;()</c>: every battle actor is a <c>PlayerObj</c>.
/// </summary>
public static class BreedGodMode
{
    private const string HotkeyId = "diagnostics.godMode";
    private const string KillSwitchFile = "godmode.off";

    private static Harmony? _harmony;
    private static bool _enabled;
    private static int _multiplier = 5;
    private static long _blockedHpLoss;
    private static long _scaledHpLoss;
    private static long _scaledShieldLoss;
    private static long _nextLogAt;
    private static long _nextKillSwitchCheckAt;
    private static bool _killSwitchPresent;

    public static bool IsInstalled => _harmony != null;
    public static bool IsEnabled => _enabled;
    public static bool IsKillSwitchPresent => _killSwitchPresent;

    public static string Describe()
        => $"active={IsActive()} enabled={_enabled} installed={IsInstalled} " +
           $"killSwitch={_killSwitchPresent} multiplier={_multiplier} " +
           $"blockedHpLoss={_blockedHpLoss} scaledHpLoss={_scaledHpLoss} " +
           $"scaledShieldLoss={_scaledShieldLoss}";

    public static void Register(ApConfig config)
    {
        if (!config.GodMode.Value)
            return;

        _multiplier = Math.Max(1, Math.Min(100, config.GodModeDamageMultiplier.Value));
        _enabled = true;

        if (!Install())
            return;

        if (!ApHotkeys.TryParse(config.GodModeKey.Value, out var key))
        {
            ApLog.Warn(
                "GodMode",
                $"invalid Diagnostics/GodModeKey '{config.GodModeKey.Value}'; falling back to F8.");
            key = KeyCode.F8;
        }

        ApHotkeys.Register(HotkeyId, key, Toggle);
        ApLog.Warn(
            "GodMode",
            $"Breed God mode probe enabled on {key} (diagnostics only: no player HP loss, " +
            $"{_multiplier}x monster damage). Create " +
            $"{Path.Combine(ApPaths.ConfigDirectory, KillSwitchFile)} to disable instantly.");
    }

    public static void Unregister()
    {
        ApHotkeys.Unregister(HotkeyId);
        Uninstall();
    }

    private static bool Install()
    {
        if (_harmony != null)
            return true;

        var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID + ".godmode");
        try
        {
            var changeHp = AccessTools.Method(
                typeof(ActorAttrMgr),
                nameof(ActorAttrMgr.ChangeHPBy));
            var changeShield = AccessTools.Method(
                typeof(ActorAttrMgr),
                nameof(ActorAttrMgr.ChangeShieldBy));

            if (changeHp == null)
            {
                ApLog.Error(
                    "GodMode",
                    "ActorAttrMgr.ChangeHPBy is missing; the God mode probe is inert.");
                return false;
            }

            harmony.Patch(changeHp, prefix: new HarmonyMethod(typeof(BreedGodMode), nameof(HpPrefix)));
            if (changeShield != null)
            {
                harmony.Patch(
                    changeShield,
                    prefix: new HarmonyMethod(typeof(BreedGodMode), nameof(ShieldPrefix)));
            }
            else
            {
                ApLog.Warn(
                    "GodMode",
                    "ActorAttrMgr.ChangeShieldBy is missing; only HP damage is modified.");
            }

            _harmony = harmony;
            ApLog.Info("GodMode", "HP/shield hooks installed (Breed only).");
            return true;
        }
        catch (Exception exception)
        {
            ApLog.Exception("GodMode", "failed to install the God mode hooks", exception);
            return false;
        }
    }

    private static void Uninstall()
    {
        try
        {
            _harmony?.UnpatchSelf();
        }
        catch (Exception exception)
        {
            ApLog.Exception("GodMode", "failed to remove the God mode hooks", exception);
        }
        finally
        {
            _harmony = null;
        }
    }

    private static void Toggle()
    {
        _enabled = !_enabled;
        ApLog.Warn("GodMode", $"GODMODE toggled {(_enabled ? "ON" : "OFF")} (hotkey)");
    }

    /// <summary>True only inside an individual Breed battle while the probe is enabled.</summary>
    private static bool IsActive()
    {
        if (!_enabled)
            return false;

        RefreshKillSwitch();
        if (_killSwitchPresent)
            return false;

        return GameGate.IsIndividualBreedBattle;
    }

    private static void RefreshKillSwitch()
    {
        var now = Environment.TickCount64;
        if (now < _nextKillSwitchCheckAt)
            return;

        _nextKillSwitchCheckAt = now + 1000;
        try
        {
            _killSwitchPresent = File.Exists(Path.Combine(ApPaths.ConfigDirectory, KillSwitchFile));
        }
        catch
        {
            _killSwitchPresent = false;
        }
    }

    private static bool HpPrefix(ActorAttrMgr __instance, ref Fp delta)
    {
        try
        {
            if (__instance == null || !IsActive() || !(delta < Fp.Zero))
                return true;

            var owner = __instance.Owner;
            if (owner == null)
                return true;

            // PlayerObj is the generic battle actor; monsters are PlayerObj too.
            var playerObj = owner.TryCast<PlayerObj>();
            if (playerObj == null)
                return true;

            var isMonster = playerObj.IsMonster;
            var isMainHero = (playerObj.PlayerObjType & PlayerObjType.MainHero) != 0;

            if (isMainHero)
            {
                _blockedHpLoss++;
                LogCounters();
                return false;
            }

            if (isMonster)
            {
                delta = delta * _multiplier;
                _scaledHpLoss++;
                LogCounters();
            }
        }
        catch
        {
            // Never let a test cheat break the fight.
        }

        return true;
    }

    private static void ShieldPrefix(ActorAttrMgr __instance, ref Fp delta)
    {
        try
        {
            if (__instance == null || !IsActive() || !(delta < Fp.Zero))
                return;

            var owner = __instance.Owner;
            if (owner == null)
                return;

            var playerObj = owner.TryCast<PlayerObj>();
            if (playerObj == null || !playerObj.IsMonster)
                return;

            delta = delta * _multiplier;
            _scaledShieldLoss++;
            LogCounters();
        }
        catch
        {
            // Never let a test cheat break the fight.
        }
    }

    private static void LogCounters()
    {
        var now = Environment.TickCount64;
        if (now < _nextLogAt)
            return;

        _nextLogAt = now + 5000;
        ApLog.Info("GodMode", $"GODMODE active breed=1 {Describe()}");
    }
}
