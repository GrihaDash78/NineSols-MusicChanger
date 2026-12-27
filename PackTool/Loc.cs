using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PackTool;

internal enum UiLanguage
{
    Ru,
    En,
    ZhTw,
}

/// <summary>Current UI language and the localized string table.</summary>
internal static class Loc
{
    public static UiLanguage Current { get; private set; } = DetectFromSystem();
    public static Strings S { get; private set; } = Strings.For(Current);

    public static void SetLanguage(UiLanguage language)
    {
        Current = language;
        S = Strings.For(language);
    }

    public static string Code(UiLanguage language) => language switch
    {
        UiLanguage.Ru => "ru",
        UiLanguage.En => "en",
        UiLanguage.ZhTw => "zh-TW",
        _ => "en",
    };

    public static bool TryParseCode(string code, out UiLanguage language)
    {
        switch ((code ?? "").Trim().ToLowerInvariant())
        {
            case "ru": language = UiLanguage.Ru; return true;
            case "en": language = UiLanguage.En; return true;
            case "zh-tw": case "zh-hant": case "zh": language = UiLanguage.ZhTw; return true;
            default: language = UiLanguage.En; return false;
        }
    }

    /// <summary>System UI language → UI language (Russian → ru, Chinese → Traditional Chinese, anything else → English).</summary>
    public static UiLanguage DetectFromSystem()
    {
        foreach (var culture in new[] { CultureInfo.CurrentUICulture, CultureInfo.InstalledUICulture, CultureInfo.CurrentCulture })
        {
            if (culture == null) continue;
            UiLanguage? match = DetectFromCulture(culture);
            if (match.HasValue) return match.Value;
        }
        return UiLanguage.En;
    }

    /// <summary>Returns null for languages we do not ship, so the caller can fall through to the next culture.</summary>
    public static UiLanguage? DetectFromCulture(CultureInfo culture)
    {
        if (culture == null) return null;
        string name = (culture.Name ?? "").Replace('_', '-');
        if (name.StartsWith("ru", StringComparison.OrdinalIgnoreCase)) return UiLanguage.Ru;
        // The game's developers are from Taiwan; Traditional Chinese is the only Chinese we ship.
        if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return UiLanguage.ZhTw;
        return null;
    }

    public static string Fmt(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);

    /// <summary>Sanity checks for the string tables: nothing empty, same format placeholders in every language.</summary>
    internal static List<string> ValidateTables()
    {
        var errors = new List<string>();
        var placeholder = new Regex(@"\{(\d+)");
        var props = typeof(Strings).GetProperties();
        foreach (var p in props)
        {
            if (p.PropertyType != typeof(string)) continue;
            string ru = (string)p.GetValue(Strings.Ru);
            string en = (string)p.GetValue(Strings.En);
            string zh = (string)p.GetValue(Strings.ZhTw);
            if (string.IsNullOrWhiteSpace(ru)) errors.Add($"{p.Name}: Russian string is empty");
            if (string.IsNullOrWhiteSpace(en)) errors.Add($"{p.Name}: English string is empty");
            if (string.IsNullOrWhiteSpace(zh)) errors.Add($"{p.Name}: Chinese string is empty");

            var ruIdx = PlaceholderSet(placeholder, ru);
            foreach (var (lang, value) in new[] { ("en", en), ("zh-TW", zh) })
            {
                var idx = PlaceholderSet(placeholder, value);
                if (!ruIdx.SetEquals(idx))
                    errors.Add($"{p.Name}: {lang} placeholders ({string.Join(",", idx)}) differ from ru ({string.Join(",", ruIdx)})");
            }
        }
        return errors;
    }

    private static HashSet<string> PlaceholderSet(Regex regex, string text)
    {
        var set = new HashSet<string>();
        if (text == null) return set;
        foreach (Match m in regex.Matches(text)) set.Add(m.Groups[1].Value);
        return set;
    }
}

/// <summary>All user-visible PackTool strings. Properties are required so every language must fill each one.</summary>
internal sealed class Strings
{
    public static Strings For(UiLanguage language) => language switch
    {
        UiLanguage.Ru => Ru,
        UiLanguage.ZhTw => ZhTw,
        _ => En,
    };

    // ---- top bar / common ----
    public required string LanguageLabel { get; init; }
    public required string OpenFolder { get; init; }
    public required string PackLabel { get; init; }
    public required string Save { get; init; }
    public required string SaveTooltip { get; init; }
    public required string AudioFilter { get; init; }
    public required string Cancel { get; init; }

