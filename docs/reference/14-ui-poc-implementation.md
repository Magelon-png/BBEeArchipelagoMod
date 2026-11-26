# UI POC implementation reference (discovery #14)

> Scope: the validated throwaway `BbEeUiPoc` built for
> [issue #14](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/14).
>
> This document captures the reusable architecture, exact APIs, observed behaviour, pitfalls
> and production mapping so the POC does not have to be re-discovered. The consolidated
> design rationale remains in [`docs/discovery/14-in-game-ui.md`](../discovery/14-in-game-ui.md);
> this file is the implementation reference.
>
> Status: **validated by the user** on 2026-11-23. The feature-validated build hash was
> `ea0be12b…dd42d4`; the final documented build is
> `1df9fe7a774b33bad3e0d6338183b0bc5b1e0a919ab39680e8757463c6dfb693`, which adds a
> `PostSceneLoad` re-lock for an open modal log (safety fix after the user test, no feature
> change). The POC source and DLL were kept outside the repository (throwaway) and **removed
> after validation**; this document is the implementation source of truth. Production should
> reuse the pattern, not the throwaway file.

## 1. What the POC proves

The POC is a complete, runnable implementation of the V1 UI surface plus a configuration
screen and a log/hints panel:

| Capability | Result |
|---|---|
| Runtime uGUI overlay above the game UI | Works (`ScreenSpaceOverlay`, `sortingOrder = 30000`; the game root is `ScreenSpaceCamera`) |
| Configuration screen before the main menu | Works: fully black blocker, appears before the title is usable |
| Gamepad/keyboard isolation while configuring | Works: action locks re-applied + all active `InputGroup`s disabled |
| Archipelago item-type colours | Works: progression purple, useful blue, filler cyan, trap red |
| Received / Sent / Hints log | Works: three tabs, scrolling, modal while open |
| Hint selection by text box + autocompletion | Works: case-insensitive substring over item names (`Noe` matches all `Noel` items) |
| Received-item toast | Works: native `WindowUtil.QueueMessages("Item: ...")` |
| Status chip hidden during Breed runs | Works: hidden for `BattleJsClass` containing `Breed`, returns in the lobby |
| Scene transitions / DontDestroyOnLoad | Works: root canvas survives; no duplicate overlay |

The POC deliberately includes an **interactive** configuration screen and hint search, which
are beyond the proposed display-only V1 surface. They are the reusable proof for a later
interactive-UI implementation.

## 2. Build and project shape

### 2.1 POC files

| File | Responsibility |
|---|---|
| `Plugin.cs` | `BasePlugin`, `[BepInPlugin]`, creates the host |
| `UiPocHost.cs` | Everything: canvas, config, log/hints, input isolation, toast, API |
| `PocConfig.cs` | Persisted server/slot (never the password) |
| `BbEeUiPoc.csproj` | net6.0 plugin build + interop references |

### 2.2 Plugin bootstrap

`BepInEx.Unity.IL2CPP.BasePlugin` is **not** a MonoBehaviour. Use
`AddComponent<T>()` (it registers the type with Il2Cpp and puts it on
`BepInEx_Manager`), then make the host persistent:

```csharp
[BepInPlugin("com.magelon.bbee.uipoc", "BbEe UI POC", "0.0.1")]
public class UiPocPlugin : BasePlugin
{
    internal static new ManualLogSource Log;

    public override void Load()
    {
        Log = base.Log;
        var host = AddComponent<UiPocHost>();
        if (host == null) { Log.LogError("host creation failed"); return; }
        UnityEngine.Object.DontDestroyOnLoad(host.gameObject);
    }
}
```

### 2.3 Compile references

Target `net6.0`, `BepInEx.Unity.IL2CPP` `6.0.0-be.793` with `IncludeAssets="compile"`, and
reference the game's Il2CppInterop assemblies with `<Private>false</Private>`:

- `Assembly-CSharp` (NOAH.UI, GamePlay, Scene, GameGlobal)
- `Il2Cppmscorlib`, `Il2CppSystem`, `Il2CppSystem.Core`
- `NOAH.Core.Runtime`, `NOAH.Input`
- `UnityEngine.CoreModule`, `UnityEngine.UIModule`, `UnityEngine.UI`
- `UnityEngine.InputLegacyModule`, `UnityEngine.TextRenderingModule`
- `UnityEngine.TextCoreFontEngineModule`, `UnityEngine.TextCoreTextEngineModule`
- `Unity.TextMeshPro`, `com.tencent.puerts.core`

Do not commit game assemblies and do not copy them to `BepInEx/plugins`; the game/BepInEx
runtime resolves the interop assemblies. The POC output is only `BbEeUiPoc.dll`.

### 2.4 Observed environment

At validation time:

- BepInEx `6.0.0-be.793`, runtime `.NET 6.0.7`
- Unity `2022.3.62f2`, Windows build under Wine `11.0`
- Game UI root: `CanvasRoot.renderMode = ScreenSpaceCamera`, `sortingOrder = 0`,
  `sortingLayerID = 0`; reference resolution `2560x1440`
- TMP default font: `Aldrich-Desc-SDF`
- One `Puerts.JsEnv` exposed the game modules (`JS_ENVS 1`)

## 3. Host lifecycle

`UiPocHost.Update` is the only pump. It must never throw into Unity; every branch is wrapped
and logged.

```text
Awake
  create BepInEx/config/BbEeUiPoc, set config/log paths, PocLogUi.Host = this

Update
  if not built:
      wait for UIManager.Instance + TMP_Settings.instance/defaultFontAsset
      build canvas, load config, subscribe scene events, log UI facts
      open the configuration screen (unless a rebuild happens after submit)
  if canvas was destroyed:
      release input/cursor, rebuild lazily
  if configuration open:
      force cursor visible, re-apply lock + InputGroup block, handle text input
  else:
      update status-chip visibility
      F7  demo received item
      F9  open configuration (title screen only)
      F10 toggle log; F11 tabs; hint text box keys; wheel scroll
```

Important:

- Do **not** wait for `GameGlobal.Instance.IsReady` to build the config screen; wait only for
  `UIManager`/TMP. `GameGlobal.IsReady` is only needed for the native toast bridge.
- `TryBuild` catches build exceptions, logs `BUILD_EXCEPTION`, sets `_buildFailed`, destroys a
  partial canvas and stops retrying. A partial canvas must not be left behind.
- If `_canvasRoot == null` later, reset `_built` and rebuild; if the user already configured,
  show the chip instead of re-opening the config screen.

## 4. Canvas and rendering

### 4.1 Root canvas

The game root canvas is **Screen Space - Camera** (`UI_STACK ... renderMode=ScreenSpaceCamera`).
A runtime **Screen Space - Overlay** canvas is always above it:

```csharp
var types = new Il2CppReferenceArray<Il2CppSystem.Type>(1);
types[0] = Il2CppType.Of<RectTransform>();
var root = new GameObject("BbEeUiPocOverlay", types);
UnityEngine.Object.DontDestroyOnLoad(root);

var canvas = root.AddComponent<Canvas>();
canvas.renderMode = RenderMode.ScreenSpaceOverlay;
canvas.sortingOrder = 30000; // short max is 32767

var scaler = root.AddComponent<CanvasScaler>();
scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
var refRes = UIManager.Instance.GetReferenceResolution();
scaler.referenceResolution = refRes.x >= 100f ? refRes : new Vector2(1920, 1080);
scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
scaler.matchWidthOrHeight = 0.5f;

root.AddComponent<GraphicRaycaster>();
```

- `GraphicRaycaster` is needed for the modal blockers/panels to stop mouse clicks reaching the
  game. Display-only elements set `raycastTarget = false`.
- The canvas is a root `DontDestroyOnLoad` object; never parent it under a game window,
  `FloatingUI` or a window-cache entry.
- `CanvasScaler` uses the game's reference resolution, not a hard-coded 1080p.

### 4.2 Creating UI objects in IL2CPP

`new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer))` does not compile in this
interop surface: the constructor takes `Il2CppReferenceArray<Il2CppSystem.Type>`. Use:

```csharp
private static GameObject NewRoot(string name)
{
    var types = new Il2CppReferenceArray<Il2CppSystem.Type>(1);
    types[0] = Il2CppType.Of<RectTransform>();
    return new GameObject(name, types);
}

private static GameObject NewUI(string name, Transform parent)
{
    var types = new Il2CppReferenceArray<Il2CppSystem.Type>(1);
    types[0] = Il2CppType.Of<RectTransform>();
    var go = new GameObject(name, types);
    go.AddComponent<CanvasRenderer>();
    if (parent != null) go.transform.SetParent(parent, false);
    return go;
}
```

Add `CanvasRenderer` to every child that will carry an `Image`/`TMP_Text`. The Canvas root
itself needs no `CanvasRenderer`.

### 4.3 Critical: runtime `Image` needs a real sprite

A runtime-created `Image` with `sprite = null` **did not render** in this build: the
configuration screen showed TMP text over the live title, with no black blocker, panel, field
backgrounds or button background. The fix is a real sprite plus, when available, a game UI
material:

```csharp
_whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
_whiteTexture.SetPixel(0, 0, Color.white);
_whiteTexture.Apply();
_whiteTexture.hideFlags = HideFlags.HideAndDontSave;

_whiteSprite = Sprite.Create(_whiteTexture, new Rect(0, 0, 1, 1),
    new Vector2(0.5f, 0.5f), 1f);
_whiteSprite.hideFlags = HideFlags.HideAndDontSave;
```

Find a game UI material (the `InputLock` root image is a good blocker template; fall back to
any `Login` window image):

```csharp
var image = UIManager.Instance.FindWindow("InputLock")?.GetComponent<Image>();
_uiMaterial = image?.material;
// fallback: scan Login children for a non-null material
```

Apply it to **every** runtime `Image`:

```csharp
image.sprite = _whiteSprite;
image.type = Image.Type.Simple;
image.preserveAspect = false;
if (_uiMaterial != null) image.material = _uiMaterial;
```

Then tint with `image.color`: black for the blocker, dark panels, field colors, button colors.
Destroy the sprite and texture in `OnDestroy` after the canvas.

### 4.4 Text

Use TMP with the game's default font:

```csharp
var text = go.AddComponent<TextMeshProUGUI>();
text.font = TMP_Settings.defaultFontAsset; // required
text.fontSize = 20;
text.color = Color.white;
text.alignment = TextAlignmentOptions.MidlineLeft;
text.raycastTarget = false;
text.enableWordWrapping = false;
text.overflowMode = TextOverflowModes.Ellipsis; // log rows
```

Rich text is used for item colors and the hint status; escape user text (`<` → `‹`,
`>` → `›`) before embedding.

## 5. Screen inventory and layout

All coordinates are the POC's 980×620/780×520 reference units under the game's
`CanvasScaler`; they scaled correctly on 2560×1440 and the user's resolution.

| Element | Size / position | Notes |
|---|---|---|
| Config blocker | full screen | `Color.black`, alpha 1, `raycastTarget = true` |
| Config panel | 780×520, centered | dark `(0.09,0.10,0.14,0.99)` |
| Config title/subtitle | y=215 / 178 | 30 / 16 px |
| Config fields | 660×46, y=84 / -14 / -112 | server / password / slot |
| Config labels | centered above fields | 18 px |
| Error text | y=-164 | red |
| Continue button | 300×48, y=-216 | disabled-looking until valid |
| Status chip | 460×130, top-right (-24,-24) | 5 lines |
| Log blocker | full screen | black alpha 0.55, `raycastTarget = true` |
| Log panel | 980×620, centered | dark `(0.04,0.05,0.08,0.97)` |
| Log header | y=270 | 24 px |
| Tabs | y=226; x=-260/0/260 | Received / Sent / Hints |
| Log rows | y=184 − r×34, r=0..11 | 15 px, left aligned, ellipsis |
| Hints search box | row 6 (`y=-20`), 920×30 | `Image` + TMP text |
| Hints proposals | rows 7..11 | 5 visible matches |
| Log footer | y=-262 | key hints |

Colors used:

| Token | Value |
|---|---|
| Field | `(0.10, 0.11, 0.15, 0.98)` |
| Focused field | `(0.18, 0.25, 0.34, 0.99)` |
| Continue enabled | `(0.16, 0.52, 0.34, 0.99)` |
| Continue disabled | `(0.22, 0.23, 0.27, 0.99)` |
| Error | `(1.00, 0.38, 0.38, 1)` |

AP item colors:

| Type | RGB |
|---|---|
| Progression | `(0.78, 0.49, 1.00)` — purple |
| Useful | `(0.31, 0.64, 1.00)` — blue |
| Filler | `(0.25, 0.88, 0.88)` — cyan |
| Trap | `(1.00, 0.30, 0.30)` — red |
| Unknown | `(0.85, 0.87, 0.90)` — grey |

## 6. Configuration screen

### 6.1 Lifecycle

- Build as soon as `UIManager.Instance` and `TMP_Settings.defaultFontAsset` exist, **before**
  the title is interactive. The observed timeline was config open at `20:37:21`, `SceneLogin`
  at `20:37:32`; this is why the lock must be re-applied after the title initializes.
- Show the full-screen black blocker, the config panel, and hide the chip/log.
- Acquire input isolation and force the cursor visible.
- Validate and submit; then hide the blocker/panel, release isolation, restore cursor, show
  the chip and toast.

### 6.2 Fields and validation

| Field | Rule |
|---|---|
| Server URL | required, trimmed, no spaces |
| Password | optional, masked, **never persisted** |
| Slot name | required, trimmed |

- Persist only server/slot to `BepInEx/config/BbEeUiPoc/config.json`.
- Prefill server/slot on the next launch; leave the password empty.
- Input max lengths: server/password 128, slot 64.
- Error text: required field or spaces in the URL.

### 6.3 Text input without `TMP_InputField`

The POC uses manual `UnityEngine.Input` editing (the screen is already input-isolated):

- `Input.inputString` inserts printable characters.
- `GetKeyDown` handles Backspace/Delete/Left/Right/Home/End/Enter.
- `Tab`/`Shift+Tab` cycles fields.
- The focused field draws a `|` caret at the caret index; password renders `*`.
- Mouse click selects a field via
  `RectTransformUtility.RectangleContainsScreenPoint(rect, mouse, null)`.

This is reliable but keyboard/mouse-only; it has no gamepad text entry. Production can use
`TMP_InputField` or the game's `UniversalTextInput` when gamepad input is required.

### 6.4 F9 is title-only

`CanReconfigure()` is deliberately narrow:

```csharp
if (SceneBase.CurrentScene?.SceneName != "SceneLogin") return false;
var ui = UIManager.Instance;
if (ui.FindWindow("Login") == null) return false;
if (ui.FindWindow("GameArchive") != null) return false; // save select
if (ui.FindWindow("Lobby") != null) return false;
if (ui.FindWindow("DialogBox") != null) return false;
if (ui.FindWindow("Loading") != null) return false;
if (ui.FindWindow("GameSettings") != null) return false;
return true;
```

F9 does nothing on the save-select screen, in the lobby, settings, dialogs, loading, or a run.

## 7. Input isolation (the hardest part)

### 7.1 The problem

The config screen opened at `20:37:21` and locked input with `ScriptRequire`; `SceneLogin`
loaded at `20:37:32`. The title's initialization cleared/overrode the lock, so gamepad could
still operate the title. A one-shot lock is not enough.

### 7.2 The working recipe

Use two independent layers and keep re-applying them while a modal screen is open:

```csharp
private const LockFlag UiLockFlags = LockFlag.ScriptRequire | LockFlag.LogView;

input.SetUIActionLock(UiLockFlags, true);
input.SetAllActionLock(UiLockFlags, true);
```

- `LogView` survives the title flow's default `SetUIActionLock(false)` (which clears
  `ScriptRequire`); `ScriptRequire` is still applied for script-level gating.
