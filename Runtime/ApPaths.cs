using System;
using System.IO;
using BepInEx;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// Filesystem locations owned by the mod. The <c>Ap/&lt;seed&gt;/</c> save namespace
/// itself is configured by #71; this class only resolves the plugin-relative folders.
/// </summary>
public static class ApPaths
{
    public const string ModFolderName = "BbEeArchipelagoMod";

    private static bool _initialized;

    /// <summary>Folder that contains the plugin DLL and the external <c>js/</c> files.</summary>
    public static string PluginDirectory { get; private set; } = string.Empty;

    /// <summary>External JS override folder: <c>&lt;plugin&gt;/js</c>.</summary>
    public static string JsDirectory => Path.Combine(PluginDirectory, "js");

    /// <summary>Per-mod config folder: <c>BepInEx/config/BbEeArchipelagoMod</c>.</summary>
    public static string ConfigDirectory => Path.Combine(Paths.ConfigPath, ModFolderName);

    public static void Initialize()
    {
        if (_initialized)
            return;

        PluginDirectory = ResolvePluginDirectory();
        _initialized = true;
    }

    /// <summary>Returns an override path under the mod config folder.</summary>
    public static string ConfigFile(string fileName) => Path.Combine(ConfigDirectory, fileName);

    /// <summary>Returns a path under the external JS folder.</summary>
    public static string JsFile(string fileName) => Path.Combine(JsDirectory, fileName);

    private static string ResolvePluginDirectory()
    {
        try
        {
            var location = typeof(Plugin).Assembly.Location;
            if (!string.IsNullOrEmpty(location))
            {
                var directory = Path.GetDirectoryName(location);
                if (!string.IsNullOrEmpty(directory))
                    return directory;
            }
        }
        catch
        {
            // Assembly.Location can be unavailable under some IL2CPP loaders.
        }

        var subfolder = Path.Combine(Paths.PluginPath, ModFolderName);
        if (Directory.Exists(subfolder))
            return subfolder;

        return Paths.PluginPath;
    }
}
