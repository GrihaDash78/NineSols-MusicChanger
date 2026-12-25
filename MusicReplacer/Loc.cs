using System;
using System.Globalization;
using UnityEngine;

namespace NineSolsMusicReplacer;

internal enum UiLanguage
{
    En,
    Ru,
    ZhTw,
}

/// <summary>
/// Language of the settings shown in the BepInEx Configuration Manager (F1) window.
/// Detected automatically at startup: the game's selected language (I2 Localization stores it in
/// PlayerPrefs as "I2 Language"), then the system language, then the OS UI culture.
/// English is the fallback. Config section/key names stay English; only displayed categories,
/// setting names, button labels and descriptions are localized.
/// </summary>
internal static class Loc
{
    public static UiLanguage Current { get; private set; } = UiLanguage.En;
    public static Strings S { get; private set; } = Strings.For(UiLanguage.En);

    public static string Code => Current switch
    {
        UiLanguage.Ru => "ru",
        UiLanguage.ZhTw => "zh-TW",
        _ => "en",
    };

    public static void Detect(out string source)
    {
        Current = DetectLanguage(out source);
        S = Strings.For(Current);
    }

    internal static UiLanguage DetectLanguage(out string source)
    {
        // 1. The language chosen in the game's own menu (I2 Localization's PlayerPrefs entry).
        string saved = "";
        try { saved = PlayerPrefs.GetString("I2 Language", "") ?? ""; } catch { }
        if (!string.IsNullOrWhiteSpace(saved))
        {
            source = $"game language '{saved.Trim()}'";
            return FromLanguageName(saved);
        }

        // 2. OS language as reported by Unity (the same source I2 Localization uses by default).
        try
        {
            SystemLanguage system = Application.systemLanguage;
            if (system != SystemLanguage.Unknown)
            {
                source = $"system language '{system}'";
                return FromSystemLanguage(system);
            }
        }
        catch { }

        // 3. OS UI culture fallback (same rule as PackTool).
        foreach (var culture in new[] { CultureInfo.CurrentUICulture, CultureInfo.InstalledUICulture, CultureInfo.CurrentCulture })
        {
            if (culture == null) continue;
            string name = (culture.Name ?? "").Replace('_', '-');
            if (name.StartsWith("ru", StringComparison.OrdinalIgnoreCase))
            {
                source = $"system culture '{name}'";
                return UiLanguage.Ru;
            }
            if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            {
                source = $"system culture '{name}'";
                return UiLanguage.ZhTw;
            }
        }

        source = "default";
        return UiLanguage.En;
    }

    internal static UiLanguage FromSystemLanguage(SystemLanguage language)
    {
        switch (language)
        {
            case SystemLanguage.Russian:
                return UiLanguage.Ru;
            case SystemLanguage.ChineseTraditional:
            case SystemLanguage.ChineseSimplified:
            case SystemLanguage.Chinese:
                // The game is from Taiwan; Traditional Chinese is the only Chinese we ship.
                return UiLanguage.ZhTw;
            default:
                return UiLanguage.En;
        }
    }

    internal static UiLanguage FromLanguageName(string value)
    {
        string v = (value ?? "").Trim().ToLowerInvariant();
        if (v.StartsWith("ru", StringComparison.Ordinal) || v.Contains("russian")) return UiLanguage.Ru;
        if (v.StartsWith("zh", StringComparison.Ordinal) || v.Contains("chinese")) return UiLanguage.ZhTw;
        // Any other game language (English, Korean, Japanese, Customize, ...) falls back to English.
        return UiLanguage.En;
    }
}

/// <summary>All localizable text shown by the plugin in Configuration Manager.</summary>
internal sealed class Strings
{
    public static Strings For(UiLanguage language) => language switch
    {
        UiLanguage.Ru => Ru,
        UiLanguage.ZhTw => ZhTw,
        _ => En,
    };

    // ---- category headings ----
    public string CategoryGeneral;
    public string CategoryDebug;
    public string CategoryMusicPacks;

    // ---- two-button boolean drawer ----
    public string BoolEnabled;
    public string BoolDisabled;

    // ---- General settings ----
    public string NameEnabled;
    public string NameStreaming;
    public string NameVolume;
    public string NameFadeIn;
    public string NameFadeOut;
    public string NameVocalLayer;
    public string DescEnabled;
    public string DescStreaming;
    public string DescVolume;
    public string DescFadeIn;
    public string DescFadeOut;
    public string DescVocalLayer;

