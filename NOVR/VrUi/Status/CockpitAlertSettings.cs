using BepInEx.Configuration;

namespace NOVR.VrUi.SpecialBehavior;

internal sealed class CockpitAlertSettings
{
    internal readonly ConfigEntry<bool> Feed;
    internal readonly ConfigEntry<float> Scale;
    internal CockpitAlertSettings(ConfigFile config)
    {
        // Preserve the user's kill-feed and spectator-scale preferences.
        const string section = "Cockpit Alerts";
        Feed = config.Bind(section, "Show Kill Feed", true,
            "Show up to three native kill-feed entries. The game controls filters, expiry and mission messages.");
        Scale = config.Bind(section, "Scale", 1f, new ConfigDescription(
            "Size of the kill feed while spectating or recovering after a crash.", new AcceptableValueRange<float>(.7f, 1.3f)));
    }
}
