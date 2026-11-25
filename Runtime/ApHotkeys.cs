using System;
using System.Collections.Generic;
using UnityEngine;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// Named, guarded hotkeys. The runtime host polls this once per Unity frame, so
/// actions always execute on the main thread. Feature modules register their own
/// keys; <see cref="Plugin"/> reserves F1 for a diagnostics summary until #88
/// replaces it with the details panel.
/// </summary>
public static class ApHotkeys
{
    private static readonly object Sync = new();
    private static readonly List<Binding> Bindings = new();

    public static void Register(string id, KeyCode key, Action action, Func<bool>? guard = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("A hotkey id is required.", nameof(id));
        if (key == KeyCode.None)
            throw new ArgumentException("A concrete KeyCode is required.", nameof(key));
        if (action == null)
            throw new ArgumentNullException(nameof(action));

        lock (Sync)
        {
            Bindings.RemoveAll(binding => string.Equals(binding.Id, id, StringComparison.Ordinal));
            Bindings.Add(new Binding(id, key, action, guard));
        }

        ApLog.Info("Hotkey", $"registered {id} -> {key}");
    }

    public static bool Unregister(string id)
    {
        lock (Sync)
            return Bindings.RemoveAll(binding => string.Equals(binding.Id, id, StringComparison.Ordinal)) > 0;
    }

    public static void Clear()
    {
        lock (Sync)
            Bindings.Clear();
    }

    /// <summary>Parses a Unity <see cref="KeyCode"/> name, rejecting undefined numeric values.</summary>
    public static bool TryParse(string? value, out KeyCode key)
    {
        key = KeyCode.None;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        if (!Enum.TryParse(value.Trim(), true, out key) || !Enum.IsDefined(typeof(KeyCode), key))
        {
            key = KeyCode.None;
            return false;
        }

        return key != KeyCode.None;
    }

    /// <summary>Polls every binding. Must be called from the Unity main thread.</summary>
    public static void Poll()
    {
        Binding[] snapshot;
        lock (Sync)
            snapshot = Bindings.ToArray();

        foreach (var binding in snapshot)
        {
            bool pressed;
            try
            {
                pressed = Input.GetKeyDown(binding.Key);
            }
            catch (Exception exception)
            {
                ApLog.RateLimited(
                    "hotkey-input",
                    TimeSpan.FromSeconds(10),
                    "Hotkey",
                    $"input poll failed: {exception.GetType().Name}: {exception.Message}");
                continue;
            }

            if (!pressed)
                continue;

            if (binding.Guard != null && !ApGuards.Evaluate(binding.Guard, binding.Id))
                continue;

            try
            {
                ApLog.Js($"hotkey {binding.Id} ({binding.Key})");
                binding.Action();
            }
            catch (Exception exception)
            {
                ApLog.Exception("Hotkey", $"action {binding.Id} failed", exception);
            }
        }
    }

    private sealed record Binding(string Id, KeyCode Key, Action Action, Func<bool>? Guard);
}

/// <summary>
/// Scene/mode guards shared by hotkeys and UI. Game-specific probes are registered
/// by the runtime integration (#70); until then, absent probes are permissive.
/// </summary>
public static class ApGuards
{
    public static Func<bool>? BreedRunProbe { get; private set; }
    public static Func<bool>? TitleScreenProbe { get; private set; }
    public static Func<bool>? GameReadyProbe { get; private set; }
    public static Func<bool>? ModalUiProbe { get; private set; }

    public static void SetBreedRunProbe(Func<bool>? probe) => BreedRunProbe = probe;
    public static void SetTitleScreenProbe(Func<bool>? probe) => TitleScreenProbe = probe;
    public static void SetGameReadyProbe(Func<bool>? probe) => GameReadyProbe = probe;
    public static void SetModalUiProbe(Func<bool>? probe) => ModalUiProbe = probe;

    public static bool IsBreedRun => EvaluateState(BreedRunProbe, nameof(BreedRunProbe));
    public static bool IsTitleScreen => EvaluateState(TitleScreenProbe, nameof(TitleScreenProbe));
    public static bool IsGameReady => EvaluateState(GameReadyProbe, nameof(GameReadyProbe));
    public static bool IsModalUiActive => EvaluateState(ModalUiProbe, nameof(ModalUiProbe));

    // Every helper used as a hotkey guard must pass while its probe is unset.
    // Positive probes therefore fail closed; negative guards explicitly allow.
    public static bool OnTitleScreen() => TitleScreenProbe == null || IsTitleScreen;
    public static bool NotInBreedRun() => BreedRunProbe == null || !IsBreedRun;
    public static bool InBreedRun() => BreedRunProbe != null && IsBreedRun;
    public static bool WhenGameReady() => GameReadyProbe == null || IsGameReady;
    public static bool NotBlockedByModal() => ModalUiProbe == null || !IsModalUiActive;

    /// <summary>Reports a probe as true/false/unset for diagnostics.</summary>
    public static string Describe(Func<bool>? probe, string id)
        => probe == null ? "unset" : Evaluate(probe, id) ? "true" : "false";

    private static bool EvaluateState(Func<bool>? probe, string id)
        => probe != null && Evaluate(probe, id);

    internal static bool Evaluate(Func<bool>? probe, string id)
    {
        if (probe == null)
            return true;

        try
        {
            return probe();
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                $"guard:{id}",
                TimeSpan.FromSeconds(30),
                "Guard",
                $"probe {id} failed; treating guard as blocked: {exception.GetType().Name}: {exception.Message}");
            return false;
        }
    }
}
