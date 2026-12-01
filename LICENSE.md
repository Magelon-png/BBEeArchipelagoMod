MIT License

Copyright (c) 2026 BbEeArchipelagoMod contributors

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

---

## Scope

The MIT license above covers the original source code and documentation in this
repository: the C# BepInEx plugin, the JavaScript game-override modules under `js/`, the
Python Archipelago world under `worlds/bbee/`, the tooling under `tools/`, the test
suites and the project documentation.

It does **not** cover:

- **BlazBlue Entropy Effect and its game content.** Game names, character names, item
  and effect names, numeric ids and data-table values reproduced here for mod
  compatibility (for example `docs/data/*.csv`, `Data/traps.json`, `Data/dlc.json` and the
  catalogs inside `worlds/bbee/`) remain the property of 91Act, Arc System Works and their
  licensors. This project distributes no game asset.
- **Third-party software.** Release artifacts bundle two MIT-licensed assemblies and
  build against BepInEx; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

This is a fan project. It is not affiliated with, endorsed by or sponsored by 91Act or
Arc System Works.
