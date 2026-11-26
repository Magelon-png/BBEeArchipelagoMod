# Discovery 14 — In-game UI for the Archipelago mod

> Issue: [Magelon-png/BBEeArchipelagoMod#14](https://github.com/Magelon-png/BBEeArchipelagoMod/issues/14)
>
> Goal: establish how the mod presents Archipelago information in-game (connection status,
> received items, location checks, DeathLink/trap notifications, victory), per the V1
> requirement that UI lives in-game.
>
> Status: **discovery + validated POC (2026-11-23)** — the UI stack, input model,
> localization, notification and scene lifecycle were established from the game's JavaScript,
> the IL2CPP metadata in `dlls/` and the UI window/prefab model. A throwaway `BbEeUiPoc` was
> built outside the repository and **validated by the user**, including a pre-main-menu
> configuration screen, item-type log and autocompleting hint selection. The reusable
> implementation notes are in
> [`docs/reference/14-ui-poc-implementation.md`](../reference/14-ui-poc-implementation.md).
>
> **One earlier assumption is corrected:** the V1 UI must **not** be an IMGUI (`OnGUI`)
> overlay. The game's UI is uGUI, and Unity composites Screen Space - Overlay canvases
> **after** IMGUI, so an `OnGUI` panel draws behind the game's own UI. §2 explains why; the
> recommendations in discovery 06 and 21 that say "IMGUI" are corrected in §11.

## 0. Answers at a glance

| Issue question | Answer |
|---|---|
| Which UI framework does the game use? | **uGUI + TextMeshPro**, managed by a custom **`NOAH.UI.UIManager`** (prefab windows, `UIWindowBase`, Puerts JS bindings), DOTween animations, a 20-layer canvas splitter and NOAH style sheets. UI Toolkit assemblies are present but the game UI is not built with them. |
| Is there an existing mod/plugin UI pattern in this codebase? | **No.** `Plugin.cs` is the bare BepInEx IL2CPP stub; there is no MonoBehaviour host, no UI folder, no config, no game-assembly references and no assets. This document defines the pattern; the implementation issue adds it. |
| How are mod-provided panels added safely? | Build a **runtime uGUI canvas** (`Canvas` + `CanvasScaler` + TMP) on a `DontDestroyOnLoad` root, with `ScreenSpaceOverlay` and a sorting order above the game's canvases. Do **not** ship a game prefab (`UIWindowBase`) in V1: that needs an AssetBundle, a prefab path in the game's asset manager and a Puerts `BindingObject`. Do **not** use IMGUI for the user-facing layer. |
| How to overlay notifications without breaking input? | Use the game's own **`WindowUtil.QueueMessages` toast roller** for transients and **`WindowUtil.ShowDialogOK/YesNo` (`DialogBox`)** for decisions. Both are already input-safe and gamepad-ready. The custom canvas is **display-only**: no `GraphicRaycaster`, no raycast targets, no second `EventSystem`, no custom gamepad navigation in V1. |
| Scaling, localization, fonts? | `CanvasScaler` with `UIManager.GetReferenceResolution()` and `MatchWidthOrHeight`; TMP with `TMP_Settings.defaultFontAsset` (the same font the game uses); mod strings in a small English-only `ui_strings.json`; game names via the game's own localization (they may follow the game language). |
| Where should persistent elements live? | Title/save-select and lobby: a small AP status chip. In-run: a status **dot** only (default), with toasts as the primary feedback. Pause menu: **not injected in V1** (it is a native window and would need prefab/JS patching); the F1 details panel is separate. |
| How to show item / location / trap / DeathLink messages? | Native toasts with a **2–4 s** lifetime, deduped and batched; **no toast for the #17 replay**; deterministic strings for DeathLink (`DeathLink received from {source}`) and traps (`Trap: {name}`); blocking problems use a native `DialogBox` that stays until confirmed. |
| What are the scene-change risks? | Game windows are cached, recycled and destroyed per scene; `FloatingUI` explicitly clears its children on `PreSceneUnload`; `CloseAllFloatingWindowsOnSceneSwitch` recycles top windows. A root `DontDestroyOnLoad` canvas survives, but must be revalidated/rebuilt on `NOAH.Scene.SceneManager.PostSceneLoad`, must not hold scene references, and must hide itself while a blocking dialog/loading/movie window is on top (a topmost custom canvas may be above the native `DialogBox`). |
| Verdict | **Runtime-built uGUI overlay + native toasts/dialogs.** No IMGUI, no game prefabs, no custom interactive uGUI in V1. |

## 1. The game's UI stack

### 1.1 Framework: uGUI + TextMeshPro + NOAH.UI

The game is Unity IL2CPP with a JavaScript game layer (Puerts/V8). The UI is **uGUI**:

| Evidence | What it shows |
|---|---|
| `core/uiutil.js` | `csharp.UnityEngine.UI.*`, `UIUtility`, `UIManager`, `AcquireWindow`, `FindWindow`, `RecycleWindow`, `Canvas`, `RectTransform`, DOTween. |
| `window/*.js`, `widget/*.js` | 829 references to `TMPro.TextMeshProUGUI`, 292 to `UnityEngine.UI.Image`, 237 to `UnityEngine.UI.Button`, plus `RawImage`, `Toggle`, `Slider`, `ScrollRect`, layout groups. |
| `core/uiwindowbase.js`, `core/delegatedbehaviourwrapper.js` | Every window is a prefab with a `UIWindowBase`-derived C# component; the JS class is bound through the prefab's `JsInjector.BindingObject`. |
| `manager/tsuimanager.js` | `TsUIManager` is the JS-side bootstrap of `NOAH.UI.UIManager`; it acquires `FloatingUI`, `Instructions`, `InputLock`, `OverlayInfoUI` and subscribes to `OnWindowInited`/`OnWindowUninited`/`OnTopWindowChange`. |
| `UnityEngine.UIElementsModule.dll`, `ChocDino.UIFX.UITK.dll` | UI Toolkit is present, but the game UI is not using it (only a shader bridge type exists); do not build the AP UI on it. |

The UI vocabulary:

| Concept | Type / file | Meaning |
|---|---|---|
| UI manager | `NOAH.UI.UIManager` (`Assembly-CSharp`) | Singleton that owns the root canvas, window prefabs, the window cache and the normal/overlay roots. |
| Window | `NOAH.UI.UIWindowBase` + a JS class | A prefab instance. JS lifecycle callbacks: `SetupWindow`, `InitWindow`, `UninitWindow`, `OnEnable`, `OnDisable`, `UpdateWindow`, `BackWindow`, `PreLoadWindow`. |
| Window config | `NOAH.UI.UIWindowConfig` | Per-prefab flags: `FullScreen`, `Penetrate`, `TouchCompatible`, `UsePointer`, `AllowActorControl`, `DontDestory`, `ShowRollingMessage`, `SortingOrder`, `BlockSidePrompt`, `KeepCurrentMessage`, … |
| Binding | `JsInjector.BindingObject` | `U.GetBindObj(go, JsClass)` resolves the prefab's `JsInjector` component and returns its `JSObject` binding; `JsBehaviour` drives the `Awake`/`Start`/`Update` callbacks. |
| Canvas roots | `UIManager.CanvasRoot`, `WindowNormal`, `WindowOverlay`, `WindowBlackEdge`, `m_windowCache` | The root canvas and its three child roots; the cache holds recycled windows. |
| Canvas layering | `NOAH.UI.UICanvasLayerSplitter`, `LayerHelper.ESortingLayer` | 20 sorting-layer ids `CanvasLayer_0` … `CanvasLayer_19`, plus scene/actor/effect layers. The UI manager splits canvases into layers. |
| Toasts | `Window/MessageRoller`, `Widget/MessageSlot` | A rolling queue of short messages; `WindowUtil.QueueMessages` is the public helper. |
| Dialogs | `Window/DialogBox` | The native modal with Confirm/YesNo, gamepad input and an input-group stack. |
| Style/fonts | `NOAH.UI.UIStyleSheet`, `TMPro.TMP_Settings` | TMP style tiers, language lists, font assets and font size/scale tiers. |
| Input | Rewired + `GamePlay.GameInputManager` + `GamePlay.InputGroup`/`InputGroupRoot` | Not Unity's `EventSystem` navigation; the game has its own input groups and action locks. |

### 1.2 Window lifecycle (why a mod cannot just "make a window")

`UIUtil.AcquireWindow(JsClass)` calls `UIManager.AcquireWindow(class.name)`; the manager:

1. looks in the window cache (`FindWindowFromCache`), then in the active windows (`FindWindow`);
2. otherwise creates the prefab (`CreateWindow`) from the manager's `m_windowPath` / `m_widgetPath` through the game asset manager;
3. calls `UIWindowBase.Setup()` / `Init()` and the JS `SetupWindow`/`InitWindow` callbacks;
4. on close, `RecycleWindow` returns it to `m_windowCache` (or destroys it) and calls `Uninit`.

`UIManager` also has `DestroyAllWindows`, `DestroyCachedWindows`, `DestroyWindow`,
`RecycleWindow`, `SetWindowVisibleByCanvas`, `TopWindow`, `GetAllWindows`, `AttachWindow`.
The JS `CloseAllFloatingWindowsOnSceneSwitch` recycles top `WindowNormal` windows whose name
does not contain `BattleUI` on a scene switch. This is why a mod window created through
`UIManager` would need a prefab **and** would be recycled on scene changes; a runtime-built
canvas outside the window system is simpler and more stable.

### 1.3 Canvas, sorting and z-order

The manager owns one root canvas (`CanvasRoot`) with a `CanvasScaler` and three child roots:
`WindowNormal`, `WindowOverlay`, `WindowBlackEdge` (plus the window cache). The UI is split
into up to 20 canvas sorting layers (`LayerHelper.ESortingLayer.CanvasLayer_0` … `_19`).

Observed API:

```csharp
Canvas CanvasRoot;
CanvasScaler m_canvasScaler;
Transform WindowNormal;        // normal windows
Transform WindowOverlay;       // overlay windows
Transform WindowBlackEdge;     // full-screen fade/black edge
Vector2 GetReferenceResolution();
Vector2 GetCanvasResolution();
float GetCanvasVerticalScale();
Padding GetWindowPadding(bool autoAspectRatio);
```

The root canvas render mode is a **serialized prefab value** (not in the DLL metadata).
Because the game uses many sorting layers and a dedicated camera (`m_camera`,
`CustomCamera`, `SetOrthographic`), it is likely Screen Space - Camera or a camera-based
canvas; this is a runtime-verification item (§8). It does not change the recommendation:
a **root Screen Space - Overlay canvas with a high `sortingOrder`** is rendered above the
game's canvases when its order is higher (Screen Space - Camera canvases are always below an
Overlay canvas); confirm the exact ordering in the build.

