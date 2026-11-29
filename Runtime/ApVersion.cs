using BbEeArchipelagoMod.Client;

namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// Version plumbing shared by the plugin, the client facade and the AP world
/// contract. The schema/world/catalog values are the world-side contract defined by
/// discovery 37 and implemented by the production world (#63).
/// </summary>
public static class ApVersion
{
    public const int SchemaVersion = ApSlotDataContract.SchemaVersion;
    public const string WorldVersion = ApSlotDataContract.WorldVersion;
    public const int CatalogVersion = ApSlotDataContract.CatalogVersion;

#if BBEE_DIAGNOSTICS
    public const bool IsDebugBuild = true;
    public const string BuildConfiguration = "Debug";
#else
    public const bool IsDebugBuild = false;
    public const string BuildConfiguration = "Release";
#endif

    public static string PluginVersion => MyPluginInfo.PLUGIN_VERSION;

    public static string Describe()
        => $"plugin={PluginVersion} schema={SchemaVersion} world={WorldVersion} catalog={CatalogVersion}";
}