- Re-apply every **50 ms** while the config/log is open (`Time.unscaledTime`).
- Directly disable all enabled `GamePlay.InputGroup` components while open:

```csharp
var groups = UnityEngine.Object.FindObjectsOfType<InputGroup>(true);
foreach (var group in groups)
{
    if (group == null || !group.enabled) continue;
    if (!_blockedGroups.Contains(group)) _blockedGroups.Add(group);
    group.enabled = false;
}
```

Use `FindObjectsOfType` rather than `UIManager.GetAllWindows()`: the title's input group is not
guaranteed to be under the `Login` window, and this catches every active/inactive group. Scan
every 50 ms until groups are found, then every 250 ms; log `INPUT_GROUPS_SCAN` and
`INPUT_GROUPS_BLOCKED` once. Restore all tracked groups on close/submit.

- `GameInputManager.Instance` may be null early; retry.
- Force `Cursor.visible = true; Cursor.lockState = CursorLockMode.None;` every frame while
  modal; save/restore the previous state.
- Config and log are mutually exclusive: F9 is ignored while the log is open; opening the
  config closes the log first.
- The log panel is also modal: it has a 55% black full-screen blocker with
  `raycastTarget = true`; the panel image is a raycast target; the same lock/input-group
  isolation is applied. This is required because the hint search box uses keyboard input.
