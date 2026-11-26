using System;
using BbEeArchipelagoMod.Runtime;
using GamePlay;
using NOAH.Input;
using NOAH.UI;
using UnityEngine;
using UnityEngine.UI;

namespace BbEeArchipelagoMod.UI;

/// <summary>
/// Blocking-window and transition probe for the display-only overlay (#88). The
/// reliable signal is a known window name, not <c>UIWindowConfig.FullScreen</c> or
/// <c>Penetrate</c>: the title, save select and lobby are full-screen and must keep
/// the chip. <c>InputLock</c> is acquired at boot, so it is tested by its action lock
/// flags instead of by window existence.
/// </summary>
public static class ApUiBlocking
{
    private static readonly string[] BlockingWindows =
    {
        "DialogBox",
        "Loading",
        "FullScreenMovie",
        "MessageTipWithAudio",
        "PromptDetail"
    };

    /// <summary>
    /// Title-screen information windows. They can set an input lock but are not a real
    /// modal DialogBox; the chip and F9 must stay available on the title (#89).
    /// </summary>
    private static readonly string[] TitleInfoWindows =
    {
        "Login",
        "UpdateLog",
        "MessageTipWithAudio",
        "NewbieAudioSettings"
    };

    /// <summary>True while a chip/panel must be hidden (dialog, loading, movie, cutscene).</summary>
    public static bool Blocking { get; private set; }

    /// <summary>True for loading/movie/black-edge/cutscene transitions (dialogs are excluded).</summary>
    public static bool Transitioning { get; private set; }

    public static string TopWindowName { get; private set; } = string.Empty;

    /// <summary>True for the title/login windows that must not suppress the mod UI.</summary>
    public static bool IsTitleInfoWindow
        => Array.IndexOf(TitleInfoWindows, TopWindowName) >= 0;

    /// <summary>
    /// A title info window is non-blocking when no real game DialogBox is open. The
    /// update log, audio tip and newbie settings can hold an input lock without being a
    /// modal the player must dismiss first.
    /// </summary>
    public static bool IsTitleInfoNonBlocking
        => IsTitleInfoWindow && !IsDialogBoxVisible();

    private static bool IsDialogBoxVisible()
    {
        try
        {
            return UIManager.Instance != null && UIManager.Instance.FindWindow("DialogBox") != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Main-thread probe. Called at 4 Hz by <see cref="ApUiHost"/>.</summary>
    public static void Refresh()
    {
        var blocking = false;
        var transitioning = false;
        var top = string.Empty;

        try
        {
            var ui = UIManager.Instance;
            if (ui == null)
            {
                Blocking = false;
                Transitioning = false;
                TopWindowName = string.Empty;
                return;
            }

            try
            {
                var topWindow = ui.TopWindow();
                if (topWindow != null)
                    top = topWindow.BaseName ?? topWindow.gameObject.name ?? string.Empty;
            }
            catch
            {
                // The window can be recycled between the null check and the read.
            }

            foreach (var name in BlockingWindows)
            {
                if (ui.FindWindow(name) == null)
                    continue;

                blocking = true;
                if (string.Equals(name, "Loading", StringComparison.Ordinal)
                    || string.Equals(name, "FullScreenMovie", StringComparison.Ordinal))
                {
                    transitioning = true;
                }
            }

            if (IsBlackEdgeVisible(ui.WindowBlackEdge))
            {
                blocking = true;
                transitioning = true;
            }

            try
            {
                var input = GameInputManager.Instance;
                if (input != null)
                {
                    if (input.GetUIActionLockFlag(LockFlag.AsyncLoading)
                        || input.GetUIActionLockFlag(LockFlag.GameLoading)
                        || input.GetUIActionLockFlag(LockFlag.Cinema))
                    {
                        blocking = true;
                        transitioning = true;
                    }

                    if (input.GetUIActionLockFlag(LockFlag.Dialog))
                        blocking = true;
                }
            }
            catch
            {
                // GameInputManager can be null for the first frames after a scene load.
            }
        }
        catch (Exception exception)
        {
            ApLog.RateLimited(
                "ui-blocking",
                TimeSpan.FromSeconds(10),
                "UI",
                $"blocking probe failed: {exception.GetType().Name}: {exception.Message}");
        }

        Blocking = blocking;
        Transitioning = transitioning;
        TopWindowName = top;
    }

    private static bool IsBlackEdgeVisible(Transform? edge)
    {
        try
        {
            if (edge == null || !edge.gameObject.activeInHierarchy)
                return false;

            var group = edge.GetComponent<CanvasGroup>();
            if (group != null)
                return group.alpha > 0.5f;

            var image = edge.GetComponent<Image>();
            if (image != null)
                return image.color.a > 0.5f;

            var childImage = edge.GetComponentInChildren<Image>(true);
            return childImage != null && childImage.color.a > 0.5f;
        }
        catch
        {
            return false;
        }
    }
}
