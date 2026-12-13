# Reference — Breed God mode for testing

> **Scope: test/POC only.** This is not a production feature. It is a small BepInEx/Harmony
> cheat used to make long Breed runs practical while validating location, boss and run-clear
> signals.
>
> Verified on 2026-11-23 in three in-game sessions (see §8). The throwaway POC was removed
> afterwards. The same probe was re-added deliberately as a **Debug-only** in-mod feature
> for the #78 zone-access pass (#122); see §11 for its config, hotkey and kill switch.

## 1. What it does

In **Breed battles only**:

| Effect | Implementation |
|---|---|
| Player takes no HP damage | `ActorAttrMgr.ChangeHPBy` prefix returns `false` for a negative delta on `PlayerObjType.MainHero` |
| Player deals **5×** damage | the same prefix multiplies a negative HP delta by `5` on `IsMonster` actors |
| Optional shield scaling | `ActorAttrMgr.ChangeShieldBy` prefix multiplies negative shield deltas by `5` on monsters |
| Runtime toggle | `F8` toggles it; a `godmode.off` file is an input-independent kill switch |

It does **not** touch enemies' damage numbers, hitstop, statistics, achievements or the game
save. It changes actual HP loss, so the fight ends faster and the player survives.

**Known vanilla limit:** clearing a room very fast under God mode can leave the room
uncompleted (the next room never opens) until the player returns to the main menu. This
reproduces without any Archipelago trap or effect active; it is a game bug, not a mod or
trap-catalog fault. Do not disable catalog entries because of it.

## 2. The two traps that broke the first version

### 2.1 Every actor is a `PlayerObj`

`PlayerObj` is the generic battle actor in this game. Monsters are `PlayerObj` too, with
`PlayerObjType.Monster` / `IsMonster = true`. The first version used:

```csharp
var isPlayer = owner.TryCast<PlayerObj>() != null; // WRONG: true for monsters
```

and therefore blocked **all** HP loss: the player was invincible and their attacks did nothing.
The fix is to inspect the flags:

```csharp
var po = owner.TryCast<PlayerObj>();
if (po == null) return true;

var isMonster = po.IsMonster;
var isMainHero = (po.PlayerObjType & PlayerObjType.MainHero) != 0;
```

Use `PlayerObjType.MainHero` for the player (not `Summoned`), and `IsMonster` for damage
targets. Player summons are deliberately left vanilla.

### 2.2 `GetKeyDown` must be polled every frame

The first F8 implementation checked input inside a 1 Hz POC tick. `GetKeyDown` is a one-frame
event, so it was almost always missed. Poll input in `Update()` every frame, before any
rate-limited work:

```csharp
public void Update()
{
    if (TogglePressed()) { /* flip Enabled */ }

    // ... 1 Hz POC work below
}
```

The game uses **Rewired**; legacy `UnityEngine.Input` alone was not reliable. Check both, and
provide a file fallback.

## 3. Required references

The POC project targeted `net6.0` and referenced:

```xml
<PackageReference Include="BepInEx.Unity.IL2CPP" Version="6.0.0-be.793" IncludeAssets="compile" />
<PackageReference Include="BepInEx.PluginInfoProps" Version="2.1.0" />

<Reference Include="Assembly-CSharp">
  <HintPath>.../dlls/Assembly-CSharp.dll</HintPath><Private>false</Private>
</Reference>
<Reference Include="Il2Cppmscorlib">
  <HintPath>.../dlls/Il2Cppmscorlib.dll</HintPath><Private>false</Private>
</Reference>
<Reference Include="UnityEngine.CoreModule">
  <HintPath>.../dlls/UnityEngine.CoreModule.dll</HintPath><Private>false</Private>
</Reference>
<Reference Include="UnityEngine.InputLegacyModule">
  <HintPath>.../dlls/UnityEngine.InputLegacyModule.dll</HintPath><Private>false</Private>
</Reference>
<Reference Include="Unity.Mathematics.FixedPoint">
  <HintPath>.../dlls/Unity.Mathematics.FixedPoint.dll</HintPath><Private>false</Private>
</Reference>
<Reference Include="Rewired_Core">
  <HintPath>.../dlls/Rewired_Core.dll</HintPath><Private>false</Private>
</Reference>
```