    // ---- Debug settings ----
    public string NameFollowGameVolume;
    public string NamePauseWithGame;
    public string NameObserverLog;
    public string DescFollowGameVolume;
    public string DescPauseWithGame;
    public string DescObserverLog;

    // ---- Music Packs settings (formatted) ----
    // {0}=name, {1}=version, {2}=id, {3}=folder
    public string PackEnableFormat;
    // {0}=name, {1}=min, {2}=max, {3}=default priority, {4}=bundled pack suffix
    public string PackPriorityFormat;
    public string BundledDefaultSuffix;
    public string PrioritySuffix;

    public static readonly Strings En = new Strings
    {
        CategoryGeneral = "General",
        CategoryDebug = "Debug",
        CategoryMusicPacks = "Music Packs",

        BoolEnabled = "Enabled",
        BoolDisabled = "Disabled",

        NameEnabled = "Enabled",
        NameStreaming = "Streaming",
        NameVolume = "Volume",
        NameFadeIn = "Fade In Seconds",
        NameFadeOut = "Fade Out Seconds",
        NameVocalLayer = "Vocal Layer",
        DescEnabled = "Master switch for music replacement. When false the game plays its original music.",
        DescStreaming = "Stream MP3 audio on demand: playback starts almost instantly, while a dedicated background thread decodes the file a few seconds ahead. " +
            "Set to false to decode the whole track into memory before playback starts (classic mode: " +
            "~1-2 s start delay, a little more memory). Applies to the next track that starts.",
        DescVolume = "Playback volume of replacement tracks (0..1).",
        DescFadeIn = "Fade-in duration when a replacement track starts.",
        DescFadeOut = "Fade-out duration when a replacement track is stopped.",
        DescVocalLayer = "Play the separate vocal layer (if the music pack provides one). Can be toggled at any time, takes effect immediately.",

        NameFollowGameVolume = "Follow Game Volume",
        NamePauseWithGame = "Pause With Game",
        NameObserverLog = "Observer Log",
        DescFollowGameVolume = "Scale replacement music by the game's Master and BGM volume sliders (Settings > Audio). Takes effect immediately.",
        DescPauseWithGame = "When the pause menu opens, lower replacement music by 10 dB (same as the game's own music under pause) and restore it on resume.",
        DescObserverLog = "Log BGM-related audio events (PlaySound/StopSound/SetBGMState/Pause) to the BepInEx log. Useful to map boss music events.",

        PackEnableFormat = "Enable music pack '{0}' v{1} (id: {2}, folder: {3}). " +
            "Takes effect on the next BGM event; a track that is already playing keeps playing.",
        PackPriorityFormat = "Selection priority of pack '{0}' ({1}..{2}; higher wins; default {3}{4}). " +
            "When several enabled packs define the same event, the pack with the higher Priority wins; " +
            "on equal Priority the pack listed lower under Music Packs wins. " +
            "Takes effect on the next BGM event; a track that is already playing keeps playing.",
        BundledDefaultSuffix = " for the bundled example pack",
        PrioritySuffix = " priority",
    };

