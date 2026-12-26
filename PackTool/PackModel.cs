using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace PackTool;

/// <summary>One track entry of a music pack (mirrors PackLoader.PackTrack in the plugin).</summary>
internal sealed class PackEntry
{
    public string Event = "";
    public string Title = "";
    public string Instrumental = "";
    public string Vocals = "";
    public float GainDb;
    public float Start;
    public float End;
    public float LoopStart;
    public float LoopEnd;
    public string Loop = "whole";
}

/// <summary>
/// Loads and saves pack.json. Reading is tolerant (numbers may be strings, loop may be absent);
/// writing produces stable, human-readable JSON with LF line endings, 2-space indentation and
/// floats formatted with a dot and at most 3 decimals (e.g. 0.0, -5.0, 160.04).
/// </summary>
internal sealed class PackDocument
{
    public const string ManifestName = "pack.json";

    public int Format = 1;
    public string Id = "";
    public string Name = "";
    public string Version = "1.0.0";
    public List<PackEntry> Tracks = new List<PackEntry>();

    /// <summary>Full path of the pack.json this document was loaded from / is saved to.</summary>
    public string FilePath;

    public string PackDir => string.IsNullOrEmpty(FilePath) ? "" : Path.GetDirectoryName(FilePath);

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Name)) return Name;
            if (!string.IsNullOrWhiteSpace(Id)) return Id;
            return string.IsNullOrEmpty(PackDir) ? "pack" : Path.GetFileName(PackDir);
        }
    }

    public static PackDocument Load(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        using var json = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("pack.json: root must be an object");

        var doc = new PackDocument { FilePath = Path.GetFullPath(path) };
        doc.Format = GetInt(root, "format", 1);
        doc.Id = GetString(root, "id");
        doc.Name = GetString(root, "name");
        doc.Version = GetString(root, "version");
        if (string.IsNullOrEmpty(doc.Version)) doc.Version = "1.0.0";

        if (root.TryGetProperty("tracks", out var tracks) && tracks.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in tracks.EnumerateArray())
            {
                if (t.ValueKind != JsonValueKind.Object) continue;
                var e = new PackEntry
                {
                    Event = GetString(t, "event").Trim(),
                    Title = GetString(t, "title"),
                    Instrumental = GetString(t, "instrumental").Replace('\\', '/'),
                    Vocals = GetString(t, "vocals").Replace('\\', '/'),
                    GainDb = GetFloat(t, "gainDb", 0f),
                    Start = Sanitize(GetFloat(t, "start", 0f)),
                    End = Sanitize(GetFloat(t, "end", 0f)),
                    LoopStart = Sanitize(GetFloat(t, "loopStart", 0f)),
                    LoopEnd = Sanitize(GetFloat(t, "loopEnd", 0f)),
                    Loop = GetString(t, "loop").Trim().ToLowerInvariant(),
                };
                if (e.Loop != "whole" && e.Loop != "region" && e.Loop != "once")
                    e.Loop = !string.IsNullOrEmpty(e.Loop) ? "whole" : (e.LoopEnd > 0f ? "region" : "whole");
                doc.Tracks.Add(e);
            }
        }
        return doc;
    }

    public string ToJson()
    {
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append("  \"format\": ").Append(Format.ToString(CultureInfo.InvariantCulture)).Append(",\n");
        sb.Append("  \"id\": ").Append(JsonString(Id)).Append(",\n");
        sb.Append("  \"name\": ").Append(JsonString(Name)).Append(",\n");
        sb.Append("  \"version\": ").Append(JsonString(Version)).Append(",\n");
        sb.Append("  \"tracks\": [");
        if (Tracks.Count > 0) sb.Append('\n');
        for (int i = 0; i < Tracks.Count; i++)
        {
            var t = Tracks[i];
            sb.Append("    {\n");
            sb.Append("      \"event\": ").Append(JsonString(t.Event)).Append(",\n");
            sb.Append("      \"title\": ").Append(JsonString(t.Title)).Append(",\n");
            sb.Append("      \"instrumental\": ").Append(JsonString(t.Instrumental)).Append(",\n");
            sb.Append("      \"vocals\": ").Append(JsonString(t.Vocals)).Append(",\n");
            sb.Append("      \"gainDb\": ").Append(FormatFloat(t.GainDb)).Append(",\n");
            sb.Append("      \"start\": ").Append(FormatFloat(t.Start)).Append(",\n");
            sb.Append("      \"end\": ").Append(FormatFloat(t.End)).Append(",\n");
            sb.Append("      \"loop\": ").Append(JsonString(t.Loop)).Append(",\n");
            sb.Append("      \"loopStart\": ").Append(FormatFloat(t.LoopStart)).Append(",\n");
            sb.Append("      \"loopEnd\": ").Append(FormatFloat(t.LoopEnd)).Append("\n");
            sb.Append("    }");
            if (i < Tracks.Count - 1) sb.Append(',');
            sb.Append('\n');
        }
        if (Tracks.Count > 0) sb.Append("  ");
        sb.Append("]\n");
        sb.Append("}\n");
        return sb.ToString();
    }

    /// <summary>Writes pack.json (UTF-8 without BOM, LF line endings).</summary>
    public void Save(string path = null)
    {
        path = string.IsNullOrEmpty(path) ? FilePath : path;
        if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("No target path for pack.json");
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, ToJson(), new UTF8Encoding(false));
        FilePath = Path.GetFullPath(path);
    }

    // ---------------------------------------------------------------- helpers

    public static string FormatFloat(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) value = 0f;
        double r = Math.Round((double)value, 3, MidpointRounding.AwayFromZero);
        if (r == 0.0) r = 0.0; // normalise -0.0
        return r.ToString("0.0##", CultureInfo.InvariantCulture);
    }

    private static float Sanitize(float v) => float.IsNaN(v) || float.IsInfinity(v) || v < 0f ? 0f : v;

    // Keep apostrophes and non-ASCII text (e.g. Cyrillic titles) readable instead of \uXXXX escapes.
    // Hand-written on purpose: no reflection-based System.Text.Json serialization, so the tool also
    // works when published trimmed (JsonSerializer reflection is disabled by the trimmer).
    private static string JsonString(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    private static string GetString(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var p)) return "";
        return p.ValueKind switch
        {
            JsonValueKind.String => p.GetString() ?? "",
            JsonValueKind.Number => p.GetRawText(),
            _ => "",
        };
    }

    private static int GetInt(JsonElement obj, string name, int fallback)
    {
        if (!obj.TryGetProperty(name, out var p)) return fallback;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int n)) return n;
        if (p.ValueKind == JsonValueKind.String && int.TryParse(p.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
        return fallback;
    }

    private static float GetFloat(JsonElement obj, string name, float fallback)
    {
        if (!obj.TryGetProperty(name, out var p)) return fallback;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetSingle(out float f)) return f;
        if (p.ValueKind == JsonValueKind.String)
        {
            string s = (p.GetString() ?? "").Trim().Replace(',', '.');
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f)) return f;
        }
        return fallback;
    }
}
