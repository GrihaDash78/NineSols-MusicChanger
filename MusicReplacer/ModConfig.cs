using BepInEx.Configuration;

namespace NineSolsMusicReplacer;

/// <summary>
/// All user-facing settings. Stored in BepInEx\config\NineSolsMusicReplacer.cfg and
/// editable live from the BepInEx Configuration Manager (F1 in game).
/// Order: higher Order = higher on the list within a category. Displayed names,
/// descriptions and category headings are localized via Loc; config section/key names stay English.
/// Boolean options are drawn as two buttons (Disabled / Enabled) instead of a checkbox.
/// </summary>
internal static class ModConfig
{
    public static ConfigEntry<bool> Enabled;
    public static ConfigEntry<float> Volume;
    public static ConfigEntry<bool> Streaming;
    public static ConfigEntry<bool> VocalLayer;
    public static ConfigEntry<float> FadeInSeconds;
    public static ConfigEntry<float> FadeOutSeconds;
    public static ConfigEntry<bool> PauseWithGame;
    public static ConfigEntry<bool> FollowGameVolume;
    public static ConfigEntry<bool> ObserverLog;

    public static void Init(ConfigFile cfg)
    {
        var s = Loc.S;

        // ---- General (normal settings) ----
        // Explicit order keeps the settings layout independent of the localized names:
        // Enabled -> Streaming -> Fade In Seconds -> Fade Out Seconds -> Volume -> (Advanced) Vocal Layer.
        Enabled = cfg.Bind(
            "General", "Enabled", true,
            ConfigUi.BoolButtons(s.DescEnabled,
                dispName: s.NameEnabled, order: 6, category: s.CategoryGeneral));

        Streaming = cfg.Bind(
            "General", "Streaming", true,
            ConfigUi.BoolButtons(s.DescStreaming,
                dispName: s.NameStreaming, order: 5, category: s.CategoryGeneral));

        FadeInSeconds = cfg.Bind(
            "General", "Fade In Seconds", 0.4f,
            ConfigUi.RangeFloat(s.DescFadeIn, 0f, 5f,
                dispName: s.NameFadeIn, order: 4, category: s.CategoryGeneral));

        FadeOutSeconds = cfg.Bind(
            "General", "Fade Out Seconds", 1.5f,
            ConfigUi.RangeFloat(s.DescFadeOut, 0f, 5f,
                dispName: s.NameFadeOut, order: 3, category: s.CategoryGeneral));

        Volume = cfg.Bind(
            "General", "Volume", 0.8f,
            new ConfigDescription(s.DescVolume,
                new AcceptableValueRange<float>(0f, 1f),
                new ConfigurationManagerAttributes
                {
                    DispName = s.NameVolume,
                    Order = 2,
                    Category = s.CategoryGeneral,
                }));

        // Advanced settings: only visible when "Advanced settings" is enabled in Configuration Manager.
        VocalLayer = cfg.Bind(
            "General", "Vocal Layer", true,
            ConfigUi.BoolButtons(s.DescVocalLayer,
                isAdvanced: true, dispName: s.NameVocalLayer, order: 1, category: s.CategoryGeneral));

        // ---- Debug (the whole category is hidden under Advanced settings) ----
        FollowGameVolume = cfg.Bind(
            "Debug", "Follow Game Volume", true,
            ConfigUi.BoolButtons(s.DescFollowGameVolume,
                isAdvanced: true, dispName: s.NameFollowGameVolume, order: 3, category: s.CategoryDebug));

        ObserverLog = cfg.Bind(
            "Debug", "Observer Log", true,
            ConfigUi.BoolButtons(s.DescObserverLog,
                isAdvanced: true, dispName: s.NameObserverLog, order: 2, category: s.CategoryDebug));

        PauseWithGame = cfg.Bind(
            "Debug", "Pause With Game", true,
            ConfigUi.BoolButtons(s.DescPauseWithGame,
                isAdvanced: true, dispName: s.NamePauseWithGame, order: 1, category: s.CategoryDebug));
    }
}
