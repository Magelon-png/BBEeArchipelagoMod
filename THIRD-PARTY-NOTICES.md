# Third-party notices

This repository and its release artifacts include or build against third-party software.
The project's own code is licensed under the MIT license (see [LICENSE.md](LICENSE.md));
the components below keep their own licenses.

## Distributed in the mod release

A mod release (`BbEeArchipelagoMod-<version>.zip`) ships exactly three assemblies under
`BepInEx/plugins/BbEeArchipelagoMod/`: `BbEeArchipelagoMod.dll` (this project),
`Archipelago.MultiClient.Net.dll` and `Newtonsoft.Json.dll`. The last two are MIT-licensed
and their notices are reproduced below, as the MIT license requires.

### Archipelago.MultiClient.Net 6.7.1

- Upstream: <https://github.com/ArchipelagoMW/Archipelago.MultiClient.Net>
- Used for: the Archipelago server protocol client (`ApClient/`).
- License: MIT

```
MIT License

Copyright (c) 2022 Hussein Farran, Jarno Westhof

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### Newtonsoft.Json 11.0.0.0

- Upstream: <https://github.com/JamesNK/Newtonsoft.Json>
- Used for: JSON support inside `Archipelago.MultiClient.Net`. The assembly shipped next to
  the plugin is the copy that package pins; the game's own `Newtonsoft.Json` stays in the
  BepInEx interop folder and is not redistributed by this project.
- License: MIT

```
The MIT License (MIT)

Copyright (c) 2007 James Newton-King

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal in
the Software without restriction, including without limitation the rights to
use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## Build-time dependencies, not redistributed

These are installed by the player or restored by NuGet at build time. They are not part of
any release artifact built by this project, so their license texts are not reproduced here;
follow the links for the authoritative terms.

| Component | License | Role |
|---|---|---|
| [Archipelago](https://github.com/ArchipelagoMW/Archipelago) | MIT | The world under `worlds/bbee/` runs inside an Archipelago installation and imports its `BaseClasses`/`Options` APIs. No Archipelago source is vendored in this repository. |
| [BepInEx 6 (IL2CPP)](https://github.com/BepInEx/BepInEx) | LGPL-2.1 | Plugin loader and IL2CPP runtime that hosts the mod. Referenced at compile time only; the mod never ships it. |
| [HarmonyX](https://github.com/BepInEx/HarmonyX) | MIT | Runtime patching API (`HarmonyLib`) used by the save-path and diagnostics hooks, supplied by BepInEx. |
| [Il2CppInterop](https://github.com/BepInEx/Il2CppInterop) | LGPL-3.0 | Generates the interop assemblies BepInEx produces at install time. |
| [BepInEx.PluginInfoProps](https://github.com/BepInEx/BepInEx.PluginInfoProps) | Part of the BepInEx project | Injects the plugin metadata at build time. |
| [MSTest](https://github.com/microsoft/testfx) | MIT | Test framework for `tests/`. |
| [Newtonsoft.Json 13.0.3](https://github.com/JamesNK/Newtonsoft.Json) | MIT | Test-only reference; not shipped. |

## Game content

*BlazBlue Entropy Effect* and its assets, names, ids and data tables are the property of
91Act, Arc System Works and their licensors. This project ships no game assembly,
extracted JavaScript, data table or save file. Values reproduced for mod compatibility
(for example the catalogs under `docs/data/`, `Data/traps.json`, `Data/dlc.json` and the
catalogs under `worlds/bbee/`) are excluded from the project license; see
[LICENSE.md](LICENSE.md).

*BlazBlue*, *BlazBlue Entropy Effect* and the names of its characters, bosses, items,
crystals and effects are trademarks or registered trademarks of their respective owners.
They are used here descriptively, to describe what the mod does.

This is an unofficial fan project. It is not affiliated with, endorsed by or sponsored by
91Act or Arc System Works.
