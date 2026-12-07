// @version 1
// bbee_colours.js — non-DLC character colour grant (#176).
//
// Discovery 47 classifies the 140 character colours (`SkinUnlockConf` rows with
// `type = Skin 250` and `skinType = ActorSkin 1`) and finds 65 "durable" rows that are
// free and available on PC: no platform DLC id, no DLC/collaboration tag, no
// console/mobile-only tag, and a `BASE` or `BASE_NOT_INIT` gate. This module grants
// exactly that set for the characters the save owns, through the vanilla resource path:
//
//   ModelPlayer.AddResource(Gm, 0, new STResource({ type: Skin, id, count: 1 }))
//     -> SkinResourceHandler -> ChangeSkin -> skinPack.skins.push(id)
//
// The pass runs inside a `ModelPlayer.Login` postfix, so the login response already
// carries `skinPack` and the client `DB.Skin` mirror is correct without an extra round
// trip. A post-login `ensure` covers a late JS install and a character acquired later in
// the same session; it applies the change pack so the picker updates immediately.
//
// Safety rules that must not be relaxed:
//   * every one of the five platform DLC id fields is checked, not just `steamDlcId`;
//   * the `DLC_*` / collaboration tags are rejected;
//   * a console/mobile tag only skips a row that has no passing PC gate. The 16
//     boss-rush `FightReward` colours ("Trial of Glory") carry
//     `PreOrderReward_Console` *and* `BASE_NOT_INIT`; the tag list is OR, so the
//     `BASE_NOT_INIT` gate passes on PC and the row is durable;
//   * only `BASE`/`BASE_NOT_INIT` rows are granted, never a `QUEST_*` or
//     `BASEACTORUNLOCK_*` conditional row;
//   * a colour whose actor is not owned is skipped;
//   * an owned colour is never re-granted (`GetSkinCount` guard).
//
// Every native path ends in the same `AddResource`; calling it directly is the only
// mutation this module performs. It never writes a `ContentUnlockConf` tag, a DLC
// entitlement, a task, a quest or an achievement.

"use strict";