    // ---- left panel ----
    public required string EntriesLabel { get; init; }
    public required string Add { get; init; }
    public required string Remove { get; init; }
    public required string SummaryNoPackLine { get; init; }
    public required string SummaryNoPackHint { get; init; }
    public required string SummaryPack { get; init; }
    public required string SummaryVersion { get; init; }
    public required string SummaryEntries { get; init; }
    public required string SummaryFile { get; init; }
    public required string SummaryHintsTitle { get; init; }
    public required string SummaryHint1 { get; init; }
    public required string SummaryHint2 { get; init; }
    public required string SummaryHint3 { get; init; }
    public required string SummaryHint4 { get; init; }
    public required string SummaryHint5 { get; init; }
    public required string SummaryHint6 { get; init; }
    public required string SummaryHint7 { get; init; }
    public required string SummaryHint8 { get; init; }

    // ---- editor ----
    public required string EventLabel { get; init; }
    public required string TitleLabel { get; init; }
    public required string AudioFileLabel { get; init; }
    public required string Choose { get; init; }
    public required string GainLabel { get; init; }
    public required string LoopLabel { get; init; }
    public required string LoopWhole { get; init; }
    public required string LoopRegion { get; init; }
    public required string LoopOnce { get; init; }
    public required string StartLabel { get; init; }
    public required string EndLabel { get; init; }
    public required string LoopStartLabel { get; init; }
    public required string LoopEndLabel { get; init; }
    public required string HintZeroStart { get; init; }
    public required string HintSegmentEnd { get; init; }
    public required string EndHintRegionUnused { get; init; }
    public required string HintRegionSeconds { get; init; }
    public required string TooltipStart { get; init; }
    public required string TooltipEnd { get; init; }
    public required string TooltipLoopStart { get; init; }
    public required string TooltipLoopEnd { get; init; }
    public required string TooltipInsertPosition { get; init; }
    public required string Play { get; init; }
    public required string Pause { get; init; }
    public required string Resume { get; init; }
    public required string Stop { get; init; }
    public required string LoopTest { get; init; }
    public required string TooltipLoopTest { get; init; }
    public required string TooltipLoopTestSeconds { get; init; }
    public required string TooltipPlay { get; init; }
    public required string TooltipSeekBar { get; init; }
    public required string ZoomLabel { get; init; }
    public required string ZoomFit { get; init; }
    public required string ZoomValue { get; init; }
    public required string PosInitial { get; init; }
    public required string NoAudioBar { get; init; }
    public required string ValidationOk { get; init; }

    // ---- right panel info labels / statuses ----
    public required string InitialStatus { get; init; }
    public required string NoAudioSelected { get; init; }
    public required string NoPacksHint { get; init; }
    public required string NoEntriesHint { get; init; }
    public required string FileNotFound { get; init; }
    public required string ErrAudioOpen { get; init; }
    public required string OutsidePack { get; init; }
    public required string ReadError { get; init; }
    public required string StatusStopped { get; init; }
    public required string StatusPlaying { get; init; }
    public required string StatusPaused { get; init; }
    public required string StatusPlayingFrom { get; init; }
    public required string StatusSettingsApplied { get; init; }
    public required string StatusInvalidRegion { get; init; }
    public required string StatusLoopTestRegion { get; init; }
    public required string StatusLoopTestWhole { get; init; }
    public required string StatusTrackFinished { get; init; }
    public required string StatusPackOpened { get; init; }
    public required string StatusEntryAdded { get; init; }
    public required string StatusEntryRemoved { get; init; }
    public required string StatusAudioFile { get; init; }
    public required string StatusSaved { get; init; }
    public required string ErrPlayback { get; init; }
    public required string ErrAudioNotFound { get; init; }
    public required string ErrPlaybackStart { get; init; }

    // ---- validation issues ----
    public required string IssueNoAudio { get; init; }
    public required string IssueAudioNotFound { get; init; }
    public required string IssueEmptyTitle { get; init; }
    public required string IssueStartBeyondEnd { get; init; }
    public required string IssueRegionEndNotGreater { get; init; }
    public required string IssueRegionStartPastLoopEnd { get; init; }
    public required string IssueRegionLoopEndTooLong { get; init; }
    public required string IssueEmptySegment { get; init; }
    public required string IssueEndTooLong { get; init; }

    // ---- dialogs ----
    public required string DialogErrorTitle { get; init; }
    public required string DialogScanFailed { get; init; }
    public required string DialogNoPacksFound { get; init; }
    public required string DialogNoPacksTitle { get; init; }
    public required string DialogReadFailed { get; init; }
    public required string FolderBrowserDescription { get; init; }
    public required string DialogCopyFailed { get; init; }
    public required string DialogDuplicateEvent { get; init; }
    public required string DialogNewEntryTitle { get; init; }
    public required string AudioFileDialogTitle { get; init; }
    public required string DialogRemoveConfirm { get; init; }
    public required string DialogRemoveTitle { get; init; }
    public required string DialogReplaceFile { get; init; }
    public required string DialogReplaceFileTitle { get; init; }
    public required string DialogUnsaved { get; init; }
    public required string DialogUnsavedTitle { get; init; }
    public required string DialogInvalidFields { get; init; }
    public required string DialogSavingTitle { get; init; }
    public required string HardEmptyEvent { get; init; }
    public required string HardDuplicateEvent { get; init; }
    public required string HardNoAudio { get; init; }
    public required string DialogCannotSave { get; init; }
    public required string WarnMissingInPack { get; init; }
    public required string DialogWarnings { get; init; }
    public required string DialogSaveWarningsTitle { get; init; }
    public required string DialogSaveFailed { get; init; }
    public required string EventPromptLabel { get; init; }
    public required string EventPromptHint { get; init; }
    public required string DialogEmptyEvent { get; init; }
    public required string DialogUnknownEvent { get; init; }
    public required string DialogUnknownEventTitle { get; init; }

