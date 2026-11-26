using System;
using System.Collections.Generic;
using BbEeArchipelagoMod.Runtime;
using GamePlay;
using NOAH.Input;
using UnityEngine;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Input isolation for the interactive settings screen (#89). It reuses the
/// validated #14 POC recipe: push <c>ScriptRequire | LogView</c>, re-apply it every
/// 50 ms while a modal is open, disable every enabled <see cref="InputGroup"/>, and
/// restore both on close. No second <c>EventSystem</c> is created; text entry is
/// manual keyboard input in <see cref="ApSettingsScreen"/>.
/// </summary>
public static class ApUiInputIsolation
{
    private const LockFlag UiLockFlags = LockFlag.ScriptRequire | LockFlag.LogView;
    private const double ApplyIntervalSeconds = 0.05;
    private const double GroupScanSeconds = 0.25;

    private static readonly List<InputGroup> BlockedGroups = new();

    private static bool _active;
    private static double _nextApply;
    private static double _nextGroupScan;
    private static bool _groupsFound;
    private static int _lastBlockedCount = -1;

    private static bool _cursorVisible;
    private static CursorLockMode _cursorLockState;

    public static bool Active => _active;
    public static int BlockedGroupCount => BlockedGroups.Count;

    public static void Begin()
    {
        if (_active)
            return;

        _active = true;
        _groupsFound = false;
        _lastBlockedCount = -1;
        _cursorVisible = Cursor.visible;
        _cursorLockState = Cursor.lockState;

        Apply(true);
        ForceCursor();
        ApLog.Info("UI", "settings input isolation on");
    }

    /// <summary>
    /// Forces an immediate re-apply and group rescan after a scene load. The title
    /// creates its input group during SceneLogin, after the startup transition.
    /// </summary>
    public static void OnSceneChanged()
    {
        if (!_active)
            return;

        _groupsFound = false;
        _nextApply = 0;
        _nextGroupScan = 0;
        _lastBlockedCount = -1;
    }

    /// <summary>Main-thread frame tick while the settings screen is open.</summary>
    public static void Tick(double now)
    {
        if (!_active)
            return;

        ForceCursor();

        if (now < _nextApply)
            return;

        _nextApply = now + ApplyIntervalSeconds;
        Apply(false);
    }

    public static void End()
    {
        if (!_active)
            return;

        _active = false;
        RestoreGroups();
        ClearLocks();
        RestoreCursor();
        ApLog.Info("UI", "settings input isolation off");
    }

    private static void Apply(bool first)
    {
        try
        {
            var input = GameInputManager.Instance;
            if (input != null)
            {
                input.SetUIActionLock(UiLockFlags, true);
                input.SetAllActionLock(UiLockFlags, true);
            }

            var now = Time.unscaledTimeAsDouble;
            if (first || !_groupsFound || now >= _nextGroupScan)
            {
                _nextGroupScan = now + GroupScanSeconds;
                ScanAndDisableGroups();
            }
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "settings-input-lock",
                TimeSpan.FromSeconds(10),
                "UI",
                $"settings input lock failed: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private static void ScanAndDisableGroups()
    {
        try
        {
            BlockedGroups.RemoveAll(group => group == null);

            var groups = UnityEngine.Object.FindObjectsOfType<InputGroup>(true);
            foreach (var group in groups)
            {
                if (group == null || !group.enabled)
                    continue;

                BlockedGroups.Add(group);
                group.enabled = false;
            }

            if (groups.Length > 0)
                _groupsFound = true;

            if (_lastBlockedCount != BlockedGroups.Count)
            {
                _lastBlockedCount = BlockedGroups.Count;
                ApLog.Js($"settings input groups blocked={BlockedGroups.Count} total={groups.Length}");
            }
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "settings-input-groups",
                TimeSpan.FromSeconds(10),
                "UI",
                $"settings InputGroup scan failed: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private static void RestoreGroups()
    {
        foreach (var group in BlockedGroups)
        {
            try
            {
                if (group != null)
                    group.enabled = true;
            }
            catch
            {
                // A scene unload may have destroyed the group.
            }
        }

        if (BlockedGroups.Count > 0)
            ApLog.Js($"settings input groups restored={BlockedGroups.Count}");

        BlockedGroups.Clear();
        _groupsFound = false;
        _lastBlockedCount = -1;
    }

    private static void ClearLocks()
    {
        try
        {
            var input = GameInputManager.Instance;
            if (input == null)
                return;

            input.SetUIActionLock(UiLockFlags, false);
            input.SetAllActionLock(UiLockFlags, false);
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "settings-input-unlock",
                TimeSpan.FromSeconds(10),
                "UI",
                $"settings input unlock failed: {exception.GetType().Name}: {exception.Message}");
        }
    }

    private static void ForceCursor()
    {
        try
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
        catch
        {
            // Cursor APIs can be unavailable in some player builds.
        }
    }

    private static void RestoreCursor()
    {
        try
        {
            Cursor.visible = _cursorVisible;
            Cursor.lockState = _cursorLockState;
        }
        catch
        {
            // Cursor APIs can be unavailable in some player builds.
        }
    }
}
