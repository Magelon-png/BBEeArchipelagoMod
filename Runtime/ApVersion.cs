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

    public static string PluginVersion => MyPluginInfo.PLUGIN_VERSION;

    public static string Describe()
        => $"plugin={PluginVersion} schema={SchemaVersion} world={WorldVersion} catalog={CatalogVersion}";
}