    // ================================================================ Russian

    public static readonly Strings Ru = new()
    {
        LanguageLabel = "Язык:",
        OpenFolder = "📁 Открыть папку…",
        PackLabel = "Пак:",
        Save = "💾 Сохранить",
        SaveTooltip = "Сохранить pack.json (Ctrl+S)",
        AudioFilter = "Аудио (*.mp3; *.wav)|*.mp3;*.wav|Все файлы (*.*)|*.*",
        Cancel = "Отмена",

        EntriesLabel = "Записи (события):",
        Add = "➕ Добавить…",
        Remove = "➖ Удалить",
        SummaryNoPackLine = "Пак не открыт.",
        SummaryNoPackHint = "Нажмите «Открыть папку…» и выберите папку plugins (например, Default\\BepInEx\\plugins) — pack.json ищется во всех вложенных папках.",
        SummaryPack = "Пак: {0}",
        SummaryVersion = "Версия: {0}   ID: {1}",
        SummaryEntries = "Записей: {0}",
        SummaryFile = "Файл: {0}",
        SummaryHintsTitle = "Подсказки:",
        SummaryHint1 = "• Запись выбирается по событию; аудиофайл задаётся отдельно и при выборе копируется в папку пака рядом с pack.json.",
        SummaryHint2 = "• start/end - сегмент воспроизведения, секунды от начала файла (0 = граница файла).",
        SummaryHint3 = "• whole - цикл по сегменту; region - цикл (end не используется); once - один раз.",
        SummaryHint4 = "• loopStart/loopEnd - абсолютные секунды файла.",
        SummaryHint5 = "• Полоса: клик/перетаскивание - перемотка; колесо мыши - масштаб (Shift+колесо, средняя кнопка или ПКМ - прокрутка); \nКрасная линия - позиция, синяя зона - цикл region, жёлтые линии - границы сегмента.",
        SummaryHint6 = "• «Проверить переход» стартует за N с (спинбокс 1-5, по умолчанию 3) до конца цикла/сегмента и продолжает играть после перехода.",
        SummaryHint7 = "• Позиция показывается в секундах с миллисекундами (без минут).",
        SummaryHint8 = "• Вокал инструментом не используется; поле vocals в pack.json сохраняется как есть.",

        EventLabel = "Событие:",
        TitleLabel = "Название:",
        AudioFileLabel = "Аудиофайл:",
        Choose = "📁 Выбрать…",
        GainLabel = "Громкость, дБ:",
        LoopLabel = "Режим цикла:",
        LoopWhole = "whole - весь трек/сегмент",
        LoopRegion = "region - цикл",
        LoopOnce = "once - один раз, без цикла",
        StartLabel = "Начало сегмента, s:",
        EndLabel = "Конец сегмента, s:",
        LoopStartLabel = "Начало цикла, s:",
        LoopEndLabel = "Конец цикла, s:",
        HintZeroStart = "0 = начало файла",
        HintSegmentEnd = "0 = до конца файла",
        EndHintRegionUnused = "не используется в region",
        HintRegionSeconds = "region; сек. файла",
        TooltipStart = "Абсолютная секунда начала воспроизводимого сегмента (0 = с начала файла).",
        TooltipEnd = "Абсолютная секунда конца сегмента (0 = до конца файла). Не используется в режиме region.",
        TooltipLoopStart = "Абсолютная секунда файла, куда возвращается цикл region.",
        TooltipLoopEnd = "Абсолютная секунда файла, где замыкается цикл region.",
        TooltipInsertPosition = "Вставить текущую позицию трека в это поле.",
        Play = "▶ Играть",
        Pause = "⏸ Пауза",
        Resume = "▶ Продолжить",
        Stop = "■ Стоп",
        LoopTest = "Проверить переход (за {0} с)",
        TooltipLoopTest = "Запуск за {0} с до loopEnd (region) или до конца сегмента (whole) с текущими настройками.\nПосле перехода на начало цикла воспроизведение продолжается. Для once недоступно.",
        TooltipLoopTestSeconds = "Сколько секунд до конца цикла (region) или сегмента (whole) играть перед проверкой перехода (1-5).",
        TooltipPlay = "Играть / пауза (пробел, когда фокус не в текстовом поле)",
        TooltipSeekBar = "Клик/перетаскивание - перемотка; колесо мыши - масштаб вокруг курсора; Shift+колесо, перетаскивание средней кнопкой или ПКМ - прокрутка.",
        ZoomLabel = "Масштаб:",
        ZoomFit = "⛶ Весь трек",
        ZoomValue = "×{0}",
        PosInitial = "0.000 s / 0.000 s",
        NoAudioBar = "нет аудио",
        ValidationOk = "✓ Параметры записи корректны",

        InitialStatus = "Откройте папку plugins с музыкальными паками.",
        NoAudioSelected = "Аудиофайл не выбран",
        NoPacksHint = "Откройте папку plugins с паками…",
        NoEntriesHint = "В паке нет записей - нажмите «Добавить…»",
        FileNotFound = "Файл не найден: {0}",
        ErrAudioOpen = "Не удалось открыть аудиофайл: {0}",
        OutsidePack = "найден вне папки пака",
        ReadError = "ошибка чтения",
        StatusStopped = "Остановлено",
        StatusPlaying = "Воспроизведение",
        StatusPaused = "Пауза",
        StatusPlayingFrom = "Играет с {0} s",
        StatusSettingsApplied = "Настройки применены - перезапуск с {0} s",
        StatusInvalidRegion = "Некорректный цикл region: проверьте loopStart / loopEnd / start",
        StatusLoopTestRegion = "Проверка перехода region: {0} s → {1} s → {2} s (играет дальше)",
        StatusLoopTestWhole = "Проверка перехода whole: {0} s → {1} s → {2} s (играет дальше)",
        StatusTrackFinished = "Трек доиграл",
        StatusPackOpened = "Открыт пак: {0}  ({1} записей)",
        StatusEntryAdded = "Добавлена запись {0} → {1}",
        StatusEntryRemoved = "Запись {0} удалена (не забудьте сохранить)",
        StatusAudioFile = "Аудиофайл: {0}",
        StatusSaved = "Сохранено: {0} ({1})",
        ErrPlayback = "Ошибка воспроизведения: {0}",
        ErrAudioNotFound = "Аудиофайл не найден: {0}",
        ErrPlaybackStart = "Не удалось запустить воспроизведение: {0}",

        IssueNoAudio = "не выбран аудиофайл",
        IssueAudioNotFound = "аудиофайл не найден: {0}",
        IssueEmptyTitle = "пустое название",
        IssueStartBeyondEnd = "start ≥ длины файла ({0} s) - плагин сыграет весь трек",
        IssueRegionEndNotGreater = "region: loopEnd должен быть больше loopStart",
        IssueRegionStartPastLoopEnd = "region: start ≥ loopEnd - регион не включится",
        IssueRegionLoopEndTooLong = "region: loopEnd > длины файла ({0} s)",
        IssueEmptySegment = "end ≤ start - сегмент пустой",
        IssueEndTooLong = "end > длины файла ({0} s) - будет зажат",

        DialogErrorTitle = "Ошибка",
        DialogScanFailed = "Не удалось просканировать папку:\n{0}",
        DialogNoPacksFound = "В папке не найдено {0}:\n{1}",
        DialogNoPacksTitle = "Паки не найдены",
        DialogReadFailed = "Не удалось прочитать {0}:\n{1}",
        FolderBrowserDescription = "Выберите папку plugins (pack.json ищется во всех вложенных папках)",
        DialogCopyFailed = "Не удалось скопировать аудиофайл:\n{0}",
        DialogDuplicateEvent = "Запись с событием «{0}» уже есть в паке.",
        DialogNewEntryTitle = "Новая запись",
        AudioFileDialogTitle = "Аудиофайл для {0}",
        DialogRemoveConfirm = "Удалить запись {0}?\n\nФайл аудио с диска не удаляется. Изменение вступит в силу после сохранения pack.json.",
        DialogRemoveTitle = "Удаление записи",
        DialogReplaceFile = "Файл {0} уже существует в папке пака.\nЗаменить его выбранным файлом?",
        DialogReplaceFileTitle = "Заменить файл?",
        DialogUnsaved = "Есть несохранённые изменения. Сохранить их?",
        DialogUnsavedTitle = "Несохранённые изменения",
        DialogInvalidFields = "Есть поля с некорректными значениями (подсвечены красным).\nИсправьте их перед сохранением.",
        DialogSavingTitle = "Сохранение",
        HardEmptyEvent = "есть запись с пустым событием",
        HardDuplicateEvent = "событие {0} встречается несколько раз",
        HardNoAudio = "{0}: не выбран аудиофайл",
        DialogCannotSave = "Сохранение невозможно:\n\n• {0}",
        WarnMissingInPack = "{0}: аудиофайл отсутствует в папке пака ({1})",
        DialogWarnings = "Замечания:\n\n• {0}\n\nВсё равно сохранить?",
        DialogSaveWarningsTitle = "Сохранение с замечаниями",
        DialogSaveFailed = "Не удалось сохранить pack.json:\n{0}",
        EventPromptLabel = "Имя события Wwise (например, BGM_Boss_A11_End):",
        EventPromptHint = "Можно ввести любое имя события вручную.",
        DialogEmptyEvent = "Введите имя события.",
        DialogUnknownEvent = "Событие «{0}» не входит в список известных событий BGM.\nМожно использовать любое имя события Wwise: плагин перехватывает каждое событие, указанное во включённом музыкальном паке.\nУбедитесь, что имя написано без ошибок (имена событий чувствительны к регистру).\n\nДобавить всё равно?",
        DialogUnknownEventTitle = "Неизвестное событие",
    };