    public static readonly Strings Ru = new Strings
    {
        CategoryGeneral = "Главное",
        CategoryDebug = "Отладка",
        CategoryMusicPacks = "Музыкальные паки",

        BoolEnabled = "Включено",
        BoolDisabled = "Отключено",

        NameEnabled = "Включено",
        NameStreaming = "Потоковый режим",
        NameVolume = "Громкость",
        NameFadeIn = "Появление, с",
        NameFadeOut = "Затухание, с",
        NameVocalLayer = "Вокальный слой",
        DescEnabled = "Главный переключатель замены музыки. Если выключено, играет оригинальная музыка игры.",
        DescStreaming = "Потоковое декодирование MP3 по требованию: музыка начинается почти сразу, а файл декодируется в фоне отдельным потоком на несколько секунд вперёд. " +
            "Выключите, чтобы декодировать весь трек в память до начала воспроизведения (классический режим: " +
            "задержка старта ~1-2 с, чуть больше памяти). Применяется к следующему запускаемому треку.",
        DescVolume = "Громкость воспроизведения заменяющих треков (0..1).",
        DescFadeIn = "Длительность плавного появления при запуске заменяющего трека.",
        DescFadeOut = "Длительность плавного затухания при остановке заменяющего трека.",
        DescVocalLayer = "Воспроизводить отдельную вокальную дорожку (если музыкальный пак её предоставляет). Можно переключать в любой момент, действует сразу.",

        NameFollowGameVolume = "Громкость игры",
        NamePauseWithGame = "Пауза с игрой",
        NameObserverLog = "Журнал событий",
        DescFollowGameVolume = "Масштабировать заменяющую музыку по ползункам общей громкости и громкости BGM в настройках игры (Настройки > Звук). Действует сразу.",
        DescPauseWithGame = "При открытии меню паузы снижать громкость заменяющей музыки на 10 дБ (как собственная музыка игры на паузе) и восстанавливать при возобновлении.",
        DescObserverLog = "Записывать в лог BepInEx события аудио, связанные с BGM (PlaySound/StopSound/SetBGMState/Pause). Полезно для сопоставления событий музыки боссов.",

        PackEnableFormat = "Включить музыкальный пак «{0}» v{1} (id: {2}, папка: {3}). " +
            "Вступает в силу со следующего события BGM; уже играющий трек продолжает играть.",
        PackPriorityFormat = "Приоритет выбора пака «{0}» ({1}..{2}; больше — выше; по умолчанию {3}{4}). " +
            "Если несколько включённых паков задают одно событие, побеждает пак с большим приоритетом; " +
            "при равном приоритете побеждает пак, расположенный ниже в разделе «Музыкальные паки». " +
            "Вступает в силу со следующего события BGM; уже играющий трек продолжает играть.",
        BundledDefaultSuffix = " для встроенного пака-примера",
        PrioritySuffix = " приоритет",
    };

    public static readonly Strings ZhTw = new Strings
    {
        CategoryGeneral = "一般",
        CategoryDebug = "偵錯",
        CategoryMusicPacks = "音樂包",

        BoolEnabled = "啟用",
        BoolDisabled = "停用",

        NameEnabled = "啟用",
        NameStreaming = "串流模式",
        NameVolume = "音量",
        NameFadeIn = "淡入秒數",
        NameFadeOut = "淡出秒數",
        NameVocalLayer = "人聲軌",
        DescEnabled = "音樂替換的總開關。關閉時播放遊戲原始音樂。",
        DescStreaming = "隨選串流解碼 MP3：音樂幾乎立即開始，並由專用背景執行緒提前數秒解碼檔案。 " +
            "關閉後會在播放開始前將整首曲目解碼到記憶體（傳統模式：啟動延遲約 1-2 秒，佔用較多記憶體）。套用於下一首開始的曲目。",
        DescVolume = "替換曲目的播放音量（0..1）。",
        DescFadeIn = "替換曲目開始時的淡入時間。",
        DescFadeOut = "替換曲目停止時的淡出時間。",
        DescVocalLayer = "播放獨立的人聲軌（若音樂包提供）。可隨時切換，立即生效。",

        NameFollowGameVolume = "跟隨遊戲音量",
        NamePauseWithGame = "隨遊戲暫停",
        NameObserverLog = "事件日誌",
        DescFollowGameVolume = "依遊戲的主音量與 BGM 音量滑桿調整替換音樂（設定 > 音訊）。立即生效。",
        DescPauseWithGame = "開啟暫停選單時，將替換音樂降低 10 dB（與遊戲原始音樂暫停時相同），恢復遊戲時還原。",
        DescObserverLog = "將與 BGM 相關的音訊事件（PlaySound/StopSound/SetBGMState/Pause）記錄到 BepInEx 日誌。適合用來對應頭目音樂事件。",

        PackEnableFormat = "啟用音樂包「{0}」v{1}（id：{2}，資料夾：{3}）。" +
            "於下一個 BGM 事件生效；正在播放的曲目會持續播放。",
        PackPriorityFormat = "音樂包「{0}」的選擇優先級（{1}..{2}；越高越優先；預設 {3}{4}）。" +
            "當多個啟用的音樂包定義相同事件時，優先級較高的音樂包勝出；" +
            "優先級相同時，在「音樂包」清單中位置較低的音樂包勝出。" +
            "於下一個 BGM 事件生效；正在播放的曲目會持續播放。",
        BundledDefaultSuffix = "（內建範例音樂包）",
        PrioritySuffix = " 優先級",
    };
}