- Caveat: the log is modal for input, but the game simulation continues. Opening it during a
  live fight stops the player's input, not enemy actions. Use it in menus/lobby or briefly.

### 7.3 Restore

`RestoreInputGroups()` re-enables only the groups that were enabled when captured; then clear
the list. `UnlockInput()` clears both flags and logs `INPUT_LOCK off`. `RestoreCursor()` restores
the saved cursor state. Do this on submit/close and in `OnDestroy`.

## 8. Log and hints panel

### 8.1 Tabs and model

`LogTab`: Received, Sent, Hints.

`LogEntry`: `Time`, `Main`, `Detail`, `ItemName`, `ItemType`, `Kind`, `StatusColor`.

`HintCandidate`: `Item`, `Location`, `Type`.

| Tab | Line |
|---|---|
| Received | `HH:mm:ss  ItemName  from Player` |
| Sent | `HH:mm:ss  Location  ItemName  -> Player` |
| Hints | `HH:mm:ss  ItemName  for Player at Location - found/not found` |

The item name is always colored by `PocItemType`; the hint found/not-found detail is
green/yellow. The log keeps the last 100 entries; rows show 12 for Received/Sent and 6 existing
hints + 1 search row + 5 proposals for Hints. `F10` toggles, `F11` cycles tabs, wheel scrolls.