`HarmonyLib` comes from the BepInEx IL2CPP package. `Assembly-CSharp` is the Il2CppInterop
dummy assembly; method bodies are native, but Harmony can patch the generated wrappers.

## 4. Core patch

```csharp
using System;
using System.IO;
using GamePlay;
using HarmonyLib;
using Unity.Mathematics.FixedPoint;

namespace MyMod;

internal static class BreedGodMode
{
    public static bool Enabled = true;          // wire to your config if desired
    public static string StateDirectory = "";   // for the godmode.off fallback

    public static bool IsActive()
    {
        try
        {
            if (!string.IsNullOrEmpty(StateDirectory) &&
                File.Exists(Path.Combine(StateDirectory, "godmode.off")))
                return false;
        }
        catch { }

        return Enabled;
    }

    private static bool InBreedBattle()
    {
        try
        {
            var battle = BattleBase.Cur;
            var ctx = battle?.BattleContextBase;
            return ctx != null && ctx.BattleJsClass == "GamePlay/Battle/BattleBreed";
        }
        catch { return false; }
    }

    public static bool OnHpChange(ActorAttrMgr attr, ref Fp delta)
    {
        try
        {
            if (!IsActive() || !InBreedBattle() || attr == null)
                return true;

            var owner = attr.Owner;
            if (owner == null)
                return true;

            // PlayerObj is used for monsters too. Do not use TryCast<PlayerObj>() as a player test.
            var po = owner.TryCast<PlayerObj>();
            if (po == null)
                return true;

            bool isMonster;
            bool isMainHero;
            try
            {
                isMonster = po.IsMonster;
                isMainHero = (po.PlayerObjType & PlayerObjType.MainHero) != 0;
            }
            catch { return true; }

            if (delta < Fp.Zero)
            {
                if (isMainHero)
                    return false;          // block player HP loss

                if (isMonster)
                    delta = delta * 5;     // 5x damage dealt
            }
        }
        catch
        {
            // Never let a test cheat break the fight.
        }

        return true;
    }

    public static void OnShieldChange(ActorAttrMgr attr, ref Fp delta)
    {
        try
        {
            if (!IsActive() || !InBreedBattle() || attr == null)
                return;
            var owner = attr.Owner;
            if (owner == null) return;
            var po = owner.TryCast<PlayerObj>();
            if (po == null || !po.IsMonster) return;
            if (delta < Fp.Zero)
                delta = delta * 5;
        }
        catch { }
    }

    [HarmonyPatch(typeof(ActorAttrMgr), nameof(ActorAttrMgr.ChangeHPBy))]
    internal static class HpPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(ActorAttrMgr __instance, ref Fp delta)
            => OnHpChange(__instance, ref delta);
    }

    [HarmonyPatch(typeof(ActorAttrMgr), nameof(ActorAttrMgr.ChangeShieldBy))]
    internal static class ShieldPatch
    {
        [HarmonyPrefix]
        private static void Prefix(ActorAttrMgr __instance, ref Fp delta)
            => OnShieldChange(__instance, ref delta);
    }
}
```

### 4.1 Why `ChangeHPBy`

`GamePlay.BattleDamage` funnels actual HP loss through `ActorAttrMgr.ChangeHPBy(Fp delta)`.
Patching it covers normal hits, DoT, traps and self-damage. It does not cover shield-only
damage until the shield is gone; the optional shield patch scales that too.

`Fp` is `Unity.Mathematics.FixedPoint.Fp`. Its `operator <`, `operator *` and `Fp.Zero` work
through the Il2Cpp wrapper.

### 4.2 Why a prefix returning `false`

Returning `false` from a Harmony prefix skips the original `ChangeHPBy`, so the player's HP
never changes. For monsters, the prefix keeps the original call and only mutates the by-ref
delta, so the game's own death/statistics/quest logic still runs.

## 5. F8 toggle and fallback

The game uses Rewired. Poll every frame and check both inputs:

