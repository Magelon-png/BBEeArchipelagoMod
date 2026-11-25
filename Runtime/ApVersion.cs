namespace BbEeArchipelagoMod.Runtime;

/// <summary>
/// Version plumbing shared by the plugin, the client facade and the AP world
/// contract. The schema/world/catalog values are the world-side contract defined by
/// discovery 37; they are constants until the production world (#66) publishes them.
/// </summary>
public static class ApVersion
{
    public const int SchemaVersion = 1;
    public const string WorldVersion = "0.1.0";
    public const int CatalogVersion = 1;

    public static string PluginVersion => MyPluginInfo.PLUGIN_VERSION;

    public static string Describe()
        => $"plugin={PluginVersion} schema={SchemaVersion} world={WorldVersion} catalog={CatalogVersion}";
}