`UIWindowConfig` gives the per-window z/input policy. `FullScreen` and `Penetrate` are useful
hints but **not** reliable modal tests:

| Field | Meaning for the AP overlay |
|---|---|
| `FullScreen` | A full-screen layout (title, save select, lobby, loading, movie). Do **not** hide the chip just because this is true: the title/save-select/lobby are full-screen and must show it. Use it only together with a known blocking-window name. |
| `Penetrate` | Input pass-through hint. A normal menu also captures input, so it does not reliably distinguish a modal; do not use it alone. |
| `DontDestory` | The window survives scene unloads — the game's own floating windows use this; do not assume it for arbitrary windows. |
| `SortingOrder` | Per-window order inside its canvas layer. |

The reliable modal signal is a **known blocking-window name**: `DialogBox`, `Loading`,
`FullScreenMovie`, `MessageTipWithAudio`, `PromptDetail`, `InputLock` (see §6.1).

### 1.4 Input: Rewired, input groups and action locks

The game does **not** use Unity's `EventSystem` for gamepad navigation. It has:

- `GamePlay.GameInputManager` (`SingletonBehaviour<GameInputManager>`) with Rewired players,
  `InputCmd`, `SetAllActionLock`, `SetUIActionLock`, `CleanLock`, `IsWindowInputGroupActive`,
  `GetUIActionLockFlag`, and `OnDualModeChanged`.
- `GamePlay.InputGroup` / `GamePlay.InputGroupRoot` with `PushSortOrder`/`PopSortOrder`;
  `UIWindowBase.TopInputGroupRoot()` / `RestoreInputGroupRoot()` are the window-level
  push/pop pair, and `DialogBox` uses them.
- `NOAH.Input.LockFlag`:
  `None=0`, `AsyncLoading=1`, `ScriptRequire=2`, `NetworkLoading=4`, `GameLoading=8`,
  `ScriptRequireHide=0x10`, `SpecialLogic=0x20`, `Cinema=0x40`, `Dialog=0x80`,
  `LogView=0x200`, `NodeCanvas=0x400`.
- `Window/InputLock`: the blocker window that reacts to `DB.Input.UILockFlags` and shows the
  spinner/blocker. `InputLock.OnUIInputLockFlagsChange` excludes `ScriptRequire`,
  `AsyncLoading`, `ScriptRequireHide`, `Cinema` and `Dialog` from the common indicator.

Consequences for a mod overlay:

- A display-only canvas with no `GraphicRaycaster` and no raycast targets cannot steal input
  from the game; the game's Rewired/input-group path is untouched.
- The earlier POCs used `UnityEngine.Input.GetKeyDown` for F7–F12 hotkeys, so the legacy
  keyboard path is active; use it for the F1 debug panel. Do not bind a gameplay action to
  the same key.
- A custom interactive uGUI panel would have to join the game's `InputGroup` stack
  (`PushSortOrder`) and use `GamePlay.ButtonAction`/`UIUtil.Select`; a plain
  `UnityEngine.UI.Button` outside an input group is not reachable by gamepad.
- Do **not** create a second `EventSystem`; the game already has a Rewired event system.
- If a future interactive panel is added, acquire a UI lock
  (`GameInputManager.Instance.SetUIActionLock(LockFlag.ScriptRequire, true)` or `LogView`)
  while it is open and release it on close and on `PreSceneUnload`. `ScriptRequire` does not
  show the input-block indicator; `LogView` does. For V1, avoid this entirely: the F1 panel
  is display-only.

### 1.5 Strings and fonts

| Piece | Evidence | Use |
|---|---|---|
| `Localization.LocalizationManager` | `GetString(key)`, `IsExist`, `Language`, `Reload`, `LoadLocaleData(byte[])` | The game's localization table. The game language is observed as `chs` in `Login`; the mod does not read it for its own strings and does not inject mod keys into it in V1. |
| `NOAH.UI.UILocale` | `m_localeKey`, `RefreshText` | A component that localizes a TMP text from a key. |
| `U.GetLocale(key, ...)` | `core/util.js` | The JS accessor used everywhere; returns the key if missing. |
| `TMPro.TMP_Settings` | `defaultFontAsset`, `fallbackFontAssets`, `instance`, `GetSettings()` | Use the game's default TMP font asset for the custom canvas. |
| `NOAH.UI.UIStyleSheet` | TMP style tiers, `languages`, font size/scale tiers | The game's text styling; the custom canvas can stay on the default font/size. |
| `MessageSlot` | `TextContent.TextAuto(t.text)` | Native toasts use the game's TMP text auto-fit; pass plain text, not a localization key. |