### 8.2 Hint search box and autocompletion

The Hints tab uses a real text box (Image + TMP text), not a static candidate list:

- Typing filters candidates by **case-insensitive substring of the item name**:
  ```csharp
  candidate.Item.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
  ```
- `Noe` matches all demo items whose name contains `Noe` (four `Noel` entries).
- `Up`/`Down` selects a proposal; `F8` or `Enter` hints it.
- `Backspace`/`Delete`, arrows, `Home`/`End` edit the query; `Escape` clears it.
- The selection is clamped to the five visible proposal rows.
- After hinting, the query clears and the candidate is removed.
- The text box shows `Search: <query>|`; empty shows a placeholder.
- The demo candidate list has 12 items and can be replaced through
  `PocLogUi.AddHintCandidate`/`ClearHintCandidates`.

### 8.3 Hint action

```csharp
PocLogUi.RaiseHintRequested(candidate.Item, candidate.Location);
AddHint(candidate.Item, candidate.Location, player, found: false, candidate.Type);
TryShowToast("Hint sent: " + candidate.Item);
```

The local entry is a simulation; production should raise `HintRequested` to the AP session and
render the server's hint/found state when it arrives. The local player is the configured slot
name, or `You`.

### 8.4 Reusable API

```csharp
public enum PocItemType
{
    Unknown = 0,
    Progression = 1,
    Useful = 2,
    Filler = 3,
    Trap = 4
}

PocLogUi.ReceivedItem(string item, string from, PocItemType type = PocItemType.Unknown);
PocLogUi.SentItem(string location, string item, string to, PocItemType type = PocItemType.Unknown);
PocLogUi.Hint(string item, string location, string player, bool found,
              PocItemType type = PocItemType.Unknown);
PocLogUi.AddHintCandidate(string item, string location,
                          PocItemType type = PocItemType.Unknown);
PocLogUi.ClearHintCandidates();
public static event Action<string, string> HintRequested; // item, location
```