(function (ap) {
    if (!ap || typeof ap.register !== "function") {
        return;
    }

    if (typeof ap.getModule === "function" && ap.getModule("colours")) {
        return;
    }

    ap.register("colours", function (runtime) {
        var state = {
            version: "1",
            armed: false,
            patched: false,
            loginSeen: false,
            total: 0,
            grantable: 0,
            owned: 0,
            granted: 0,
            skippedDlc: 0,
            skippedPlatform: 0,
            skippedActor: 0,
            skippedGate: 0,
            passes: 0,
            errors: 0,
            lastGrant: 0,
            lastError: "",
            lastEnsureKey: "",
            lastAction: "idle"
        };

        var resolved = null;
        var bridgeType = null;
        var bridgeFailedAt = 0;

        // ------------------------------------------------------------ helpers

        function tryRequire(name) {
            try {
                return require(name);
            } catch (error) {
                return null;
            }
        }

        function unwrap(module) {
            return module && module.default ? module.default : module;
        }

        function asInt(value, fallback) {
            return typeof value === "number" && isFinite(value) ? value | 0 : fallback;
        }

        function errorText(error) {
            try {
                return String((error && (error.stack || error.message)) || error || "unknown");
            } catch (ignored) {
                return "unknown";
            }
        }

        function recordError(where, error) {
            state.errors += 1;
            state.lastError = where + ": " + errorText(error);
            log("error", state.lastError);
        }

        function bridge() {
            if (bridgeType) {
                return bridgeType;
            }

            var now = Date.now();
            if (bridgeFailedAt && now - bridgeFailedAt < 5000) {
                return null;
            }

            try {
                var csharp = tryRequire("csharp");
                var root = csharp && csharp.BbEeArchipelagoMod;
                var type = root && root.Runtime && root.Runtime.ApJsBridgeResult;
                if (type) {
                    bridgeType = type;
                    bridgeFailedAt = 0;
                    return type;
                }
            } catch (error) {
                // The injected type is registered before the JS install; retry later.
            }

            bridgeFailedAt = now;
            return null;
        }

        function log(level, message) {
            var text = "[Colours] " + String(message || "");
            var target = bridge();
            if (target && typeof target.Log === "function") {
                try {
                    target.Log(level, text);
                    return;
                } catch (ignored) {
                }
            }

            try {
                console.log(text);
            } catch (ignored) {
            }
        }

        // ------------------------------------------------------------ game modules

        function modules() {
            if (resolved && resolved.Complete) {
                return resolved;
            }

            var pbdef = unwrap(tryRequire("Gen/pbdef"));
            var xlsxModule = tryRequire("Gen/Xlsx");
            var xlsx = xlsxModule && (xlsxModule.Xlsx || unwrap(xlsxModule));
            var playerRaw = tryRequire("Server/Model/Player");
            var playerType = (playerRaw && playerRaw.ModelPlayer)
                || (playerRaw && playerRaw.default && playerRaw.default.ModelPlayer)
                || (playerRaw && typeof playerRaw === "function" ? playerRaw : null);

            if (!pbdef || !pbdef.EResourceType || !pbdef.EResourceChangeReason) {
                return null;
            }

            if (!playerType || !playerType.prototype) {
                return null;
            }

            resolved = {
                P: pbdef,
                Xlsx: xlsx || null,
                Player: playerType,
                Complete: !!(xlsx && xlsx.SkinUnlockConf)
            };
            return resolved;
        }

        function playerInstance() {
            var mods = modules();
            return mods && mods.Player && mods.Player.Instance ? mods.Player.Instance : null;
        }

        function changes() {
            var module = tryRequire("Core/ResourceChange");
            return module && (module.RC || (module.default && module.default.RC)) || null;
        }

        function applyChangePack(player) {
            try {
                var pack = typeof player.GetChangePack === "function"
                    ? player.GetChangePack()
                    : null;
                if (!pack || !pack.list || pack.list.length === 0) {
                    return;
                }

                var rc = changes();
                if (rc && typeof rc.UpdateChanges === "function") {
                    rc.UpdateChanges(pack.list);
                }
            } catch (error) {
                recordError("colours.changePack", error);
            }
        }

        function ownedActorCount(player) {
            try {
                var dict = player && player.baseActorPack && player.baseActorPack.dict;
                return dict ? Object.keys(dict).length : 0;
            } catch (error) {
                return 0;
            }
        }

        function ownedActors(player) {
            var actors = {};
            try {
                var dict = player && player.baseActorPack && player.baseActorPack.dict;
                if (!dict) {
                    return actors;
                }

                var keys = Object.keys(dict);
                for (var index = 0; index < keys.length; index++) {
                    var actor = parseInt(keys[index], 10);
                    if (isFinite(actor) && actor > 0) {
                        actors[actor] = true;
                    }
                }
            } catch (error) {
                recordError("colours.owned", error);
            }

            return actors;
        }

        // ------------------------------------------------------------ classification

        function tags(row) {
            return row && row.contentTag && typeof row.contentTag.length === "number"
                ? row.contentTag
                : [];
        }

        function hasTag(list, predicate) {
            for (var index = 0; index < list.length; index++) {
                if (predicate(String(list[index]))) {
                    return true;
                }
            }

            return false;
        }

        function steamDlcId(row) {
            return Number(row.steamDlcId) || 0;
        }

        function hasAnyDlcId(row) {
            return steamDlcId(row) !== 0
                || (Number(row.wegameDlcId) || 0) !== 0
                || (Number(row.nsDlcId) || 0) !== 0
                || (Number(row.psDlcId) || 0) !== 0
                || (Number(row.tappcDlcId) || 0) !== 0;
        }

        function isDlcRow(row) {
            if (hasAnyDlcId(row)) {
                return true;
            }

            return hasTag(tags(row), function (tag) {
                return tag.indexOf("DLC_") === 0;
            });
        }

        function isPlatformOnlyRow(row) {
            return hasTag(tags(row), function (tag) {
                return /_Console$/.test(tag)
                    || tag === "PreOrderReward_Console"
                    || tag === "NS2Edition_Gift"
                    || tag.indexOf("UNLOCKCOUNT_") === 0
                    || tag === "BASEACTORUNLOCK_HZ"
                    || tag === "BASEACTORUNLOCK_BL"
                    || tag === "BASEACTORUNLOCK_NT";
            });
        }

        function isDurableRow(row) {
            return hasTag(tags(row), function (tag) {
                return tag === "BASE" || tag === "BASE_NOT_INIT";
            });
        }

        function actorIdOf(row) {
            return Math.floor((row.id | 0) / 1000);
        }

        function isColourRow(row, P) {
            return !!row
                && row.type === P.EResourceType.Skin
                && row.skinType === P.ESkinType.ActorSkin;
        }

        // ------------------------------------------------------------ pass

        function collect(player, mods) {
            var rows = mods.Xlsx.SkinUnlockConf.All || [];
            var actors = ownedActors(player);
            var summary = {
                total: 0,
                grantable: 0,
                owned: 0,
                missing: [],
                skippedDlc: 0,
                skippedPlatform: 0,
                skippedActor: 0,
                skippedGate: 0
            };

            for (var index = 0; index < rows.length; index++) {
                var row = rows[index];
                if (!isColourRow(row, mods.P)) {
                    continue;
                }

                summary.total += 1;

                if (isDlcRow(row)) {
                    summary.skippedDlc += 1;
                    continue;
                }

                // A console/mobile tag is only a reason to skip when the row has no
                // passing PC gate. The 16 boss-rush rows carry "PreOrderReward_Console"
                // *and* "BASE_NOT_INIT"; the tag list is OR, so "BASE_NOT_INIT" passes on
                // PC and the row is durable (owner: "Trial of Glory" is earned by
                // finishing the boss rush with that character).
                if (!isDurableRow(row)) {
                    if (isPlatformOnlyRow(row)) {
                        summary.skippedPlatform += 1;
                    } else {
                        summary.skippedGate += 1;
                    }

                    continue;
                }

                if (!actors[actorIdOf(row)]) {
                    summary.skippedActor += 1;
                    continue;
                }

                summary.grantable += 1;

                var count = 0;
                try {
                    count = player.GetSkinCount(row.id);
                } catch (error) {
                    recordError("colours.getSkinCount", error);
                    continue;
                }

                if (count !== 0) {
                    summary.owned += 1;
                    continue;
                }

                summary.missing.push(row.id);
            }

            return summary;
        }

        function grantOne(player, mods, id) {
            try {
                player.AddResource(
                    mods.P.EResourceChangeReason.Gm,
                    0,
                    new mods.P.STResource({
                        type: mods.P.EResourceType.Skin,
                        id: id,
                        count: 1
                    }));

                if (player.GetSkinCount(id) === 0) {
                    recordError("colours.grant", "AddResource did not add skin " + id);
                    return false;
                }

                return true;
            } catch (error) {
                recordError("colours.grant", error);
                return false;
            }
        }

        function runPass(player, refresh, source) {
            var mods = modules();
            if (!mods || !mods.Complete) {
                return { ok: false, reason: "the colour tables are unavailable" };
            }

            var summary = collect(player, mods);
            if (summary.total === 0) {
                // The table object exists but is not populated yet (config load race).
                // Do not mark the pass done; the next ensure retries.
                return { ok: false, reason: "the colour table is empty" };
            }

            var granted = 0;

            for (var index = 0; index < summary.missing.length; index++) {
                if (grantOne(player, mods, summary.missing[index])) {
                    granted += 1;
                    state.lastGrant = summary.missing[index];
                }
            }

            if (granted > 0) {
                state.granted += granted;
                state.lastAction = "granted " + granted + " colour(s) source=" + source;

                // The login response carries the pack; a post-login grant needs the
                // change pack so the DB.Skin mirror (the picker) sees it immediately.
                if (refresh) {
                    applyChangePack(player);
                }

                log("info", "granted " + granted + " non-DLC colour(s) source=" + source
                    + " total=" + summary.total + " grantable=" + summary.grantable);
            }

            state.total = summary.total;
            state.grantable = summary.grantable;
            state.owned = summary.owned;
            state.skippedDlc = summary.skippedDlc;
            state.skippedPlatform = summary.skippedPlatform;
            state.skippedActor = summary.skippedActor;
            state.skippedGate = summary.skippedGate;
            state.passes += 1;

            return {
                ok: true,
                granted: granted,
                owned: summary.owned,
                grantable: summary.grantable,
                total: summary.total
            };
        }

        // ------------------------------------------------------------ login seam

        function installPatches() {
            if (state.patched) {
                return true;
            }

            var mods = modules();
            if (!mods) {
                return false;
            }

            try {
                var playerProto = mods.Player.prototype;
                if (playerProto.Login && !playerProto.Login.__bbeeColourWrapper) {
                    var originalLogin = playerProto.Login;
                    var wrappedLogin = function () {
                        var result = originalLogin.apply(this, arguments);

                        if (state.armed) {
                            state.loginSeen = true;
                            try {
                                runPass(this, false, "login");
                            } catch (error) {
                                recordError("colours.login", error);
                            }
                        }

                        return result;
                    };
                    wrappedLogin.__bbeeColourWrapper = true;
                    playerProto.Login = wrappedLogin;
                }

                state.patched = !!playerProto.Login.__bbeeColourWrapper;
                if (state.patched) {
                    log("info", "colour grant installed (Login postfix, SkinUnlockConf filter)");
                }

                return state.patched;
            } catch (error) {
                recordError("colours.install", error);
                return false;
            }
        }

        // ------------------------------------------------------------ public API

        function arm(args) {
            state.armed = !!(args && args.enabled);
            var patched = installPatches();

            return {
                ok: true,
                armed: state.armed,
                patched: patched
            };
        }

        function ensure() {
            if (!state.armed) {
                return { ok: true, decision: "disabled", reason: "Archipelago is inactive" };
            }

            if (!installPatches()) {
                return { ok: false, decision: "unavailable", reason: "the Login seam is not patched" };
            }

            var player = playerInstance();
            if (!player || typeof player.GetSkinCount !== "function") {
                return { ok: false, decision: "wait-for-player", reason: "the player model is unavailable" };
            }

            var saveManager = unwrap(tryRequire("Manager/TsDataSaveManager"));
            if (!saveManager || saveManager.loaded !== true) {
                return { ok: true, decision: "wait-for-save", reason: "the save is not loaded" };
            }

            // One pass per save/owned-actor set. A character acquired later in the same
            // session changes the count and re-runs the pass for that actor's colours.
            var key = "";
            try {
                var lifecycle = runtime && runtime.lifecycle;
                key = (lifecycle ? lifecycle.loads + "|" + lifecycle.slot : "0|") + "|"
                    + ownedActorCount(player);
            } catch (error) {
                key = "0|" + ownedActorCount(player);
            }

            if (state.lastEnsureKey === key) {
                return { ok: true, decision: "already-done", reason: "" };
            }

            var result = runPass(player, true, "ensure");
            if (result.ok !== false) {
                state.lastEnsureKey = key;
            }

            return {
                ok: result.ok !== false,
                decision: result.ok ? "granted" : "unavailable",
                reason: result.ok ? "" : result.reason
            };
        }

        function snapshot() {
            return {
                ok: true,
                version: state.version,
                armed: state.armed,
                patched: state.patched,
                loginSeen: state.loginSeen,
                total: state.total,
                grantable: state.grantable,
                owned: state.owned,
                granted: state.granted,
                skippedDlc: state.skippedDlc,
                skippedPlatform: state.skippedPlatform,
                skippedActor: state.skippedActor,
                skippedGate: state.skippedGate,
                passes: state.passes,
                errors: state.errors,
                lastGrant: state.lastGrant,
                lastError: state.lastError,
                lastAction: state.lastAction
            };
        }

        // Install as early as possible; a missing server model is retried on the first
        // arm/ensure call (the C# watcher polls until the module reports patched).
        try {
            installPatches();
        } catch (error) {
            recordError("colours.install", error);
        }

        return {
            arm: arm,
            ensure: ensure,
            state: snapshot
        };
    });
})(globalThis.bbee && globalThis.bbee.ap);