    // ================================================================ English

    public static readonly Strings En = new()
    {
        LanguageLabel = "Language:",
        OpenFolder = "📁 Open folder…",
        PackLabel = "Pack:",
        Save = "💾 Save",
        SaveTooltip = "Save pack.json (Ctrl+S)",
        AudioFilter = "Audio (*.mp3; *.wav)|*.mp3;*.wav|All files (*.*)|*.*",
        Cancel = "Cancel",

        EntriesLabel = "Entries (events):",
        Add = "➕ Add…",
        Remove = "➖ Remove",
        SummaryNoPackLine = "No pack opened.",
        SummaryNoPackHint = "Click “Open folder…” and choose the plugins folder (for example Default\\BepInEx\\plugins) - pack.json is searched in all subfolders.",
        SummaryPack = "Pack: {0}",
        SummaryVersion = "Version: {0}   ID: {1}",
        SummaryEntries = "Entries: {0}",
        SummaryFile = "File: {0}",
        SummaryHintsTitle = "Hints:",
        SummaryHint1 = "• An entry is selected by event; the audio file is set separately and copied into the pack folder next to pack.json.",
        SummaryHint2 = "• start/end - playback segment in seconds from the start of the file (0 = file boundary).",
        SummaryHint3 = "• whole - loop over the segment; region - loop loopStart..loopEnd (end is ignored); once - play once.",
        SummaryHint4 = "• loopStart/loopEnd - absolute seconds in the file.",
        SummaryHint5 = "• Bar: click/drag to seek; mouse wheel zooms (Shift+wheel, middle-button or right-button drag pans); \nred line - position, blue area - region loop, amber lines - segment bounds.",
        SummaryHint6 = "• “Test loop wrap” starts N s (spin box 1-5, default 3) before the loop/segment end and keeps playing after the wrap.",
        SummaryHint7 = "• Position is shown in seconds with milliseconds (no minutes).",
        SummaryHint8 = "• Vocals are not used by the tool; the vocals field in pack.json is preserved as is.",

        EventLabel = "Event:",
        TitleLabel = "Title:",
        AudioFileLabel = "Audio file:",
        Choose = "📁 Choose…",
        GainLabel = "Gain, dB:",
        LoopLabel = "Loop mode:",
        LoopWhole = "whole - whole track / segment",
        LoopRegion = "region - loop loopStart..loopEnd",
        LoopOnce = "once - play once, no loop",
        StartLabel = "Segment start, s:",
        EndLabel = "Segment end, s:",
        LoopStartLabel = "Loop start, s:",
        LoopEndLabel = "Loop end, s:",
        HintZeroStart = "0 = start of file",
        HintSegmentEnd = "0 = to end of file",
        EndHintRegionUnused = "not used in region",
        HintRegionSeconds = "region; file seconds",
        TooltipStart = "Absolute second where the played segment starts (0 = from the start of the file).",
        TooltipEnd = "Absolute second where the segment ends (0 = to the end of the file). Not used in region mode.",
        TooltipLoopStart = "Absolute second in the file the region loop jumps back to.",
        TooltipLoopEnd = "Absolute second in the file where the region loop wraps.",
        TooltipInsertPosition = "Insert the current track position into this field.",
        Play = "▶ Play",
        Pause = "⏸ Pause",
        Resume = "▶ Resume",
        Stop = "■ Stop",
        LoopTest = "Test loop wrap (last {0} s)",
        TooltipLoopTest = "Starts {0} s before loopEnd (region) or the segment end (whole) with the current settings.\nPlayback keeps going after wrapping to the loop start. Not available for once.",
        TooltipLoopTestSeconds = "How many seconds before the loop (region) or segment (whole) end to play before testing the wrap (1-5).",
        TooltipPlay = "Play / pause (Space when focus is not in a text box)",
        TooltipSeekBar = "Click/drag to seek; mouse wheel zooms around the cursor; Shift+wheel, middle-button drag or right-button drag pans.",
        ZoomLabel = "Zoom:",
        ZoomFit = "⛶ Fit all",
        ZoomValue = "×{0}",
        PosInitial = "0.000 s / 0.000 s",
        NoAudioBar = "no audio",
        ValidationOk = "✓ Entry settings are valid",

        InitialStatus = "Open the plugins folder with music packs.",
        NoAudioSelected = "No audio file selected",
        NoPacksHint = "Open the plugins folder with packs…",
        NoEntriesHint = "No entries in the pack - click “Add…”",
        FileNotFound = "File not found: {0}",
        ErrAudioOpen = "Failed to open audio file: {0}",
        OutsidePack = "found outside the pack folder",
        ReadError = "read error",
        StatusStopped = "Stopped",
        StatusPlaying = "Playing",
        StatusPaused = "Paused",
        StatusPlayingFrom = "Playing from {0} s",
        StatusSettingsApplied = "Settings applied - restarted from {0} s",
        StatusInvalidRegion = "Invalid region loop: check loopStart / loopEnd / start",
        StatusLoopTestRegion = "Region wrap test: {0} s → {1} s → {2} s (keeps playing)",
        StatusLoopTestWhole = "Whole wrap test: {0} s → {1} s → {2} s (keeps playing)",
        StatusTrackFinished = "Track finished",
        StatusPackOpened = "Opened pack: {0}  ({1} entries)",
        StatusEntryAdded = "Added entry {0} → {1}",
        StatusEntryRemoved = "Entry {0} removed (remember to save)",
        StatusAudioFile = "Audio file: {0}",
        StatusSaved = "Saved: {0} ({1})",
        ErrPlayback = "Playback error: {0}",
        ErrAudioNotFound = "Audio file not found: {0}",
        ErrPlaybackStart = "Failed to start playback: {0}",

        IssueNoAudio = "no audio file selected",
        IssueAudioNotFound = "audio file not found: {0}",
        IssueEmptyTitle = "empty title",
        IssueStartBeyondEnd = "start ≥ file length ({0} s) - the plugin will play the whole track",
        IssueRegionEndNotGreater = "region: loopEnd must be greater than loopStart",
        IssueRegionStartPastLoopEnd = "region: start ≥ loopEnd - the region will not engage",
        IssueRegionLoopEndTooLong = "region: loopEnd > file length ({0} s)",
        IssueEmptySegment = "end ≤ start - empty segment",
        IssueEndTooLong = "end > file length ({0} s) - will be clamped",

        DialogErrorTitle = "Error",
        DialogScanFailed = "Failed to scan the folder:\n{0}",
        DialogNoPacksFound = "{0} was not found in the folder:\n{1}",
        DialogNoPacksTitle = "No packs found",
        DialogReadFailed = "Failed to read {0}:\n{1}",
        FolderBrowserDescription = "Choose the plugins folder (pack.json is searched in all subfolders)",
        DialogCopyFailed = "Failed to copy the audio file:\n{0}",
        DialogDuplicateEvent = "An entry for event “{0}” already exists in the pack.",
        DialogNewEntryTitle = "New entry",
        AudioFileDialogTitle = "Audio file for {0}",
        DialogRemoveConfirm = "Remove entry {0}?\n\nAudio files are not deleted from disk. The change takes effect after saving pack.json.",
        DialogRemoveTitle = "Remove entry",
        DialogReplaceFile = "The file {0} already exists in the pack folder.\nReplace it with the selected file?",
        DialogReplaceFileTitle = "Replace file?",
        DialogUnsaved = "There are unsaved changes. Save them?",
        DialogUnsavedTitle = "Unsaved changes",
        DialogInvalidFields = "Some fields have invalid values (highlighted in red).\nFix them before saving.",
        DialogSavingTitle = "Saving",
        HardEmptyEvent = "an entry has an empty event",
        HardDuplicateEvent = "event {0} appears more than once",
        HardNoAudio = "{0}: no audio file selected",
        DialogCannotSave = "Cannot save:\n\n• {0}",
        WarnMissingInPack = "{0}: audio file is missing from the pack folder ({1})",
        DialogWarnings = "Warnings:\n\n• {0}\n\nSave anyway?",
        DialogSaveWarningsTitle = "Save with warnings",
        DialogSaveFailed = "Failed to save pack.json:\n{0}",
        EventPromptLabel = "Wwise event name (for example, BGM_Boss_A11_End):",
        EventPromptHint = "You can type any event name manually.",
        DialogEmptyEvent = "Enter an event name.",
        DialogUnknownEvent = "The event “{0}” is not in the list of known BGM events.\nAny Wwise event name can be used: the plugin intercepts every event mapped in an enabled music pack.\nMake sure the spelling is correct (event names are case-sensitive).\n\nAdd anyway?",
        DialogUnknownEventTitle = "Unknown event",
    };

