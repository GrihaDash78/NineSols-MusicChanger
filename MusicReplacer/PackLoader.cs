using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Newtonsoft.Json;

namespace NineSolsMusicReplacer;

/// <summary>One replacement track: maps a Wwise BGM event name to audio file(s).</summary>
public sealed class TrackDef
{
    public string Event;
    public string Title;
    public string PackId;
    public string InstrumentalPath; // full mix, or instrumental when VocalsPath is set
    public string VocalsPath;       // optional separate vocal layer
    public float GainDb;
    public float Start;             // playback segment start, seconds (0 = file start)
    public float End;               // playback segment end, seconds (0 = file end)
    public float LoopStart;
    public float LoopEnd;
    public string Loop = "whole";

    public bool HasVocals => !string.IsNullOrEmpty(VocalsPath);
    public float GainLinear => (float)Math.Pow(10.0, GainDb / 20.0);
}

public sealed class PackManifest
{
    [JsonProperty("format")] public int Format { get; set; } = 1;
    [JsonProperty("id")] public string Id { get; set; }
    [JsonProperty("name")] public string Name { get; set; }
    [JsonProperty("version")] public string Version { get; set; }
    [JsonProperty("tracks")] public List<PackTrack> Tracks { get; set; } = new List<PackTrack>();
}

public sealed class PackTrack
{
    [JsonProperty("event")] public string Event { get; set; }
    [JsonProperty("title")] public string Title { get; set; }
    [JsonProperty("instrumental")] public string Instrumental { get; set; }
    [JsonProperty("vocals")] public string Vocals { get; set; }
    [JsonProperty("gainDb")] public float GainDb { get; set; }
    [JsonProperty("start")] public float Start { get; set; }
    [JsonProperty("end")] public float End { get; set; }
    [JsonProperty("loopStart")] public float LoopStart { get; set; }
    [JsonProperty("loopEnd")] public float LoopEnd { get; set; }
    [JsonProperty("loop")] public string Loop { get; set; }
}

/// <summary>
/// Discovers music packs (any folder under BepInEx\plugins, including nested folders, and the
/// folder of this DLL that contains a pack.json) and selects the active track per Wwise event.
///
/// Several packs can be enabled at once. All packs live under one Configuration Manager category
/// "Music Packs": each pack gets two entries named after the pack (its id, or its display name
/// when that is shorter) - an on/off switch and a Priority slider. Priority range adapts to the
/// number of detected packs: 0..(pack count - 1), higher wins. On equal priority the pack listed
/// lower under "Music Packs" wins. Changing the switch or the priority rebuilds the active
/// mapping immediately for the next BGM event - no game restart needed. The track that is
/// already playing is left alone. Adding/removing/editing pack.json files still needs a restart.
/// </summary>
internal static class PackLoader
{
    public const string ManifestName = "pack.json";
    public const string PackSection = "Music Packs";
    public const int MinPriority = 0;
    /// <summary>Default priority of the regular (user-installed) packs.</summary>
    public const int RegularPackDefaultPriority = 1;
    /// <summary>Default priority of the example pack bundled inside the replacer plugin folder.</summary>
    public const int BundledPackDefaultPriority = 0;

    /// <summary>Active event -> track mapping. The dictionary reference is swapped atomically on rebuild.</summary>
    public static Dictionary<string, TrackDef> Tracks { get; private set; } = new Dictionary<string, TrackDef>(StringComparer.Ordinal);

    /// <summary>Upper end of the Priority slider: (number of detected packs - 1), at least 1.</summary>
    public static int MaxPriority { get; private set; } = 1;

    private sealed class PackState
    {
        public string Id;
        public string Name;
        public string Version;
        public string Dir;
        public string DirLabel;
        public string Label;
        public string KeyBase;
        public int ListIndex;
        public ConfigEntry<bool> Enabled;
        public ConfigEntry<int> Priority;
        public bool Bundled;
        public readonly List<TrackDef> Tracks = new List<TrackDef>();
    }

