"use strict";

// Minimal dependency-free test framework for the external game-override scripts.
//
// The suite intentionally has no npm dependency: it runs in the same Node 22 that
// `node --check` already uses in CI, and locally through the documented Docker image
// (see tools/js-tests/README.md).

const state = { current: null, tests: [], failures: 0, passed: 0 };

function suite(name, body) {
    const previous = state.current;
    state.current = previous ? previous + " / " + name : name;
    try {
        body();
    } finally {
        state.current = previous;
    }
}

function test(name, body) {
    const fullName = state.current ? state.current + " / " + name : name;
    state.tests.push({ name: fullName, body });
}

function fail(message) {
    throw new Error(message);
}

function assert(condition, message) {
    if (!condition) {
        fail(message || "assertion failed");
    }
}

function equal(actual, expected, message) {
    if (actual !== expected) {
        fail((message ? message + ": " : "") + "expected " + JSON.stringify(expected)
            + ", got " + JSON.stringify(actual));
    }
}

function ok(value, message) {
    assert(value, message || "expected a truthy value");
}

function notEqual(actual, unexpected, message) {
    if (actual === unexpected) {
        fail((message ? message + ": " : "") + "did not expect "
            + JSON.stringify(unexpected));
    }
}

function includes(text, fragment, message) {
    if (String(text).indexOf(fragment) < 0) {
        fail((message ? message + ": " : "") + "expected to include " + JSON.stringify(fragment));
    }
}

async function run() {
    for (const entry of state.tests) {
        try {
            await entry.body();
            state.passed += 1;
            console.log("  PASS  " + entry.name);
        } catch (error) {
            state.failures += 1;
            console.log("  FAIL  " + entry.name);
            console.log("        " + String(error && error.stack ? error.stack : error)
                .split("\n").slice(0, 8).join("\n        "));
        }
    }

    console.log("");
    console.log(state.failures === 0
        ? "PASS: " + state.passed + " tests"
        : "FAIL: " + state.failures + " failed, " + state.passed + " passed");

    return state.failures === 0 ? 0 : 1;
}

module.exports = { suite, test, run, assert, equal, notEqual, ok, includes };
