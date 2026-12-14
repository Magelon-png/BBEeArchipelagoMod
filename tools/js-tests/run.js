"use strict";

// Dependency-free runner for the external game-override scripts.
//
//   node tools/js-tests/run.js              # every tests/*.test.js
//   node tools/js-tests/run.js data-sources # file name filter
//
// Locally (no host Node, see CONFIG.md):
//   docker run --rm -v "$PWD":/work -w /work node:22-alpine node tools/js-tests/run.js

const fs = require("fs");
const path = require("path");
const harness = require("./lib/harness");

const filter = process.argv[2] || "";
const testsDir = path.join(__dirname, "tests");
const files = fs.readdirSync(testsDir)
    .filter((name) => name.endsWith(".test.js"))
    .filter((name) => filter.length === 0 || name.indexOf(filter) >= 0)
    .sort();

if (files.length === 0) {
    console.error("no test file matched " + JSON.stringify(filter));
    process.exit(2);
}

console.log("JS harness: " + files.join(", "));
for (const file of files) {
    require(path.join(testsDir, file));
}

harness.run()
    .then((code) => process.exit(code))
    .catch((error) => {
        console.error(error);
        process.exit(1);
    });