    private sealed class ParsedPack
    {
        public string Dir;
        public string DirLabel;
        public string FolderName;
        public string Id;
        public string Name;
        public string Version;
        public string Label;
        public string KeyBase;
        public bool Bundled;
        public PackManifest Manifest;
    }

    private static readonly List<PackState> Packs = new List<PackState>();
    private static readonly Dictionary<ConfigEntryBase, PackState> PackEntries = new Dictionary<ConfigEntryBase, PackState>();
    private static ManualLogSource _log;

    public static void LoadAll(ConfigFile config, ManualLogSource log)
    {
        _log = log;
        Packs.Clear();
        PackEntries.Clear();
        Tracks = new Dictionary<string, TrackDef>(StringComparer.Ordinal);
        MaxPriority = 1;

        var dirs = DiscoverPackDirs(log);
        if (dirs.Count == 0)
        {
            log.LogInfo("No music packs found (no pack.json under BepInEx\\plugins).");
            return;
        }

        string pluginsRoot = Path.GetFullPath(Paths.PluginPath);
        string assemblyDir = Path.GetFullPath(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));

        // Pass 1: read every manifest so the pack count is known before binding the config entries.
        var parsed = new List<ParsedPack>();
        foreach (var dir in dirs)
        {
            var manifest = ParseManifest(dir, log);
            if (manifest == null) continue;

            string folderName = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            string id = string.IsNullOrWhiteSpace(manifest.Id) ? folderName : manifest.Id.Trim();
            string name = string.IsNullOrWhiteSpace(manifest.Name) ? id : manifest.Name.Trim();
            string version = string.IsNullOrWhiteSpace(manifest.Version) ? "?" : manifest.Version.Trim();
            // The setting name column in Configuration Manager is narrow: show the shorter of id and name.
            string label = (name.Length < id.Length) ? name : id;

            parsed.Add(new ParsedPack
            {
                Dir = dir,
                DirLabel = MakeDirLabel(dir, pluginsRoot),
                FolderName = folderName,
                Id = id,
                Name = name,
                Version = version,
                Label = label,
                Bundled = IsUnder(dir, assemblyDir),
                Manifest = manifest,
            });
        }
        if (parsed.Count == 0)
        {
            log.LogInfo("Music packs found: 0 (no valid pack.json).");
            return;
        }