    // ================================================================ Traditional Chinese (Taiwan)

    public static readonly Strings ZhTw = new()
    {
        LanguageLabel = "語言：",
        OpenFolder = "📁 開啟資料夾…",
        PackLabel = "音樂包：",
        Save = "💾 儲存",
        SaveTooltip = "儲存 pack.json（Ctrl+S）",
        AudioFilter = "音訊 (*.mp3; *.wav)|*.mp3;*.wav|所有檔案 (*.*)|*.*",
        Cancel = "取消",

        EntriesLabel = "項目（事件）：",
        Add = "➕ 新增…",
        Remove = "➖ 刪除",
        SummaryNoPackLine = "尚未開啟音樂包。",
        SummaryNoPackHint = "按「開啟資料夾…」並選擇 plugins 資料夾（例如 Default\\BepInEx\\plugins）- 會在全部子資料夾中尋找 pack.json。",
        SummaryPack = "音樂包：{0}",
        SummaryVersion = "版本：{0}   ID：{1}",
        SummaryEntries = "項目數：{0}",
        SummaryFile = "檔案：{0}",
        SummaryHintsTitle = "提示：",
        SummaryHint1 = "• 依事件選擇項目；音訊檔案另行設定，選擇時會複製到音樂包資料夾（與 pack.json 同層）。",
        SummaryHint2 = "• start/end - 播放片段，從檔案開頭起算的秒數（0 = 檔案邊界）。",
        SummaryHint3 = "• whole - 依片段循環；region - 循環 loopStart..loopEnd（忽略 end）；once - 播放一次。",
        SummaryHint4 = "• loopStart/loopEnd - 檔案中的絕對秒數。",
        SummaryHint5 = "• 進度條：點擊／拖曳可跳轉；滑鼠滾輪可縮放（Shift+滾輪、按住中鍵或右鍵拖曳可捲動）；\n紅線為目前位置，藍色區塊為 region 循環，琥珀色線為片段邊界。",
        SummaryHint6 = "• 「測試循環接合」會從循環／片段結束前 N 秒（微調框 1-5，預設 3）開始，接合後持續播放。",
        SummaryHint7 = "• 位置以秒加毫秒顯示（不顯示分鐘）。",
        SummaryHint8 = "• 工具不使用人聲；pack.json 中的 vocals 欄位會原樣保留。",

        EventLabel = "事件：",
        TitleLabel = "名稱：",
        AudioFileLabel = "音訊檔案：",
        Choose = "📁 選擇…",
        GainLabel = "增益（dB）：",
        LoopLabel = "循環模式：",
        LoopWhole = "whole - 整首曲目／片段",
        LoopRegion = "region - 循環 loopStart..loopEnd",
        LoopOnce = "once - 播放一次，不循環",
        StartLabel = "片段開始（秒）：",
        EndLabel = "片段結束（秒）：",
        LoopStartLabel = "循環開始（秒）：",
        LoopEndLabel = "循環結束（秒）：",
        HintZeroStart = "0 = 檔案開頭",
        HintSegmentEnd = "0 = 至檔案結尾",
        EndHintRegionUnused = "region 模式不使用",
        HintRegionSeconds = "region；檔案秒數",
        TooltipStart = "播放片段開始的絕對秒數（0 = 從檔案開頭）。",
        TooltipEnd = "片段結束的絕對秒數（0 = 至檔案結尾）。region 模式不使用。",
        TooltipLoopStart = "region 循環跳回的檔案絕對秒數。",
        TooltipLoopEnd = "region 循環接合的絕對秒數。",
        TooltipInsertPosition = "將目前曲目位置插入此欄位。",
        Play = "▶ 播放",
        Pause = "⏸ 暫停",
        Resume = "▶ 繼續",
        Stop = "■ 停止",
        LoopTest = "測試循環接合（最後 {0} 秒）",
        TooltipLoopTest = "依目前設定從 loopEnd（region）或片段結尾（whole）前 {0} 秒開始播放。\n接合回循環開頭後會持續播放。once 模式不適用。",
        TooltipLoopTestSeconds = "測試接合前要從循環（region）或片段（whole）結束前多少秒開始播放（1-5）。",
        TooltipPlay = "播放／暫停（焦點不在文字方塊時按空白鍵）",
        TooltipSeekBar = "點擊／拖曳可跳轉；滑鼠滾輪以游標為中心縮放；Shift+滾輪、按住中鍵或右鍵拖曳可捲動。",
        ZoomLabel = "縮放：",
        ZoomFit = "⛶ 整首",
        ZoomValue = "×{0}",
        PosInitial = "0.000 s / 0.000 s",
        NoAudioBar = "沒有音訊",
        ValidationOk = "✓ 項目設定正確",

        InitialStatus = "請開啟包含音樂包的 plugins 資料夾。",
        NoAudioSelected = "尚未選擇音訊檔案",
        NoPacksHint = "請開啟包含音樂包的 plugins 資料夾…",
        NoEntriesHint = "音樂包中沒有項目 - 請按「新增…」",
        FileNotFound = "找不到檔案：{0}",
        ErrAudioOpen = "無法開啟音訊檔案：{0}",
        OutsidePack = "在音樂包資料夾外找到",
        ReadError = "讀取錯誤",
        StatusStopped = "已停止",
        StatusPlaying = "播放中",
        StatusPaused = "已暫停",
        StatusPlayingFrom = "從 {0} s 開始播放",
        StatusSettingsApplied = "已套用設定 - 從 {0} s 重新開始",
        StatusInvalidRegion = "region 循環無效：請檢查 loopStart／loopEnd／start",
        StatusLoopTestRegion = "region 接合測試：{0} s → {1} s → {2} s（持續播放）",
        StatusLoopTestWhole = "whole 接合測試：{0} s → {1} s → {2} s（持續播放）",
        StatusTrackFinished = "曲目已播畢",
        StatusPackOpened = "已開啟音樂包：{0}（{1} 個項目）",
        StatusEntryAdded = "已新增項目 {0} → {1}",
        StatusEntryRemoved = "已移除項目 {0}（別忘了儲存）",
        StatusAudioFile = "音訊檔案：{0}",
        StatusSaved = "已儲存：{0}（{1}）",
        ErrPlayback = "播放錯誤：{0}",
        ErrAudioNotFound = "找不到音訊檔案：{0}",
        ErrPlaybackStart = "無法開始播放：{0}",

        IssueNoAudio = "未選擇音訊檔案",
        IssueAudioNotFound = "找不到音訊檔案：{0}",
        IssueEmptyTitle = "名稱為空",
        IssueStartBeyondEnd = "start ≥ 檔案長度（{0} s）- 外掛將播放整首曲目",
        IssueRegionEndNotGreater = "region：loopEnd 必須大於 loopStart",
        IssueRegionStartPastLoopEnd = "region：start ≥ loopEnd - 循環區間不會生效",
        IssueRegionLoopEndTooLong = "region：loopEnd 大於檔案長度（{0} s）",
        IssueEmptySegment = "end ≤ start - 片段為空",
        IssueEndTooLong = "end 大於檔案長度（{0} s）- 將被截斷",

        DialogErrorTitle = "錯誤",
        DialogScanFailed = "無法掃描資料夾：\n{0}",
        DialogNoPacksFound = "在資料夾中找不到 {0}：\n{1}",
        DialogNoPacksTitle = "找不到音樂包",
        DialogReadFailed = "無法讀取 {0}：\n{1}",
        FolderBrowserDescription = "選擇 plugins 資料夾（會在全部子資料夾中尋找 pack.json）",
        DialogCopyFailed = "無法複製音訊檔案：\n{0}",
        DialogDuplicateEvent = "音樂包中已有事件「{0}」的項目。",
        DialogNewEntryTitle = "新增項目",
        AudioFileDialogTitle = "{0} 的音訊檔案",
        DialogRemoveConfirm = "要移除項目 {0} 嗎？\n\n不會從磁碟刪除音訊檔案。變更會在儲存 pack.json 後生效。",
        DialogRemoveTitle = "移除項目",
        DialogReplaceFile = "音樂包資料夾中已存在檔案 {0}。\n要用選取的檔案取代嗎？",
        DialogReplaceFileTitle = "取代檔案？",
        DialogUnsaved = "有未儲存的變更。要儲存嗎？",
        DialogUnsavedTitle = "未儲存的變更",
        DialogInvalidFields = "有些欄位的值無效（以紅色標示）。\n儲存前請先修正。",
        DialogSavingTitle = "儲存",
        HardEmptyEvent = "有項目的事件名稱為空",
        HardDuplicateEvent = "事件 {0} 重複出現",
        HardNoAudio = "{0}：未選擇音訊檔案",
        DialogCannotSave = "無法儲存：\n\n• {0}",
        WarnMissingInPack = "{0}：音樂包資料夾中缺少音訊檔案（{1}）",
        DialogWarnings = "注意事項：\n\n• {0}\n\n仍要儲存嗎？",
        DialogSaveWarningsTitle = "儲存時有注意事項",
        DialogSaveFailed = "無法儲存 pack.json：\n{0}",
        EventPromptLabel = "Wwise 事件名稱（例如 BGM_Boss_A11_End）：",
        EventPromptHint = "也可以手動輸入任何事件名稱。",
        DialogEmptyEvent = "請輸入事件名稱。",
        DialogUnknownEvent = "事件「{0}」不在已知 BGM 事件清單中。\n可以使用任何 Wwise 事件名稱：外掛會攔截已啟用音樂包中對應的每個事件。\n請確認拼寫正確（事件名稱區分大小寫）。\n\n仍要新增嗎？",
        DialogUnknownEventTitle = "未知事件",
    };
}