```csharp
using Rewired;
using UnityEngine;

private static bool TogglePressed()
{
    bool pressed = false;

    try { pressed |= Input.GetKeyDown(KeyCode.F8); }
    catch { /* legacy input not active */ }

    try
    {
        var keyboard = ReInput.controllers?.Keyboard;
        if (keyboard != null && keyboard.GetKeyDown(KeyCode.F8))
            pressed = true;
    }
    catch { /* Rewired not ready */ }

    return pressed;
}

public void Update()
{
    if (TogglePressed())
    {
        BreedGodMode.Enabled = !BreedGodMode.Enabled;
        Log.LogInfo($"GODMODE toggled {(BreedGodMode.Enabled ? "ON" : "OFF")} (F8)");
    }

    // ... rate-limited probe work
}
```

File fallback:

```text
<BepInEx config>/MyMod/godmode.off
```

Create an empty file to disable God mode immediately; delete it to re-enable. This works even
if the game swallows the key and does not need a restart.

## 6. Config

A minimal BepInEx config:

```csharp
GodMode = config.Bind(
    "Poc", "GodMode", true,
    "Breed only: 5x damage dealt and no HP loss for the player.");

VictoryThreshold = config.Bind(
    "Poc", "VictoryThreshold", 3,
    "Distinct characters required before the POC logs victory.");
```

Do not put this in the production mod without a deliberate decision; it is a test aid.

## 7. Limits and side effects

| Limit | Consequence |
|---|---|
| Blocks **all** negative HP changes on the main hero | HP-cost skills/mechanics that rely on paying HP are also blocked. Acceptable for a test; may break specific characters. |
| Scales **all** monster HP loss | DoT, environment and teammate damage also become 5×. Damage numbers/statistics may not match the actual HP loss. |
| Player summons are not blocked | They are `PlayerObjType.Summoned`, not `MainHero`; they can still die. |
| Boss shields | HP scaling only applies after the shield is gone unless the optional shield patch is installed. |
| Breed gate | Uses `BattleContextBase.BattleJsClass == "GamePlay/Battle/BattleBreed"`; it does nothing in Explore, Boss Rush, PvP or story fights. |
| Achievements/tasks | The game still sees a normal win; faster kills can affect time/perfect-kill conditions. |
| Save | The patch does not write the save; only normal gameplay progress is saved. |

## 8. Runtime evidence (2026-11-23)

The POC logged damage in both directions:

```text
GODMODE active breed=1 blockedHpLoss=34 scaledHpLoss=1880
```

Meaning: 34 player HP-loss events were blocked; 1,880 monster HP-loss events were scaled.
The player never died; monsters died normally.

After the input fix, the F8 toggle was confirmed:

```text
GODMODE toggled ON (F8)
GODMODE toggled OFF (F8)
```

The file fallback was also used successfully:

```text
GODMODE off breed=1 (no 5x / no HP lock)
```

The first version's `PlayerObj` mistake was visible as `blockedHpLoss` rising while
`scaledHpLoss` stayed 0 and monsters took no damage.

## 9. Removal

1. Delete the POC DLL from `BepInEx/plugins`.
2. Optionally delete `<BepInEx config>/MyMod/godmode.off` and the POC config/log folder.
3. Launch the game once and confirm the plugin no longer appears in `LogOutput.log`.

The POC used for this reference was removed after validation; its logs and exact DLL were
archived outside the repository.

## 10. Reuse checklist

- [ ] Reference `Assembly-CSharp`, `Il2Cppmscorlib`, `UnityEngine.CoreModule`,
      `UnityEngine.InputLegacyModule`, `Unity.Mathematics.FixedPoint`, `Rewired_Core`.
- [ ] Patch `ActorAttrMgr.ChangeHPBy` with a prefix using `ref Fp delta`.
- [ ] Test player with `PlayerObjType.MainHero`, not `TryCast<PlayerObj>()`.
- [ ] Test targets with `IsMonster`.
- [ ] Gate on `BattleContextBase.BattleJsClass == "GamePlay/Battle/BattleBreed"`.
- [ ] Poll F8 every frame, not inside a 1 Hz tick.
- [ ] Keep a `godmode.off` file fallback.
- [ ] Log `blockedHpLoss` and `scaledHpLoss` so a wrong player test is visible immediately.
- [ ] Keep the cheat out of Release; #122 compiles it out (`BBEE_DIAGNOSTICS`).