        // Unique config keys based on the pack id (duplicate ids get " (2)", " (3)", ...).
        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in parsed)
        {
            string baseKey = p.Id.Replace('=', '_').Replace('\r', ' ').Replace('\n', ' ');
            string key = baseKey;
            int suffix = 2;
            while (!usedKeys.Add(key)) key = $"{baseKey} ({suffix++})";
            if (key != baseKey)
            {
                p.Label += key.Substring(baseKey.Length);
                log.LogWarning($"Duplicate pack id '{p.Id}' in '{p.DirLabel}' - config key '{key}' used instead");
            }
            p.KeyBase = key;
        }

        // List order = alphabetical by the displayed pack name (same order as in Configuration Manager).
        parsed.Sort((a, b) =>
        {
            int c = string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            c = string.Compare(a.KeyBase, b.KeyBase, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            return string.Compare(a.Dir, b.Dir, StringComparison.OrdinalIgnoreCase);
        });

        int total = parsed.Count;
        MaxPriority = Math.Max(1, total - 1);

        // Pass 2: bind Enabled + Priority for each pack and load its tracks.
        for (int i = 0; i < total; i++)
        {
            var p = parsed[i];
            // Higher Order = higher on the list; each pack's switch and Priority stay adjacent.
            int orderEnabled = 2 * (total - i) + 1;
            int orderPriority = 2 * (total - i);
            int defaultPriority = p.Bundled ? BundledPackDefaultPriority : Math.Min(RegularPackDefaultPriority, MaxPriority);

            var s = Loc.S;
            string enabledDescription = string.Format(CultureInfo.InvariantCulture,
                s.PackEnableFormat, p.Name, p.Version, p.Id, p.DirLabel);
            string priorityDescription = string.Format(CultureInfo.InvariantCulture,
                s.PackPriorityFormat, p.Name, MinPriority, MaxPriority, defaultPriority,
                p.Bundled ? s.BundledDefaultSuffix : "");

            var enabled = config.Bind(PackSection, p.KeyBase, true,
                new ConfigDescription(
                    enabledDescription,
                    null,
                    new ConfigurationManagerAttributes
                    {
                        DispName = p.Label,
                        Order = orderEnabled,
                        Category = s.CategoryMusicPacks,
                        CustomDrawer = ConfigUi.DrawBoolButtons,
                    }));

            var priority = config.Bind(PackSection, p.KeyBase + " priority", defaultPriority,
                new ConfigDescription(
                    priorityDescription,
                    new AcceptableValueRange<int>(MinPriority, MaxPriority),
                    new ConfigurationManagerAttributes
                    {
                        DispName = p.Label + s.PrioritySuffix,
                        Order = orderPriority,
                        Category = s.CategoryMusicPacks,
                        ShowRangeAsPercent = false,
                    }));

            var pack = new PackState
            {
                Id = p.Id,
                Name = p.Name,
                Version = p.Version,
                Dir = p.Dir,
                DirLabel = p.DirLabel,
                Label = p.Label,
                KeyBase = p.KeyBase,
                ListIndex = i,
                Enabled = enabled,
                Priority = priority,
                Bundled = p.Bundled,
            };
            PackEntries[enabled] = pack;
            PackEntries[priority] = pack;
            Packs.Add(pack);

            log.LogInfo($"Pack '{p.Name}' v{p.Version} (id: {p.Id}, folder: {p.DirLabel}) " +
                        $"[{PackSection} / '{p.Label}': Enabled={enabled.Value}, Priority={priority.Value} (range {MinPriority}..{MaxPriority})]");

            LoadTracks(pack, p.Manifest, log);
        }

        log.LogInfo($"Music packs found: {Packs.Count}.");
        RebuildTracks("startup");
    }

    /// <summary>ConfigFile.SettingChanged handler: apply pack Enabled/Priority changes without a restart.</summary>
    public static void OnSettingChanged(object sender, SettingChangedEventArgs e)
    {
        if (e?.ChangedSetting == null) return;
        if (!PackEntries.TryGetValue(e.ChangedSetting, out var pack)) return;
        _log?.LogInfo($"Pack setting changed: [{PackSection}] {pack.Label}: {e.ChangedSetting.Definition.Key} = {e.ChangedSetting.BoxedValue}");
        RebuildTracks("settings changed");
    }

    /// <summary>ConfigFile.ConfigReloaded handler (external edits of the .cfg file while the game is running).</summary>
    public static void OnConfigReloaded(object sender, EventArgs e)
    {
        if (Packs.Count == 0) return;
        _log?.LogInfo("Config file reloaded - rebuilding active tracks");
        RebuildTracks("config reloaded");
    }

    // ---------------------------------------------------------------- discovery / parsing

    private static List<string> DiscoverPackDirs(ManualLogSource log)
    {
        var dirs = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddDir(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            try
            {
                if (!Directory.Exists(dir)) return;
                var full = Path.GetFullPath(dir);
                if (seen.Add(full) && File.Exists(Path.Combine(full, ManifestName))) dirs.Add(full);
            }
            catch (Exception e)
            {
                log.LogWarning($"Could not inspect pack folder '{dir}': {e.Message}");
            }
        }

        void ScanTree(string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            string fullRoot;
            try { fullRoot = Path.GetFullPath(root); }
            catch { return; }
            if (!Directory.Exists(fullRoot)) return;

            var stack = new Stack<string>();
            stack.Push(fullRoot);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                AddDir(d);
                string[] subs;
                try { subs = Directory.GetDirectories(d); }
                catch { continue; }
                foreach (var s in subs) stack.Push(s);
            }
        }

        ScanTree(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));
        ScanTree(Paths.PluginPath);

        dirs.Sort(StringComparer.OrdinalIgnoreCase);
        return dirs;
    }

    private static PackManifest ParseManifest(string dir, ManualLogSource log)
    {
        var manifestPath = Path.Combine(dir, ManifestName);
        try
        {
            var manifest = JsonConvert.DeserializeObject<PackManifest>(File.ReadAllText(manifestPath));
            if (manifest == null || manifest.Tracks == null)
            {
                log.LogWarning($"Empty manifest: {manifestPath}");
                return null;
            }
            return manifest;
        }
        catch (Exception e)
        {
            log.LogError($"Failed to parse {manifestPath}: {e.Message}");
            return null;
        }
    }

    private static void LoadTracks(PackState pack, PackManifest manifest, ManualLogSource log)
    {
        var eventsInPack = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in manifest.Tracks)
        {
            if (string.IsNullOrWhiteSpace(t?.Event))
            {
                log.LogWarning($"  [{pack.Id}] track without 'event' skipped");
                continue;
            }
            // Any Wwise event name is accepted: the plugin intercepts every event that an enabled
            // pack maps (boss themes, credits, area music, custom events from other mods, ...).
            // BossRegistry is only used by PackTool for suggestions.
            string eventName = t.Event.Trim();

            var inst = ResolveFile(pack.Dir, t.Instrumental);
            var vox = ResolveFile(pack.Dir, t.Vocals);
            if (inst == null && vox == null)
            {
                log.LogWarning($"  [{pack.Id}] {t.Event}: no audio files found ('{t.Instrumental}', '{t.Vocals}'), skipped");
                continue;
            }

            // A pack may ship only vocals? Not useful on its own; require the main file.
            if (inst == null)
            {
                log.LogWarning($"  [{pack.Id}] {t.Event}: instrumental/full-mix file '{t.Instrumental}' missing, skipped");
                continue;
            }

            if (!eventsInPack.Add(eventName))
            {
                log.LogWarning($"  [{pack.Id}] duplicate event '{eventName}' in the same pack - the later entry is used");
                pack.Tracks.RemoveAll(x => x.Event == eventName);
            }

            var def = new TrackDef
            {
                Event = eventName,
                Title = t.Title,
                PackId = pack.Id,
                InstrumentalPath = inst,
                VocalsPath = vox,
                GainDb = t.GainDb,
                Start = SanitizeSeconds(t.Start),
                End = SanitizeSeconds(t.End),
                LoopStart = SanitizeSeconds(t.LoopStart),
                LoopEnd = SanitizeSeconds(t.LoopEnd),
                Loop = string.IsNullOrEmpty(t.Loop) ? (t.LoopEnd > 0f ? "region" : "whole") : t.Loop,
            };
            pack.Tracks.Add(def);

            string segmentLog = def.Start > 0f || def.End > 0f
                ? $" segment=[{def.Start:F2},{(def.End > 0f ? def.End.ToString("F2") : "end")}]"
                : "";
            log.LogInfo($"  [{pack.Id}] {t.Event} -> '{t.Title}' inst={Path.GetFileName(inst)}" +
                        (vox != null ? $" vox={Path.GetFileName(vox)}" : " (no vocal layer)") +
                        segmentLog +
                        $" loop={def.Loop}");
        }
    }

    private static string MakeDirLabel(string dir, string pluginsRoot)
    {
        try
        {
            string rel = Path.GetRelativePath(pluginsRoot, dir);
            if (!rel.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(rel)) return rel;
        }
        catch { }
        return dir;
    }

    private static bool IsUnder(string dir, string root)
    {
        try
        {
            string d = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            // Equal paths count as bundled: Gale / r2modman flatten unknown folders (for example
            // ExamplePack\pack.json + *.mp3) directly into the plugin folder next to the DLL.
            if (d.Length < r.Length || !d.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return false;
            if (d.Length == r.Length) return true;
            return d[r.Length] == Path.DirectorySeparatorChar || d[r.Length] == Path.AltDirectorySeparatorChar;
        }
        catch
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- active track selection

    private static void RebuildTracks(string reason)
    {
        var candidates = new Dictionary<string, List<KeyValuePair<PackState, TrackDef>>>(StringComparer.Ordinal);
        int enabledPacks = 0, disabledPacks = 0;

        foreach (var pack in Packs)
        {
            if (pack.Enabled != null && !pack.Enabled.Value)
            {
                disabledPacks++;
                continue;
            }
            enabledPacks++;
            foreach (var track in pack.Tracks)
            {
                if (!candidates.TryGetValue(track.Event, out var list))
                    candidates[track.Event] = list = new List<KeyValuePair<PackState, TrackDef>>();
                list.Add(new KeyValuePair<PackState, TrackDef>(pack, track));
            }
        }

        var active = new Dictionary<string, TrackDef>(StringComparer.Ordinal);
        int conflicts = 0;
        foreach (var kv in candidates)
        {
            var list = kv.Value;
            if (list.Count > 1)
            {
                list.Sort(CompareCandidates);
                conflicts++;
                var sb = new StringBuilder();
                sb.Append($"Conflict {kv.Key}: winner '{list[0].Key.Id}' (priority {PriorityOf(list[0].Key)}, folder {list[0].Key.DirLabel})");
                for (int i = 1; i < list.Count; i++)
                    sb.Append($"; overridden '{list[i].Key.Id}' (priority {PriorityOf(list[i].Key)}, folder {list[i].Key.DirLabel})");
                _log?.LogInfo(sb.ToString());
            }
            active[kv.Key] = list[0].Value;
        }

        Tracks = active;
        _log?.LogInfo($"Active tracks: {active.Count} from {enabledPacks} enabled pack(s), {disabledPacks} disabled pack(s), {conflicts} event conflict(s) resolved ({reason})");
    }

    private static int PriorityOf(PackState pack)
    {
        int value = pack.Priority?.Value ?? 0;
        if (value < MinPriority) return MinPriority;
        if (value > MaxPriority) return MaxPriority;
        return value;
    }

    private static int CompareCandidates(KeyValuePair<PackState, TrackDef> a, KeyValuePair<PackState, TrackDef> b)
    {
        int c = PriorityOf(b.Key).CompareTo(PriorityOf(a.Key)); // higher priority first
        if (c != 0) return c;
        c = b.Key.ListIndex.CompareTo(a.Key.ListIndex); // equal priority: the pack lower in the list wins
        if (c != 0) return c;
        c = string.Compare(b.Key.Id, a.Key.Id, StringComparison.OrdinalIgnoreCase);
        if (c != 0) return c;
        return string.Compare(b.Key.Dir, a.Key.Dir, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------- helpers

    private static float SanitizeSeconds(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f) return 0f;
        return value;
    }

    private static string ResolveFile(string packDir, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return null;
        string normalized = relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(packDir, normalized));
        if (File.Exists(full)) return full;

        // Flat-layout fallback: old packs reference "audio/track.mp3", but Gale / r2modman
        // flatten folders, so the file may already sit directly next to pack.json.
        string fileName = Path.GetFileName(normalized);
        if (string.IsNullOrEmpty(fileName) || string.Equals(fileName, normalized, StringComparison.Ordinal)) return null;
        var flat = Path.GetFullPath(Path.Combine(packDir, fileName));
        return File.Exists(flat) ? flat : null;
    }
}
