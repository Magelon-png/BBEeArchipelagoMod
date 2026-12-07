"use strict";

// Verifies the game-module allow-list against an extracted game JS dump.
//
// The dump is not in the repo (copyrighted), so this tool is local-only. It is how
// `tests/BbEeArchipelagoMod.Tests/Fixtures/js-game-modules.json` was produced: every
// `tryRequire("X")` in js/ must resolve to `<dump>/<x lowercased>.js`.
//
//   node tools/js-tests/check-game-modules.js /path/to/js_dump
//
// The `csharp` entry is the injected C# bridge and is intentionally not a file.

const fs = require("fs");
const path = require("path");

const repo = path.resolve(__dirname, "..", "..");
const fixturePath = path.join(
    repo, "tests", "BbEeArchipelagoMod.Tests", "Fixtures", "js-game-modules.json");
const jsDir = path.join(repo, "js");
const dump = process.argv[2];

if (!dump) {
    console.error("usage: node tools/js-tests/check-game-modules.js <js_dump_dir>");
    process.exit(2);
}

const fixture = JSON.parse(fs.readFileSync(fixturePath, "utf8"));
const allowed = new Set([...(fixture.gameModules || []), ...(fixture.injected || [])]);
let failures = 0;

for (const id of fixture.gameModules || []) {
    const file = path.join(dump, id.toLowerCase() + ".js");
    if (!fs.existsSync(file)) {
        console.log("MISSING game module: " + id + " (" + file + ")");
        failures += 1;
    }
}

for (const file of fs.readdirSync(jsDir).filter((name) => name.endsWith(".js"))) {
    const text = fs.readFileSync(path.join(jsDir, file), "utf8");
    for (const match of text.matchAll(/tryRequire\("([^"]+)"\)/g)) {
        if (!allowed.has(match[1])) {
            console.log("UNVERIFIED require in " + file + ": " + match[1]);
            failures += 1;
        }
    }
}

console.log(failures === 0
    ? "PASS: " + fixture.gameModules.length + " game modules verified against the dump"
    : "FAIL: " + failures + " problem(s)");
process.exit(failures === 0 ? 0 : 1);