**All calls must be on the Unity main thread.** The POC writes each entry to `poc.log`
(`LOG_RECEIVED`, `LOG_SENT`, `LOG_HINT`, `LOG_HINT_SENT`).

### 8.5 Demo data and F7

The POC seeds the Received/Sent/Hints logs and 12 hint candidates because it has no AP
connection. `F7` simulates a received item, cycling Progression → Useful → Filler → Trap, so
the item colors and the received-item toast can be tested without a server. Demo seeding uses
`showToast = false` to avoid a startup toast burst; F7 and real `ReceivedItem` calls toast.

## 9. Received-item toast

`PocLogUi.ReceivedItem` calls the native MessageRoller through Puerts:

```csharp
var js = "(function(){try{const WU=require('Core/WindowUtil').default;" +
         "WU.QueueMessages(" + JsonSerializer.Serialize(text) + ",3);" +
         "return 'ok';}catch(e){return 'ERR:'+e;}})()";
foreach (var env in JsEnv.jsEnvs)
{
    var result = env.Eval<string>(js); // Eval<object> fails in this build
    if (result == "ok") break;
}
```

- Guard with `GameGlobal.Instance != null && GameGlobal.Instance.IsReady`.
- Iterate `JsEnv.jsEnvs`; only the game env has the modules.
- JSON-escape the text.
- Use `Eval<string>`, not `Eval<object>` (#17 found the generic method-store failure).
- Log `TOAST_EVAL`/`TOAST_EVAL_EXCEPTION`.
- The POC calls `Item: <name>` for received items; the discovery's message catalog expects
  `Item: <name>` / `Item: <name> from <player>`.
- Production must suppress toasts for the #17 replay and adoption, and batch live bursts.
- If the toast is skipped because `GameGlobal` is not ready, the log entry still exists; retry
  after the game is ready or queue the toast.

## 10. Status chip and Breed detection

Visibility predicate:

```csharp
_configured && !_configOpen && !_logOpen && !IsBreedRunActive();
```

Breed detection must not rely on a C# `BattleBreedRun` type: `BattleBreedRun`/`BattleJs` are JS
classes, not C# types in `Assembly-CSharp`. Use the C# battle context:

```csharp
var battle = BattleBase.Cur;
if (battle == null) return false;
var context = battle.BattleContextBase;
if (context == null) return false;
var className = context.BattleJsClass;
return !string.IsNullOrEmpty(className) && className.Contains("Breed");
```

This covers `BattleBreed`, `BattleTeamBreed`, `BattleCoopBreed` and hides in rest/shop/event
rooms. The chip returns in the lobby. `Contains("Breed")` intentionally also covers team/co-op.

The chip shows the server/slot, password state (`set`/`empty`), R/S/H counts, and the hotkeys.

## 11. Scene and object lifetime

- The canvas root is a root `DontDestroyOnLoad` object. Never parent it under a game window,
  `FloatingUI` (which clears its children on `PreSceneUnload`), or the window cache.
- Subscribe to `NOAH.Scene.SceneManager.PostSceneLoad`; on load, re-apply the lock and
  input-group block if the config/log is open, and rebuild if the root was destroyed.
- Never cache `UIWindowBase`/`Transform`/`GameObject` references from a scene or game window.
- `UIManager` is a persistent singleton, but its windows are recycled/destroyed per scene.
- On plugin unload/destroy: restore input groups, clear locks, restore cursor, remove the scene
  listener, destroy the canvas, then destroy the white sprite/texture.
- `F9` title detection and `IsBreedRunActive` are read-only game queries; keep them in one
  place for production.

## 12. Observed logs (validation evidence)

Useful `poc.log` lines:

```
HOST_AWAKE
UI_STACK renderMode=ScreenSpaceCamera sortingOrder=0 sortingLayerID=0 refRes=(2560.00, 1440.00) canvasRes=(2560.00, 1440.00)
TMP_FONT Aldrich-Desc-SDF
TOP_WINDOW FloatingUI fullScreen=False penetrate=True
JS_ENVS 1
INPUT_LOCK on flags=ScriptRequire, LogView
INPUT_GROUPS_SCAN total=... enabled=...
INPUT_GROUPS_BLOCKED groups=...
CONFIG_OPEN top=...
CONFIG_SAVED server=... slot=... password=empty|set
TOAST_EVAL ok
LOG_DEMO_SEEDED
LOG_OPEN tab=Received|Sent|Hints
LOG_TAB ...
LOG_RECEIVED ... type=Progression
LOG_SENT ...
LOG_HINT ...
LOG_HINT_SENT ...
POST_SCENE_LOAD SceneLogin
INPUT_GROUPS_RESTORED groups=...
INPUT_LOCK off
```

The original failure signatures:

- `0 plugins to load` → the DLL was not in `BepInEx/plugins`.
- `BUILD_EXCEPTION NullReferenceException at UiPocHost.LoadConfig` → `_values[0]/[2]` were not
  initialized before reading `.Length`; initialize all fields first.
- Text visible over the live title, no panels → runtime `Image` had no sprite; use the white
  sprite + game material.
- `INPUT_LOCK on` at 20:37:21 but gamepad still worked after `SceneLogin` at 20:37:32 → re-apply
  with `LogView` and disable `InputGroup`s.
- `UI_TEMPLATE material=null` and invisible backgrounds → no game material found; the white
  sprite alone may still work, but inspect this line.

## 13. Pitfalls checklist

1. **Missing DLL**: BepInEx logs `0 plugins to load`; install the DLL in `BepInEx/plugins`.
2. **Uninitialized config strings**: initialize `_values` before `.Length`.
3. **Null-sprite `Image` is invisible**: always assign a 1×1 white sprite; optionally reuse a
   game UI material.
4. **One-shot input lock is not enough**: the title flow clears `ScriptRequire`; re-apply
   `ScriptRequire | LogView` every ~50 ms.
5. **`UIManager.GetAllWindows` is not enough**: use
   `FindObjectsOfType<InputGroup>(true)`; title input groups may live elsewhere.
6. **Blocker alpha**: 0.97 still shows the title; use `Color.black` alpha 1.
7. **`Eval<object>` fails**: use `Eval<string>`.
8. **No C# `BattleBreedRun`**: use `BattleBase.Cur.BattleContextBase.BattleJsClass`.
9. **F9 must be title-only**: `SceneLogin` + `Login`, excluding `GameArchive`, `Lobby`,
   `DialogBox`, `Loading`, `GameSettings`.
10. **Config and log are mutually exclusive**: F9 ignored while the log is open; opening the
    config closes the log first.
11. **Modal log**: it blocks input, not the game simulation; use it in menus/lobby or briefly.
12. **Hint candidates vs filtered proposals**: keep selection clamped to five visible rows;
    typing resets selection; clear the query after hinting.
13. **Toast before `GameGlobal` ready is skipped**: log the skip; retry/queue in production.
14. **Demo seeding must not toast**: pass `showToast: false`.
15. **`PocLogUi` is main-thread only**.
16. **Runtime `GameObject` type array**: use `Il2CppReferenceArray<Il2CppSystem.Type>` +
    `Il2CppType.Of<RectTransform>()`; `typeof(RectTransform)` does not convert.
17. **Root canvas must be `DontDestroyOnLoad`**: game windows and `FloatingUI` are recycled.
18. **Use `CanvasScaler.referenceResolution = UIManager.GetReferenceResolution()`**: the game
    observed 2560×1440, not 1080p.
19. **Log panel image needs `raycastTarget` + blocker**: otherwise clicks reach the game while
    the hint text box is focused.
20. **Password privacy**: never log or persist the password; show only `set`/`empty`.

## 14. Production mapping

Suggested file layout:

| POC | Production |
|---|---|
| `UiPocHost` | `UI/ApUiHost.cs` (MonoBehaviour pump, scene/lifetime) |
| canvas/config/log construction | `UI/ApOverlay.cs` + `UI/ApUiTheme.cs` |
| `PocLogUi` | `UI/ApLogUi.cs` (received/sent/hints model + API) |
| toast bridge | `UI/ApJsBridge.cs` (Eval<string>, dialogs, toasts) |
| `PocConfig` | `ApConfig`/BepInEx config; server/slot only, no password |
| demo strings | `ui_strings.json` + `ApUiStrings` |
| hint candidates | AP `DataPackage`-driven candidates |
| demo seed | remove; data comes from #22 |

### 14.1 AP session integration

- **Received**: subscribe to the #17 packet-level `ReceivedItems` stream; map
  `ItemClassification` to `PocItemType` (Trap > Progression > Useful > Filler; Unknown fallback)
  and call `ApLogUi.ReceivedItem(item, from, type)`. Show a toast for live items, but **not** for
  the full replay or adoption. Batch bursts.
- **Sent**: call `ApLogUi.SentItem(location, item, to, type)` when a check is sent (after the
  server accepts it), not on every attempted check.
- **Hints**:
  - Populate candidates from the DataPackage (all item/location pairs that can be hinted).
  - The Hints tab's text box filters locally, as the POC does.
  - `HintRequested` should send the hint through the AP session (the exact API belongs to
    #22/the AP client), then render the server hint state when it returns.
  - Render `found`/`not found` from the server; the POC's local hint is a simulation.
- **Victory/DeathLink/traps**: use the native dialogs/toasts from the V1 surface; the POC log is
  for items/hints only.

### 14.2 UI surfaces

- Keep the **display-only** chip/log for normal gameplay.
- Use the native `DialogBox` for DLC/adoption/seed/victory decisions (gamepad-ready).
- The configuration screen and hint search are the only interactive custom surfaces. For
  gamepad support, replace the manual text input with `TMP_InputField` inside a proper
  `InputGroup`, or use the game's `UniversalTextInput`.
- The log panel can be split into a non-modal read-only log and a modal hint picker, so reading
  the log does not stop input.
- Keep the status chip hidden for Breed runs (`BattleBase` predicate) and visible in the lobby.
- Use a small English-only `ui_strings.json` for mod strings; use AP item names or the game's localization for
  item names. Do not inject keys into the game's localization table.

### 14.3 Build, security, performance

- Keep the interop references `<Private>false</Private>`; never commit/copy game assemblies.
- Do not log the password/token. The POC's config file stores server/slot only.
- Avoid per-frame `FindObjectsOfType` in production: only scan while a modal is open; cache the
  groups and re-scan on `PostSceneLoad`.
- Update the chip only on state changes; update the log only on entry/tab/scroll/query changes.
- Cap log entries (POC: 100) and batch toast bursts.
- Re-apply input isolation only while modal; do not leave locks/groups disabled on crash; restore
  in `OnDestroy`.

## 15. Reusable snippets

### 15.1 Title-only F9

```csharp
private static bool CanReconfigure()
{
    var scene = SceneBase.CurrentScene;
    if (scene == null || scene.SceneName != "SceneLogin") return false;
    var ui = UIManager.Instance;
    if (ui == null) return false;
    if (ui.FindWindow("Login") == null) return false;
    if (ui.FindWindow("GameArchive") != null) return false;
    if (ui.FindWindow("Lobby") != null) return false;
    if (ui.FindWindow("DialogBox") != null) return false;
    if (ui.FindWindow("Loading") != null) return false;
    if (ui.FindWindow("GameSettings") != null) return false;
    return true;
}
```

### 15.2 Breed chip hide

```csharp
var battle = BattleBase.Cur;
var context = battle?.BattleContextBase;
var className = context?.BattleJsClass;
var inBreed = !string.IsNullOrEmpty(className) && className.Contains("Breed");
_statusChip.SetActive(configured && !configOpen && !logOpen && !inBreed);
```

### 15.3 Hint autocompletion

```csharp
private List<HintCandidate> FilteredHintCandidates()
{
    var query = (_hintQuery ?? "").Trim();
    var matches = new List<HintCandidate>();
    foreach (var candidate in _hintCandidates)
    {
        if (query.Length == 0 ||
            candidate.Item.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            matches.Add(candidate);
    }
    return matches;
}
```

### 15.4 Toast bridge

```csharp
if (GameGlobal.Instance == null || !GameGlobal.Instance.IsReady) return;
var js = "(function(){try{const WU=require('Core/WindowUtil').default;" +
         "WU.QueueMessages(" + JsonSerializer.Serialize(text) + ",3);" +
         "return 'ok';}catch(e){return 'ERR:'+e;}})()";
foreach (var env in JsEnv.jsEnvs)
{
    var result = env.Eval<string>(js);
    if (result == "ok") break;
}
```

## 16. Acceptance matrix (validated)

The user confirmed the following POC behaviour:

- Config screen appears before the main menu, fully black; gamepad cannot operate the title.
- Config fields/keyboard/mouse work; server/slot persist; password is not saved.
- F9 reopens only on the title, not save select/lobby/settings/loading/run.
- Status chip appears after submit; hidden during a Breed run.
- F10 log: Received/Sent/Hints tabs, scroll, item-type colours.
- Hints tab: text box, case-insensitive autocompletion (`Noe`), Up/Down, F8/Enter.
- F7 received item: coloured log entry + native toast.
- Scene transitions preserve the overlay; no duplicate canvas.
- Runtime `Image` rendering, input isolation, and toast bridge all work after the fixes above.

Still production work (not POC blockers): real AP session wiring, server hints, gamepad text
input, English string table, DLC/adoption/victory dialogs, and the non-modal log split.