The mod must ship its own strings and **supports English only**. `ui_strings.json` is an
embedded default with an optional config override and contains a single `en` table:

```json
{
  "version": 1,
  "default": "en",
  "strings": {
    "en": {
      "status.connecting": "AP: connecting...",
      "status.connected": "AP: seed {seed} | slot {slot}",
      "toast.item": "Item: {item}",
      "toast.location": "Checked: {location}",
      "toast.trap": "Trap: {trap}",
      "toast.deathlink": "DeathLink received from {source}",
      "dialog.adopt": "Existing save without an AP ledger. Adopt it? Progression will be rebuilt; effects will not be replayed.",
      "dialog.dlc": "Missing DLC: {packs}. This seed needs them.",
      "dialog.victory": "Victory! You cleared the seed with {count} characters."
    }
  }
}
```

There is no language switcher and no game-language lookup: `ApUiStrings` always loads
`en`. Do **not** add translated tables or hard-code non-English strings in C# unless the
English-only scope is deliberately changed. Game-provided names (characters, items,
resources) still use the game's own localization via the JS bridge
(`ResourceUtil.GetName(EResourceType, id)`), so they may render in the game's language
(for example Chinese on a `chs` client); that is game content, not mod UI text. The AP
world may publish stable English display names in `slot_data`; see §11.

### 1.6 Native notifications: MessageRoller and DialogBox

**Toasts** — `WindowUtil.QueueMessages(text, priority = 2, forceQueue = false)`:

```js
static QueueMessages(text, priority = 2, forceQueue = false) {
  let roller = UIUtil.FindWindow(MessageRoller) ||
               UIUtil.AcquireWindow(MessageRoller);
  forceQueue ? roller.QueueMessages(text, priority)
             : roller.QueueMessagesNoRepeat(text, priority);
}
```

- `priority` is the **duration in seconds** (`MessageInfo { text, duration }`); the roller
  enforces a minimum of 1 s and a `minInterval` of 1 s between slots.
- `QueueMessagesNoRepeat` drops a message already queued or currently shown; `forceQueue`
  bypasses that.
- `MessageSlot` fades in, waits `duration`, fades out and recycles. The window is acquired
  on demand, so no scene-lifetime ownership is needed.
- This is the same channel the game uses for rewards, network tips and input-source changes;
  it is safe during gameplay and does not block input.

**Dialogs** — `WindowUtil.ShowDialogOK(message, callback?, yesTag?, title?)` and
`WindowUtil.ShowDialogYesNo(message, yesCallback?, noCallback?, title?, ...)` /
`ShowDialogOKAsync` / `ShowDialogYesNoAsync`:

- One `DialogBox` at a time; `DialogBox` calls `TopInputGroupRoot()` on init and
  `RestoreInputGroupRoot()` on uninit; it uses `GamePlay.ButtonAction` so it is
  **gamepad-navigable**.
- `yesTag`/`noTag` are localization keys for the button labels; use the defaults
  (`Confirm`/`Cancel`) and put the actual message in the body. Custom button labels need a
  game localization key.
- `ShowDialogAsync` throws if a second Confirm dialog is opened; the UI host must serialize
  dialogs.
- `DialogBox` is a normal game window, so a custom root Overlay canvas with a high sorting
  order may sit above it; the overlay must hide itself while a dialog is open (§6).

**Avoid** `MessageTipWithAudio`/`ShowGuideMsgTip` for AP messages: the guide path sets
`GameGlobal.SetFlag("ForbidConsoleInteract", true)` and blocks input; it is a
tutorial/guide channel, not a notification channel.

### 1.7 Scene lifecycle

Scenes observed in the JS include `SceneLogin`, `SceneLobby`, `SceneLobbyConsole`, `SceneFight`,
`ScenePvp`, `ScenePvpBoss`, `ScenePvpBreed`, `SceneCoopBoss`, `SceneWait`, `SceneTransition`,
`SceneLoadingConsole`, `ScenePlot`, `SceneLoadEnd`, `SceneLite`, `Benchmark`, `BattleTryout`.
The `SceneUIHeroSelect`/`SceneUIHeroSkin`/`SceneUIFinishRoom`/`SceneUIFesSelect` strings are
additive UI scenes or map elements (`SceneUIRoot` is a lobby map element, not a scene); they
do not change the lifecycle rules.

`NOAH.Scene.SceneManager` (in `Assembly-CSharp`) exposes static events:

```csharp
public static event SceneEvent PreSceneLoad;    // Action<string>
public static event SceneEvent PreSceneUnload;  // Action<string>
public static event SceneEvent PostSceneLoad;   // Action<string>
public static event SceneEvent PostSceneUnload; // Action<string>
```

`NOAH.Scene.SceneBase.CurrentScene.SceneName` gives the current scene. The JS
`TsGameGlobal.LoadSceneAsync` uses `SceneManager.LoadScene` and shows the `Loading` window
around it; the `Loading` window survives the load (it is a cached `UIManager` window), which
confirms that `UIManager` is a persistent singleton while individual windows are recycled.

Two explicit game-side cleanup paths matter:

| Path | What it does | Consequence |
|---|---|---|
| `Window/FloatingUI.OnPreSceneUnload` | `UIUtil.TraverseChildren(this.CsObj.transform, e => e.gameObject.ClearChildren())` except `UIAreaMask` | Anything parented under `FloatingUI` is deleted before a scene unload. Do not put the AP chip there without rebuilding. |
| `CloseAllFloatingWindowsOnSceneSwitch` (JS) | recycles `TopWindow()` while its name does not contain `BattleUI` | Game windows are recycled on scene switch; do not cache them across scenes. |
| `UIManager.DestroyCachedWindows` / `m_windowCache` | destroys cached windows | A cached game window reference can become a destroyed object. |

## 2. Why the V1 overlay must not be IMGUI

The obvious mod implementation is `OnGUI`/`GUILayout` from the BepInEx plugin. It is the
wrong tool for this game:

- The game UI is uGUI. Unity composites **Screen Space - Overlay canvases after IMGUI**
  (the same limitation is documented in modding notes for other uGUI games, e.g.
  [Besiege's overlay-UI notes](https://github.com/anton-scholten/Besiege-Modding-AI-notes/blob/main/notes/09-overlay-ui.md)). An AP status chip or panel rendered
  with `OnGUI` would sit behind the game's HUD/menus and be invisible exactly where it is
  needed.
- If the game root canvas is Screen Space - Camera, IMGUI may happen to draw above it, but
  that is a build-specific accident, not a contract. Do not depend on it.
- IMGUI has no game font/style, no TMP layout, no safe-area/scaler integration and no
  gamepad story; it would look foreign and would duplicate work the game already does.

IMGUI is acceptable only for a **developer-only** log/console when the game UI is hidden
(e.g., a debugging overlay behind the title), and is not part of the V1 surface. The V1
user-facing layer is a runtime uGUI canvas (§3.1) plus the game's native toasts/dialogs.

## 3. Safe injection points

### 3.1 Recommended: a runtime uGUI overlay canvas

Build a small canvas at runtime from C#; it needs no prefab, no AssetBundle and no JS
binding. It lives outside the game's window system, so `CloseAllFloatingWindowsOnSceneSwitch`
and the window cache cannot recycle it.

```csharp
// Host: created from Plugin.Load via AddComponent<ApUiHost>()
// (BepInEx IL2CPP BasePlugin.AddComponent<T>() puts it on BepInEx_Manager).
var root = new GameObject("APOverlay", typeof(RectTransform));
UnityEngine.Object.DontDestroyOnLoad(root);

var canvas = root.AddComponent<Canvas>();
canvas.renderMode = RenderMode.ScreenSpaceOverlay;
canvas.sortingOrder = 30000;                 // above the game's canvases

var scaler = root.AddComponent<CanvasScaler>();
scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
var refRes = UIManager.Instance.GetReferenceResolution();
scaler.referenceResolution = refRes.x >= 100 ? refRes : new Vector2(1920, 1080);
scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
scaler.matchWidthOrHeight = 0.5f;

// A display-only text; no GraphicRaycaster, no raycast targets.
var textGo = new GameObject("Status", typeof(RectTransform));
textGo.transform.SetParent(root.transform, false);
var text = textGo.AddComponent<TextMeshProUGUI>();
text.font = TMP_Settings.defaultFontAsset;
text.fontSize = 18;
text.color = Color.white;
text.alignment = TextAlignmentOptions.TopLeft;
text.raycastTarget = false;
text.text = "AP: connecting...";
```

Guidance:

- **Wait** until `UIManager.Instance != null`, `TMP_Settings.instance != null` and
  `GameGlobal.Instance.IsReady` before building; the UI host retries in `Update`.
- **Anchor** elements with normalized anchors (`anchorMin/anchorMax/pivot`) and scaled
  `sizeDelta`; do not use fixed pixel positions. Default the chip to the top-right with a
  24 px margin; make the anchor/offset configurable.
- **Scale** with `UIManager.GetReferenceResolution()`; test 1280×800 (Steam Deck), 1920×1080,
  2560×1440, 3840×2160 and 21:9.
- **Font**: `TMP_Settings.defaultFontAsset`; the game's font asset covers the game's
  languages. The mod's own strings are English/ASCII, so no CJK glyph check is needed for
  mod text; game names use the game's font.
- **Color**: a translucent panel (`Image.color = ...`) behind the text. A runtime `Image` with
  `sprite = null` did **not** render in this build (the POC's blocker, panel and field
  backgrounds were invisible until each `Image` was given a real sprite). Create a 1×1 white
  `Texture2D`/`Sprite` at runtime, assign it to every `Image`, and optionally copy a game UI
  material (for example the `InputLock` blocker's material); then tint with `Image.color`.
  `raycastTarget = false` on every non-interactive graphic.
- **No `GraphicRaycaster`** for the display-only chip. If a future interactive panel needs
  one, add it only while the panel is open and remove/disable it on close.
- **Sorting**: `sortingOrder = 30000` (the short max is 32767). If the game's overlay canvas
  uses an override order near the max, raise/lower after a runtime check. Do not put the
  chip on a 3D/world-space canvas.
- **Modal coexistence**: a root Overlay canvas may be above the native `DialogBox`; hide the
  chip and close the F1 panel while a known blocking window is on top (`DialogBox`, `Loading`,
  `FullScreenMovie`, `MessageTipWithAudio`, `PromptDetail`, `InputLock`). Keep the chip on the
  title/save-select/lobby screens even though they are full-screen (§6).

If the project later wants the chip to inherit the game's canvas scaling/padding, attach it
under `UIManager.Instance.WindowOverlay` with `UIUtil.AttachUI`/`AttachWindow`; but then it
is below dialog windows and must be re-attached after scene unloads. The root Overlay canvas
is the simpler, more robust V1 choice.

### 3.2 Native toasts through a Puerts bridge

The mod is C#; the toast helper is JS. Use the same bridge pattern that #17 validated:

```csharp
// Called on the Unity main thread, never from the AP socket thread.
string js = $"(function(){{" +
            $"  const WU = require('Core/WindowUtil').default;" +
            $"  WU.QueueMessages({JsonSerializer.Serialize(text)}, {durationSeconds});" +
            $"  return 'ok';" +
            $"}})()";
jsEnv.Eval<string>(js);   // Eval<string>, not Eval<object> (see #17 §7.4)
```

- Install once per `Puerts.JsEnv` (the game may create several; iterate `JsEnv.jsEnvs`) after
  `GameGlobal.Instance.IsReady`; re-install on a game restart, not on a scene load.
- `JsonSerializer.Serialize(text)` avoids quote/injection bugs in the snippet.
- Fail gracefully: log once, set a `nativeToastsUnavailable` flag, and let the custom canvas
  show its own transient text (or at least the F1 history).
- The same bridge can call `ShowDialogOK`/`ShowDialogYesNo` for native dialogs (§3.3).

### 3.3 Native dialogs through the same bridge

For a blocking problem (DLC missing, seed/session mismatch, adoption, fatal AP error), use
`DialogBox`, not a custom canvas:

- It is gamepad-navigable and input-modal.
- It uses the game's localization for the buttons and title.
- It is already used by the save/import and Breed-prep flows.

Fire-and-forget OK:

```js
(function () {
  const WU = require('Core/WindowUtil').default;
  WU.ShowDialogOK(<json text>);   // default Confirm button/title
  return 'ok';
})()
```

A decision (adoption, "open store / disconnect") needs the result in C#. Use a static C#
bridge method and a Promise in JS:

```js
(function () {
  const WU = require('Core/WindowUtil').default;
  WU.ShowDialogYesNoAsync(<json text>, null, null).then(function (ok) {
    CS.BbEeArchipelagoMod.ApUiBridge.OnDialogResult(<json requestId>, !!ok);
  });
  return 'ok';
})()
```

- Register `ApUiBridge` with `ClassInjector.RegisterTypeInIl2Cpp` and use a public static
  method; this is the static-bridge pattern from #17.
- Serialize dialogs in the host: `ShowDialogAsync` throws if a second Confirm dialog is
  opened. Queue at most one blocking dialog; a blocking error supersedes a pending informational
  dialog.
- Use the default button tags (`Confirm`/`Cancel`); put the custom wording in the message.

### 3.4 Not recommended in V1

| Option | Why not |
|---|---|
| Ship a `UIWindowBase` prefab via an AssetBundle and register it with `UIManager` | Needs a prefab, a `BindingObject`/Puerts wrapper, a path in the game's asset manager, and a JS class; the prefab path and window name are game-version-coupled. High cost for a status chip. |
| Patch the pause menu / title menu to add an AP entry | The menus are native prefabs; a runtime injection would need to find the window and attach a `Selectable`, then join the `InputGroup` stack. Defer until a real requirement exists. |
| IMGUI overlay | Behind uGUI Screen Space - Overlay (§2). |
| UI Toolkit (`UIDocument`/`PanelSettings`) | Present in the build but unused by the game; no game style/font/input integration; adds a second UI system. |
| A full custom interactive uGUI menu | Gamepad navigation, focus, audio and input locks all need the game's `InputGroup`/`ButtonAction` stack; a display-only overlay + native dialogs covers V1. |

## 4. Proposed minimal V1 UI surface

| Surface | Where | Implementation | Default | Input | Source |
|---|---|---|---|---|---|
| AP status chip | Title/save-select, lobby/prep | Custom canvas text + colored dot | On | None | #22 connection state, seed/slot, items/checks |
| In-run status dot | In-run (Breed) | Custom canvas 8×8 `Image` | On | None | #22 connection state |
| In-run text chip | In-run | Custom canvas text | **Off** (config) | None | Same; avoids covering HP/skills |
| F1 details panel | Any non-blocking screen | Custom canvas text block | On (F1) | Keyboard toggle only; read-only | All events + last errors |
| Item toast | Any | Native `QueueMessages` | On | None | #17 live item stream |
| Location toast | Any | Native `QueueMessages` | **Off** (config) | None | #7/#8/#9 local checks |
| Trap toast | In-run | Native `QueueMessages` | On | None | #13 |
| DeathLink toast | In-run | Native `QueueMessages` | On | None | #12 |
| Connection toast | Any | Native `QueueMessages` | On | None | #22 |
| Error/adoption/DLC dialog | Any / save load | Native `DialogBox` | On | Gamepad | #6/#17/#21/#22 |
| Victory dialog | Run end | Native `DialogBox` + toast | On | Gamepad | #10 |
| Loading/movie | Any | Hidden | — | — | Detect the full-screen window |

Details:

- **Status chip** (title/lobby): `AP: seed {seed} | slot {slot} | {items} items | {checks}
  checks`, with a green/yellow/red dot. Truncate the slot name to 16 chars and show the full
  seed in F1. In the title before the AP save is selected, show `AP: waiting for save` or
  hide the chip.
- **In-run dot**: green = connected, yellow = connecting, red = disconnected/error. The dot
  is small enough to sit in a corner; do not draw a full panel over the Breed HUD by default.
- **F1 panel**: read-only; mod/AP version, server (no password), seed, slot, team, connection
  state, last error, items received, checks done, active traps, last 5 events, DLC status.
  Toggle with F1; close on `PreSceneUnload`, on a known blocking window, and on plugin unload.
  This is the support/debug surface; the AP log remains the source of truth. F1 is a
  proposal: the game may bind it to help. The earlier POCs used F7–F11 successfully; keep
  the hotkey configurable and pick a free key if F1 conflicts.
- **Toasts**: the primary feedback channel. Do not duplicate a toast and a chip update for
  the same event unless it is important (connection loss, victory). Keep the chip out of the
  `MessageRoller` lane (its position is prefab-configured); verify at runtime.
- **Pause menu**: no AP entry in V1. The F1 panel is separate and can be opened from the
  pause screen if no blocking dialog is open; this is a config/polish decision, not a
  requirement.
- **Save select**: the AP namespace already isolates the slots (#6); a screen-level chip is
  enough. A per-slot AP label would need a `WidgetArchive` patch and is out of V1 scope.

**POC exception:** the throwaway `BbEeUiPoc` adds an interactive **pre-main-menu
configuration screen** (server URL / password / slot name) to test text entry and
pre-menu gating. That is not part of the proposed V1 surface above; production can use the
game's `UniversalTextInput` or a dedicated interactive-UI issue.

## 5. Message catalog and lifetimes

`QueueMessages` duration is in seconds; the roller shows one message at a time with a 1 s
minimum interval. Durations below are the message's own lifetime, before the fade
animation.

| Event | Text (default) | Duration | Dedupe / batching |
|---|---|---|---|
| Item received (live) | `Item: {name}` / `Item: {name} from {player}` | 2 s | `QueueMessagesNoRepeat`; batch a burst: `Received {n} items: {first} (+{n-1} more)` |
| Location checked (local) | `Checked: {location}` | 2 s | Off by default; one per check; batch if a room sends several |
| Trap queued | `Trap queued: {name}` | 3 s | One per trap item; no repeat |
| Trap applied | `Trap: {name} ({rooms} rooms)` | 3 s | One per trap; the room-clear HUD also shows it (#13) |
| DeathLink received | `DeathLink received from {source}` | 3 s | Exact string (#12); `forceQueue = true` so a second link is not silently dropped |
| AP connected | `AP connected: seed {seed}, slot {slot}` | 3 s | Once per connect; no repeat |
| AP disconnected | `AP disconnected: {reason}` | 4 s | Once per transition; the chip turns red |
| AP error (non-fatal) | `AP error: {short}` | 4 s | Once per distinct error; full text in F1 |
| Victory | `Victory! Cleared with {n} characters.` | Native dialog | Dialog stays until confirmed; send the clear location before the goal (#10) |
| Adoption | `Adopted existing save; progression rebuilt, effects skipped.` | Native dialog (+ optional toast) | Dialog until confirmed; once per adoption (#17) |
| #17 replay | none | — | Historical items/locations never toast |
| Loading/full-screen | none | — | Queue until the screen is clear |

Rules:

- **Never toast the #17 replay.** On a full `index: 0` replay, only advance the cursor; on
  adoption, only show the adoption summary.
- **Batch** a burst (replay excluded) into one message; do not queue one toast per item.
- **Cap** the host's outgoing queue (e.g., 5 routine messages); merge or drop the oldest
  routine messages. Keep errors and DeathLink.
- **Dedupe** identical text with `QueueMessagesNoRepeat` (default); use `forceQueue` only for
  DeathLink/victory/connection transitions.
- **Do not toast while the `Loading` window or a full-screen movie is active**; queue and
  flush on `PostSceneLoad`.
- **Strings**: toasts take raw text; format with the mod's English `ui_strings.json`. Item
  names are AP names; game resource names can be resolved via the JS bridge if desired.
- **Length**: keep to one line; TMP may wrap, but the roller slot is small. Truncate long
  names with an ellipsis and keep the full text in F1.
- **Timing**: the roller can start a new slot every 1 s and keeps each message for 2–4 s, so
  a five-message burst clears in about 6–8 s; still batch to avoid noise.

## 6. Scene-change and lifetime handling

### 6.1 Rules

1. The custom canvas is a **root** `DontDestroyOnLoad` object. Do not parent it under a scene
   object, a game window, `FloatingUI`, or a window cache entry.
2. Never cache a `UIWindowBase`, `Transform`, `GameObject` or TMP component that belongs to a
   scene or a game window across scenes. Resolve windows by name each time
   (`UIManager.Instance.FindWindow(...)`) or use the JS helpers that acquire on demand.
3. Subscribe to `NOAH.Scene.SceneManager.PostSceneLoad` and `PreSceneUnload` (and optionally
   `PostSceneUnload`) and detach on plugin unload.
4. On `PreSceneUnload`: close the F1 panel, release any input lock, stop coroutines, clear
   pending blocking-dialog state.
5. On `PostSceneLoad`: revalidate the canvas (`if (canvas == null) Build()`), reapply the
   sorting order, re-read the reference resolution, and refresh the chip. If the canvas was
   parented under `WindowOverlay`, reattach it; if it is a root object, just verify it is
   alive.
6. Poll `UIManager.Instance.TopWindow()` at a low rate (e.g., 4 Hz) or subscribe to
   `OnWindowInited`/`OnWindowUninited`/`OnTopWindowChange` to detect a **known blocking
   window** (`DialogBox`, `Loading`, `FullScreenMovie`, `MessageTipWithAudio`,
   `PromptDetail`, `InputLock`) and hide the chip/F1 panel. Do **not** use `FullScreen` or
   `Penetrate` alone: the title, save select, lobby and menu windows are full-screen and
   input-capturing, and the chip must stay there. Treat a null `Config` as non-blocking.
   Check the **active/top** window, not a cached one: `InputLock` is acquired at boot and is
   only a blocker when its flags are set; `DialogBox`/`Loading` can be recycled after close.
   Also hide during the `WindowBlackEdge` full-screen fade (`UIManager.WindowBlackEdge` /
   `ToggleFullScreenBlack`), not just when the `Loading` window exists, and while
   `GameInputManager.Instance.GetUIActionLockFlag(LockFlag.Cinema | LockFlag.AsyncLoading |
   LockFlag.GameLoading)` is set (cutscenes/loading that do not use a window).
7. On `UIManager.Instance == null` or a destroyed canvas, rebuild lazily in `Update`; do not
   throw.
8. Keep the AP event queue thread-safe; drain it on the main thread. The AP socket thread
   must never touch Unity/Puerts.
9. Call `TsDataSaveManager.Instance.ManualSave()` only from the AP state layer, not from the
   UI. The UI is read-only.
10. On plugin unload (`BasePlugin.Unload`): unsubscribe, release locks, destroy the canvas and
    the host. Best effort; the game may not support a full plugin unload.

### 6.2 Scenario table

| Scenario | Behavior |
|---|---|
| Title → save select | Canvas persists; chip shows `waiting for save`/`connecting`; no toasts during the loading fade; F1 available. |
| Save select → lobby | `PostSceneLoad` fires; chip refreshes with the connected session; no duplicate canvas. |
| Lobby → prep → fight | Canvas persists; in-run dot on; text chip off; F1 auto-closes if a blocking dialog opens; toasts flush after the loading screen. |
| Room transition inside a run | No scene load (the stage swaps); canvas untouched; trap/room toasts still work. |
| Run end → result → lobby | Canvas persists; victory dialog is native and topmost after the chip hides; no stale F1 state. |
| Pause menu / settings | The chip stays (these are normal menus, not blocking transitions); F1 closes only if a blocking dialog opens. |
| `DialogBox` open | The custom Overlay canvas may be above it; hide the chip and close F1 before showing a dialog; restore after it closes. |
| `Loading` / full-screen movie | Hide the chip and F1; queue toasts; restore on `PostSceneLoad`. |
| `PreSceneUnload` (FloatingUI clears children) | The root canvas is not a FloatingUI child; if a future variant is attached there, rebuild on the next `PostSceneLoad`. |
| `CloseAllFloatingWindowsOnSceneSwitch` | Recycles game windows, not the root canvas; do not hold game window refs. |
| Resolution/window mode change | `CanvasScaler` handles the size; re-read `GetReferenceResolution` and re-anchor on `PostSceneLoad`/screen-size change. |
| Plugin reload / game restart | The host is recreated; the JS bridge is reinstalled; no duplicate canvas. |
| Alt-F4 / crash | No UI state is persisted; the next launch rebuilds from config. |

## 7. Risks and mitigations

| Risk | Why it matters | Mitigation |
|---|---|---|
| **Z-order** | A root Overlay canvas above the game's UI can also sit above native dialogs. | Use `sortingOrder = 30000` for visibility; hide the chip/F1 while a known blocking window (`DialogBox`, `Loading`, `FullScreenMovie`, `MessageTipWithAudio`, `PromptDetail`, `InputLock`) is on top. Verify the game root render mode in the POC. |
| **IMGUI behind the game UI** | `OnGUI` is composited before Screen Space - Overlay. | Do not use IMGUI for the V1 surface; use uGUI. |
| **Input interception** | A stray `GraphicRaycaster`/raycast target can swallow clicks or break gamepad navigation. | Display-only: no raycaster, `raycastTarget = false`. No second `EventSystem`. Native dialogs for decisions. |
| **Gamepad navigation** | A plain `UnityEngine.UI.Button` outside the game's `InputGroup` is not navigable. | V1 has no custom buttons; native `DialogBox` handles gamepad. If a custom menu is added, join `InputGroup`/`InputGroupRoot` and push the sort order. |
| **Fonts/CJK** | TMP shows boxes for missing glyphs. | Use `TMP_Settings.defaultFontAsset` and its fallbacks; the mod's own strings are English/ASCII, and game names use the game's font. |
| **Scaling/aspect** | Fixed pixel positions break on Steam Deck/ultrawide/4K. | `CanvasScaler` with the game's reference resolution, normalized anchors, configurable margins; test 16:10/21:9/4K. |
| **Safe area** | Notches/rounded corners on some devices. | PC is safe; optionally add `NOAH.UI.UISafeAreaFitter` or use `Screen.safeArea`; keep margins generous. |
| **Localization** | The game's keys do not include mod strings; translated tables add unsupported maintenance. | V1 is English-only: one `ui_strings.json` `en` table; no game-table injection and no language switching. |
| **Dialog behind the overlay** | Native `DialogBox` may be below a topmost custom canvas. | Hide the overlay on known blocking-window detection; restore after close. Serialize dialogs. |
| **Cursor/pointer** | The game's cursor is a game UI element and can be below a large opaque custom panel. | Keep the chip/F1 panel small and translucent; no full-screen opaque overlay in V1. If a future panel is interactive, draw its own cursor or hide the game cursor while it is open. |
| **Runtime `Image` invisible** | A runtime-created `Image` with no sprite rendered nothing in the POC; only TMP text was visible. | Give every runtime `Image` a real sprite (1×1 white `Texture2D`/`Sprite`) and optionally a game UI material; tint with `Image.color`. |
| **Scene destruction** | Game windows are recycled/destroyed; `FloatingUI` clears children. | Root `DontDestroyOnLoad` canvas; revalidate on `PostSceneLoad`; no cached scene refs; rebuild if null. |
| **Game updates** | Prefab names, JS module paths, window names and `UIWindowConfig` fields can change. | The runtime canvas is immune to prefab paths; keep the JS bridge optional with a fallback; log bridge failures; isolate game-name strings in one file. |
| **Puerts limitations** | `Eval<object>` failed in #17 (`MethodInfoStoreGeneric_Eval...`); JS calls must be on the main thread. | Use `Eval<string>`; drain the AP queue on the main thread; never call from the socket. |
| **Performance** | Per-frame TMP updates/allocations cause hitching. | Update the chip only on state changes; refresh F1 at ≤2 Hz; no `OnGUI`; cap the event queue. |
| **Multiple dialogs** | `ShowDialogAsync` throws if a Confirm dialog is already open. | One dialog queue; a blocking error supersedes informational dialogs. |
| **Password/privacy** | The AP server password must not appear in UI/logs. | Never display or log the password; show host/port and seed/slot only. |
| **Platform differences** | Mobile/console UI uses different reference resolutions and input. | V1 targets PC/Steam; use `UIManager.GetReferenceResolution` rather than hard-coded 1080p; keep the overlay optional via config. |

## 8. Runtime verification (POC — built and validated)

A throwaway `BbEeUiPoc` was built outside the repository and validated by the user. The DLL
is `dist/BbEeUiPoc.dll` in the throwaway POC folder. The reusable implementation reference is
[`docs/reference/14-ui-poc-implementation.md`](../reference/14-ui-poc-implementation.md). The
POC deliberately goes beyond the proposed V1 surface to test the harder pre-menu case: a
**configuration screen** with **server URL / password / slot name** fields before the main
menu is usable, plus a **Received / Sent / Hints log** with item-type colours and an
autocompleting hint search. The production V1 surface is still display-only; the interactive
screens are a POC extension that can later be replaced by the game's `UniversalTextInput` or a
dedicated interactive-UI issue.

### 8.1 POC artifact and behavior

- A `UiPocHost` MonoBehaviour is created with `Plugin.AddComponent<UiPocHost>()`; it waits
  for `UIManager.Instance` and `TMP_Settings.defaultFontAsset`.
- It builds a root `ScreenSpaceOverlay` canvas at `sortingOrder = 30000` with a fully opaque
  black full-screen blocker, a centered 780×520 panel and a top-right status chip.
- The configuration screen is the first interactive UI: it appears over the title/login and
  locks the game's UI/action input with `LockFlag.ScriptRequire | LockFlag.LogView` (reapplied
  periodically because the title flow can clear `ScriptRequire`). It also disables the active
  `InputGroup` components while open, so gamepad input cannot operate the title, and restores
  them on submit.
- Fields: server URL (required), password (masked; **not persisted**), slot name (required).
  `Tab`/`Shift+Tab`, arrows, `Home`/`End`, `Backspace`/`Delete`, `Enter`; mouse click selects
  a field; the **Continue** button is disabled-looking until server+slot are valid.
- On submit it writes `BepInEx/config/BbEeUiPoc/config.json` (server/slot only), hides the
  full-screen blocker, releases the input lock, restores the cursor, shows the status chip
  and calls `WindowUtil.QueueMessages` through an `Eval<string>` Puerts bridge.
- `F9` reopens the screen on the **title screen only** (not the save-select screen, lobby
  or a run).
- `F10` toggles a **modal Archipelago log** panel with three tabs: **Received** items,
  **Sent** items (location checks) and **Hints**. `F11` cycles tabs; the mouse wheel
  scrolls. While it is open the same input isolation as the config screen is applied, so
  keyboard selection does not reach the game. Item names are coloured by Archipelago
  classification (progression purple, useful blue, filler cyan, trap red). The Hints tab
  has a text box with case-insensitive autocompletion proposals over the item names
  (`Noe` matches every item containing `Noe`); `Up`/`Down` selects a proposal and
  `F8`/`Enter` hints it. The selection is added locally and raises
  `PocLogUi.HintRequested` for the future AP client. Demo data seeds the log and
  candidates; `F7` simulates a received item to exercise the log entry and the native
  `Item: <name>` toast.
- The top-right status chip is hidden while a Breed run is active (including
  rest/shop/event rooms) and returns in the lobby.
- Logs `BepInEx/config/BbEeUiPoc/poc.log`: `UI_STACK`, `TMP_FONT`, `TOP_WINDOW`, `JS_ENVS`,
  `CONFIG_OPEN`, `INPUT_LOCK on/off`, `INPUT_GROUPS_SCAN`, `INPUT_GROUPS_BLOCKED`,
  `CONFIG_SAVED`, `TOAST_EVAL`, `LOG_DEMO_SEEDED`, `LOG_OPEN`, `LOG_TAB`,
  `LOG_RECEIVED`/`LOG_SENT`/`LOG_HINT`/`LOG_HINT_SENT`, `POST_SCENE_LOAD`.

This build covers the configuration screen, canvas z-order, text entry, input lock, status
chip, received/sent/hints log panel, native toast and scene persistence. It does **not**
implement the F1 details panel or a native `DialogBox` layering test; those remain follow-up
checks.

### 8.2 Validation and follow-ups

Validated by the user on 2026-11-23:

- The configuration screen appears before the main menu is usable, on a fully black
  background; the gamepad cannot operate the title while it is open.
- Server URL / password / slot name entry, validation, masking, save/reload of server+slot
  (password not saved), and input release on **Continue**.
- `F9` reopens only on the title screen; it does nothing in the save select, lobby, settings,
  loading, or a run.
- The status chip appears after submit and is hidden during a Breed run (including
  rest/shop/event rooms), returning in the lobby.
- `F10` log tabs, item-type colours, scrolling, modal input isolation.
- Hints tab text box: case-insensitive autocompletion (`Noe`), `Up`/`Down`, `F8`/`Enter`.
- `F7` received item: coloured log entry and native item toast.
- Scene transitions keep one overlay; no duplicate canvas; input/cursor are restored.

Still production work (not POC blockers):

- The real AP session (#22) and packet-level item/hint feed.
- Server-side hint requests and rendering the returned found/not-found state.
- Gamepad text entry (the POC is keyboard/mouse only).
- The blocking-window (`DialogBox`/`Loading`/movie) hide check for the chip on every screen.
- The native `DialogBox` layering test.
- Localization table and final strings.
- DLC/adoption/victory dialogs and the non-modal read-only log split.

## 9. Evidence index

### JS (game dump)

| Symbol | File |
|---|---|
| `TsUIManager`, `UIManager` bootstrap, `AcquireWindow(FloatingUI)` | `manager/tsuimanager.js` |
| `UIWindowBase`, lifecycle callbacks, `TopInputGroupRoot` | `core/uiwindowbase.js` |
| `UIUtil` (`AcquireWindow`, `FindWindow`, `RecycleWindow`, `SetWindowVisible`, `AttachUI`, `CreateWidget`) | `core/uiutil.js` |
| `WindowUtil.QueueMessages`, `ShowDialog*`, `ShowMessageTipWithAudio` | `core/windowutil.js` |
| `MessageRoller`, `MessageInfo`, queue/fade logic | `window/messageroller.js`, `widget/messagerollerwidget.js`, `widget/messageslot.js` |
| `DialogBox` (Confirm/YesNo, input group, gamepad buttons) | `window/dialogbox.js` |
| `InputLock`, `LockFlag` usage, blocker indicators | `window/inputlock.js`, `widget/widgetconnectinghint.js` |
| `FloatingUI` clears children on `PreSceneUnload` | `window/floatingui.js` |
| `Loading` window, scene load/fade | `window/loading.js`, `manager/tsgameglobal.js` |
| `Login` (language, UI manager usage) | `window/login.js` |
| `BreedPrepareUI` (`AttachUI`, `SceneUIRoot` map element) | `window/breedprepareui.js` |
| `GameArchive` (save select, import/export) | `window/gamearchive.js` |
| `U.GetLocale`, `GetBindObj`/`JsInjector`, `CurScene`, `LobbyName`, `SetUIActionLock` | `core/util.js` |
| `DelegatedBehaviourWrapper`, `TsBehaviour` | `core/delegatedbehaviourwrapper.js`, `core/tsbehaviour.js` |
| `UIStyleSheet`, TMP styles | `NOAH.UI.UIStyleSheet` usage in `window/*.js` |

### C# metadata (`dlls/`, Il2CppInterop dummies)

| Type | Members used |
|---|---|
| `NOAH.UI.UIManager` | `Instance`, `CanvasRoot`, `WindowNormal`, `WindowOverlay`, `WindowBlackEdge`, `AcquireWindow`, `AcquireWindowAsync`, `FindWindow`, `RecycleWindow`, `DestroyWindow`, `DestroyCachedWindows`, `TopWindow`, `GetAllWindows`, `AttachWindow`, `GetReferenceResolution`, `GetCanvasResolution`, `GetWindowPadding`, `OnWindowInited`, `OnWindowUninited`, `OnTopWindowChange`, `SortingOrder` contexts |
| `NOAH.UI.UIWindowBase` | `BaseName`, `Config`, `Inited`, `Recycling`, `Setup`, `Init`, `Uninit`, `TopInputGroupRoot`, `RestoreInputGroupRoot`, `PlayAnimation` |
| `NOAH.UI.UIWindowConfig` | `FullScreen`, `Penetrate`, `DontDestory`, `SortingOrder`, `ShowRollingMessage`, `KeepCurrentMessage`, `TouchCompatible`, `UsePointer`, `AllowActorControl`, `BlockSidePrompt` |
| `NOAH.UI.UICanvasLayerSplitter`, `NOAH.UI.UISafeAreaFitter` | Canvas layer splitting and safe area |
| `NOAH.Core.SingletonBehaviour<T>` | `Instance`, `Awake`, `OnDestroy` |
| `JsInjector` | `BindingObject` (`JSObject`), `InitBindingObject`, `InitAndBindEvent` — the Puerts binding on the window prefab |
| `JsBehaviour` | `JsAwake`/`JsStart`/`JsUpdate`/`JsLateUpdate`/`JsFixedUpdate`/`JsOnEnable`/`JsOnDisable`/`JsOnDestroy` lifecycle callbacks |
| `NOAH.Core.DelegatedBehaviour` | Lifecycle host base (`DelayInvoke*`, auto-release helpers) |
| `NOAH.Scene.SceneManager` | `PostSceneLoad`, `PreSceneUnload`, `PostSceneUnload`, `PreSceneLoad`, `LoadScene`, `SceneConf` |
| `NOAH.Scene.SceneBase` | `CurrentScene`, `SceneName` |
| `NOAH.Input.LockFlag` | `None`, `ScriptRequire`, `NetworkLoading`, `ScriptRequireHide`, `Cinema`, `Dialog`, `LogView` |
| `GamePlay.GameInputManager` | `Instance`, `SetUIActionLock`, `SetAllActionLock`, `CleanLock`, `GetUIActionLockFlag`, `IsWindowInputGroupActive` |
| `GamePlay.InputGroupRoot` | `PushSortOrder`, `PopSortOrder`, `SortOrder` |
| `GameGlobal` | `Instance`, `IsReady`, `GetFlag`, `SetFlag`, `ClearFlag` |
| `Localization.LocalizationManager` | `Instance`, `Language`, `GetString`, `IsExist` |
| `TMPro.TMP_Settings` | `instance`, `defaultFontAsset`, `fallbackFontAssets` |
| `TMPro.TextMeshProUGUI` | `font`, `fontSize`, `color`, `alignment`, `text`, `raycastTarget` |
| `UnityEngine.UI.CanvasScaler`, `Image`, `Button`, `GraphicRaycaster` | Runtime uGUI construction (no button/raycaster in V1) |
| `UnityEngine.Canvas`, `RectTransform`, `GameObject`, `Object.DontDestroyOnLoad` | Root overlay canvas |

## 10. Implementation checklist

1. Add `UI/ApUiEvents.cs` with a small event model (`Connecting`, `Connected`,
   `Disconnected`, `ItemReceived`, `LocationChecked`, `TrapQueued`, `TrapApplied`,
   `DeathLinkReceived`, `Victory`, `Error`, `Adopted`) and a thread-safe queue.
2. Add `UI/ApUiHost.cs` (MonoBehaviour): create it from `Plugin.Load` with
   `AddComponent<ApUiHost>()`; wait for `GameGlobal.Instance.IsReady`,
   `UIManager.Instance` and `TMP_Settings.instance`; subscribe to
   `NOAH.Scene.SceneManager.PostSceneLoad`/`PreSceneUnload`; drain the queue in `Update`;
   poll `TopWindow()` at 4 Hz; handle F1; clean up in `OnDestroy`.
3. Add `UI/ApUiOverlay.cs`: build the root `DontDestroyOnLoad` canvas (`ScreenSpaceOverlay`,
   `sortingOrder = 30000`, `CanvasScaler` with `UIManager.GetReferenceResolution()`), the
   status chip/dot, and the F1 panel; all graphics `raycastTarget = false`; no
   `GraphicRaycaster`; TMP with `TMP_Settings.defaultFontAsset`.
4. Add `UI/ApJsBridge.cs`: install a `Eval<string>` helper in every `Puerts.JsEnv`; expose
   `QueueMessages` and `ShowDialogOK/YesNo`; JSON-escape text; serialize dialogs; log and
   fall back when the bridge is unavailable; register the static result bridge with
   `ClassInjector`.
5. Add `UI/ApUiStrings.cs` + `ui_strings.json` (embedded default + config override);
   always load the single `en` table (English-only V1).
6. Add `UI/ApUiConfig.cs`: `Enabled`, `ShowStatusChip`, `ShowInRunChip`, `ShowLocationToasts`,
   `Hotkey`, `Scale`, `Anchor`, `ToastDurationItem`, `ToastDurationEvent`,
   `MaxQueuedEvents`, `Language`, `NativeToasts`.
7. Extend `BbEeArchipelagoMod.csproj` with compile references to the game interop assemblies
   (`Assembly-CSharp`, `UnityEngine.CoreModule`, `UnityEngine.UI`, `UnityEngine.UIModule`,
   `Unity.TextMeshPro`, `Localization`) with `Private=false`, from the game's
   `BepInEx/interop` (or the local `dlls/` copy for IDE). Do **not** commit game assemblies
   or copy them to the output.
8. Wire the AP session (#22) and the feature layers (#10/#12/#13/#17/#21) to the event queue;
   the UI never reads the session directly and never calls the socket thread.
9. Implement the message catalog (§5), batching/dedupe, and the #17 replay/adoption rules.
10. Add the known blocking-window hide logic (`DialogBox`, `Loading`, `FullScreenMovie`,
    `MessageTipWithAudio`, `PromptDetail`, `InputLock`); serialize dialogs; restore the chip
    on `PostSceneLoad`/close.
11. Test the §8 acceptance matrix, including a gamepad-only run, a Chinese client, a
    resolution change, a scene transition during a toast burst, and a plugin reload.

## 11. Cross-issue notes

- **Discovery 06 (save isolation)** and **discovery 21 (DLC entitlement)** refer to an
  "IMGUI overlay/dialog". That wording is superseded: use the runtime uGUI overlay for the
  status chip and the native `DialogBox` for blocking warnings. The docs are corrected to
  point here.
- **#22 (AP client)** owns the connection state and the `ReceivedItems` stream; it must push
  events to `ApUiHost` from the main thread and never let the UI own the session. The UI
  needs `Connecting/Connected/Disconnected`, seed/slot/team, item and location events, and
  the last error.
- **#17 (item receipt)** must suppress toasts for the full replay and show only the adoption
  summary. The cursor/ledger stays in the save; the UI is read-only.
- **#13 (traps)** can toast when a trap is queued/applied; the room-clear HUD remains the
  authoritative visual, and the F1 panel can list active AP traps.
- **#12 (DeathLink)** fixes the toast string exactly; the UI does not add the AP `cause` to
  the toast (it is logged and shown in F1 if desired).
- **#10 (victory)** sends the clear location before `SetGoalAchieved()`; the UI shows the
  native victory dialog after both, with a double-send guard.
- **#21 (DLC)** uses a native Yes/No dialog with the missing packs and an "open store"/
  "disconnect" choice; do not rely on a custom canvas for a decision.
- **#6 (save isolation)** can show the AP namespace/save path in the F1 panel; no per-slot
  label in V1 (that needs a `WidgetArchive` patch).
- **AP world**: keep item names stable. The mod UI is English-only; publish stable English
  display names in `slot_data` if needed; the mod should not guess names from arbitrary AP
  names.