## 11. In-mod diagnostics probe (re-added for the #78 pass)

A **Debug-only** build contains the same cheat as `Diagnostics/BreedGodMode.cs`, kept
deliberately as a **test aid** and disabled by default. It exists because the #78 zone-gate
acceptance needs full Normal/Advanced/Extreme runs. Since #122 a Release build removes the
`Diagnostics/` folder from the compilation and does not bind the `[Diagnostics]` section,
so the hook, hotkey and entries do not exist there.

| Item | Value |
|---|---|
| Config switch | `[Diagnostics] GodMode` (default `false`, Debug builds only) |
| Damage multiplier | `[Diagnostics] GodModeDamageMultiplier` (default `5`, range 1–100) |
| Runtime toggle | `[Diagnostics] GodModeKey` (default `F8`) |
| Kill switch | empty file `<BepInEx>/config/BbEeArchipelagoMod/godmode.off` |
| Logs | `GODMODE toggled ON/OFF (hotkey)`, `GODMODE active breed=1 …`, counters in F1 `godmode=…` |

Implementation notes:

* the hook is installed only when the config switch is on at startup;
* `ActorAttrMgr.ChangeHPBy(Fp delta)` uses a prefix returning `false` for a `MainHero`
  HP loss and multiplies a monster loss by the configured value;
* `ActorAttrMgr.ChangeShieldBy` is `(Fp delta, out Fp changeResult_out)` in this build,
  not the single-argument shape shown in §4; the probe uses the real signature;
* the Breed gate is `GameGate.IsIndividualBreedBattle` (the live
  `BattleBase.Cur.BattleContextBase.BattleJsClass == "GamePlay/Battle/BattleBreed"`);
* the kill-switch file is checked at most once per second;
* F8 is the same default as the diagnostics-only client send-timeout probe. Do not enable
  both at once.

This probe changes real HP loss; it does not touch the save, statistics or achievements.
Disable it (`GodMode=false` or the kill-switch file) for normal play; Release builds do
not contain it at all.

## 12. Reborn stack probe (re-added for the #85 pass)

The DeathLink acceptance needs a controlled reborn: a first HP-zero must revive, and only
the next HP-zero may send a link. In a **Debug-only** build,
`Diagnostics/BreedRebornProbe.cs` adds one reborn stack to the current individual Breed
player; Release builds exclude it (#122).

| Item | Value |
|---|---|
| Config switch | `[Diagnostics] RebornProbe` (default `false`, Debug builds only) |
| Hotkey | `[Diagnostics] RebornProbeKey` (default `F5`) |
| Guard | a loaded save and an individual Breed run |
| Effect | reads `BattleBase.Cur.PlayerSelf.Attr`, then calls `SetExtraRebornCount(ExtraRebornCount + 1)` |
| Logs | `added one reborn stack extra=… max=… remain=… used=…` and F1 `reborn=…` |

This is diagnostics only and writes nothing to the save. F5 is the same default as the
diagnostics-only character token probe; do not enable both at once. The probe is inert
outside an individual Breed run, so it cannot affect Explore, Team, Co-op or other modes.

Press the key once before the test death and confirm the toast/log shows
`remain` > 0. In the 2026-11-28 pass the log read
`extra=0->1 max=0->0 remain=0->1 used=0->0`: `RebornMax` is a cached display getter that did
not reflect `ExtraRebornCount` immediately, but `RebornRemain` (the value the HP-zero logic
consumes) moved to 1 and the reborn worked. Do not use `max` to decide whether the probe
worked.

The production shape of this grant (write `ExtraRebornMax` into the run fesActor before
`breedSelfPlayerLoad` creates the player) and its lifetime/cap are documented in
[Discovery 43](../discovery/43-reborn-life.md).
