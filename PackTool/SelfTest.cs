using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using NineSolsMusicReplacer;

namespace PackTool;

/// <summary>
/// Headless checks (`PackTool.exe --selftest &lt;pack.json&gt; &lt;report.txt&gt;`): JSON round-trip,
/// preview player region/once behavior on a generated WAV, waveform overview and LUFS helper.
/// </summary>
internal static class SelfTest
{
    private static readonly List<string> Lines = new List<string>();
    private static bool _failed;

    private static void Check(bool condition, string name, string details = null)
    {
        Lines.Add((condition ? "PASS  " : "FAIL  ") + name + (details != null ? "  [" + details + "]" : ""));
        if (!condition) _failed = true;
    }

    private static void Note(string text) => Lines.Add("NOTE  " + text);

    public static int Run(string packPath, string reportPath)
    {
        try
        {
            TestRoundTrip(packPath);
            TestLocalization();
            TestAudioStack();
            TestPrefetchLayer();
            TestMp3Prefetch(packPath);
        }
        catch (Exception ex)
        {
            _failed = true;
            Lines.Add("FAIL  exception: " + ex);
        }

        Lines.Add(_failed ? "RESULT: FAILED" : "RESULT: ALL PASSED");
        try { File.WriteAllLines(reportPath, Lines, new UTF8Encoding(false)); } catch { }
        return _failed ? 1 : 0;
    }

    private static void TestRoundTrip(string packPath)
    {
        string original = File.ReadAllText(packPath, Encoding.UTF8).Replace("\r\n", "\n");
        var doc = PackDocument.Load(packPath);
        Check(doc.Tracks.Count > 0, "pack loads", $"{doc.Tracks.Count} tracks, id={doc.Id}, version={doc.Version}");

        string reserialized = doc.ToJson().Replace("\r\n", "\n");
        bool identical = original == reserialized;
        Check(identical, "ToJson reproduces the repository pack.json byte-for-byte (UTF-8, LF)");
        if (!identical)
        {
            string a = original, b = reserialized;
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            Lines.Add($"      first difference at char {i}: orig='{Snippet(a, i)}' new='{Snippet(b, i)}'");
        }

        string tmpDir = Path.Combine(Path.GetTempPath(), "packtool_selftest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        try
        {
            string tmpPack = Path.Combine(tmpDir, "pack.json");
            doc.Save(tmpPack);
            var reloaded = PackDocument.Load(tmpPack);
            Check(reloaded.Tracks.Count == doc.Tracks.Count, "saved pack reloads with the same track count");
            var end = reloaded.Tracks.Find(t => t.Event == "BGM_Boss_A11_End");
            if (end != null)
            {
                Check(Math.Abs(end.Start - 160.02f) < 1e-4f && end.Loop == "once" && Math.Abs(end.GainDb + 6f) < 1e-4f,
                    "BGM_Boss_A11_End keeps start=160.02, loop=once, gainDb=-6.0",
                    string.Format(System.Globalization.CultureInfo.InvariantCulture, "start={0}, loop={1}, gain={2}", end.Start, end.Loop, end.GainDb));
            }
            else
            {
                Check(false, "BGM_Boss_A11_End entry present");
            }

            var credits = reloaded.Tracks.Find(t => t.Event == BossRegistry.EndCredit);
            if (credits != null)
            {
                Check(credits.Loop == "whole" && credits.Instrumental == "audio/credits_ninesols.mp3" &&
                      credits.Title == "The War Still Rages Within" && Math.Abs(credits.GainDb + 5f) < 1e-4f,
                    "BGM_EndCredit_NineSols entry present (loop=whole, credits_ninesols.mp3, gainDb=-5.0)",
                    string.Format(System.Globalization.CultureInfo.InvariantCulture, "title={0}, file={1}, loop={2}, gain={3}", credits.Title, credits.Instrumental, credits.Loop, credits.GainDb));
            }
            else
            {
                Check(false, "BGM_EndCredit_NineSols entry present");
            }

            var spear = reloaded.Tracks.Find(t => t.Event == "BGM_A2_S5_SpearHorse");
            Check(spear != null && spear.Loop == "region" && Math.Abs(spear.GainDb + 9f) < 1e-4f &&
                  Math.Abs(spear.LoopStart - 63.63f) < 1e-3f && Math.Abs(spear.LoopEnd - 120.72f) < 1e-3f,
                "BGM_A2_S5_SpearHorse tuned region/gain preserved",
                spear != null ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "loop={0}, {1}..{2}, gain={3}", spear.Loop, spear.LoopStart, spear.LoopEnd, spear.GainDb) : "missing");

            Check(BossRegistry.IsKnown(BossRegistry.EndCredit), "BossRegistry knows BGM_EndCredit_NineSols");
            Check(PackDocument.FormatFloat(0f) == "0.0" && PackDocument.FormatFloat(-5f) == "-5.0" &&
                  PackDocument.FormatFloat(160.04f) == "160.04" && PackDocument.FormatFloat(12.3456f) == "12.346",
                "float formatting", $"{PackDocument.FormatFloat(0f)}, {PackDocument.FormatFloat(-5f)}, {PackDocument.FormatFloat(160.04f)}, {PackDocument.FormatFloat(12.3456f)}");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    private static void TestLocalization()
    {
        var errors = Loc.ValidateTables();
        Check(errors.Count == 0, "localization tables: ru/en/zh-TW complete with matching format placeholders",
            errors.Count == 0 ? $"{typeof(Strings).GetProperties().Length} strings x 3 languages" : string.Join("; ", errors));

        // System language detection: Russian -> ru, Chinese (any region) -> Traditional Chinese, others -> English fallback.
        Check(Loc.DetectFromCulture(new CultureInfo("ru-RU")) == UiLanguage.Ru, "detect ru-RU -> Ru");
        Check(Loc.DetectFromCulture(new CultureInfo("zh-TW")) == UiLanguage.ZhTw, "detect zh-TW -> ZhTw");
        Check(Loc.DetectFromCulture(new CultureInfo("zh-CN")) == UiLanguage.ZhTw, "detect zh-CN -> ZhTw (only Chinese we ship)");
        Check(Loc.DetectFromCulture(new CultureInfo("de-DE")) == null, "detect de-DE -> no match (falls back to English)");
        Check(Loc.DetectFromCulture(new CultureInfo("en-US")) == null, "detect en-US -> no match (falls back to English)");

        // Settings code round-trip.
        bool codesOk = true;
        foreach (UiLanguage lang in new[] { UiLanguage.Ru, UiLanguage.En, UiLanguage.ZhTw })
            if (!Loc.TryParseCode(Loc.Code(lang), out UiLanguage back) || back != lang) codesOk = false;
        if (Loc.TryParseCode("xx", out _)) codesOk = false;
        Check(codesOk, "language codes round-trip (ru / en / zh-TW)");

        // Table switching.
        var original = Loc.Current;
        try
        {
            Loc.SetLanguage(UiLanguage.Ru); string ru = Loc.S.OpenFolder;
            Loc.SetLanguage(UiLanguage.En); string en = Loc.S.OpenFolder;
            Loc.SetLanguage(UiLanguage.ZhTw); string zh = Loc.S.OpenFolder;
            Check(ru == Strings.Ru.OpenFolder && en == Strings.En.OpenFolder && zh == Strings.ZhTw.OpenFolder && ru != en && en != zh,
                "SetLanguage switches strings", $"{ru} | {en} | {zh}");
        }
        finally
        {
            Loc.SetLanguage(original);
        }
    }

    private static string Snippet(string s, int idx)
    {
        int start = Math.Max(0, idx - 25);
        int len = Math.Min(50, s.Length - start);
        return s.Substring(start, len).Replace("\n", "\\n");
    }

    private static void TestAudioStack()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), "packtool_selftest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        string wav = Path.Combine(tmpDir, "tone.wav");
        try
        {
            WriteToneWav(wav, seconds: 8.0, sampleRate: 44100, channels: 2, freq: 440.0, amplitude: 0.25);

            // Waveform overview.
            float[] peaks = Waveform.Compute(wav, CancellationToken.None);
            Check(peaks != null && peaks.Length > 0, "waveform overview computed", peaks != null ? $"{peaks.Length} buckets" : "null");
            if (peaks != null && peaks.Length > 0)
            {
                float max = 0f;
                foreach (var p in peaks) if (p > max) max = p;
                Check(Math.Abs(max - 1f) < 0.01f, "waveform peaks normalised to 1.0", max.ToString("0.000"));
            }

            // Seek bar zoom state machine (no window handle needed).
            using (var bar = new SeekBar { Duration = 100.0 })
            {
                bar.Position = 40.0;
                bar.ZoomBy(4.0);
                bool zoomedIn = Math.Abs(bar.Zoom - 4.0) < 1e-6 && bar.IsZoomed;
                bar.ZoomBy(1000.0);
                bool clampedMax = Math.Abs(bar.Zoom - SeekBar.MaxZoom) < 1e-6;
                bar.FitAll();
                bool fit = Math.Abs(bar.Zoom - 1.0) < 1e-6 && !bar.IsZoomed;
                bar.ZoomBy(0.5);
                bool clampedMin = Math.Abs(bar.Zoom - 1.0) < 1e-6;
                Check(zoomedIn && clampedMax && fit && clampedMin, "seek bar zoom clamps to [1, MaxZoom] and resets on FitAll",
                    $"zoom={bar.Zoom}");
            }

            // LUFS helper: 440 Hz sine, amplitude 0.25, stereo -> 2 * 10*log10(0.25^2/2) - 0.691 = -12.73 LUFS
            // before K-weighting; K-weighting at 440 Hz adds only a few tenths of a dB.
            var audio = PcmDecoder.Decode(wav);
            var lufs = Loudness.Analyze(audio);
            Check(lufs.IntegratedLufs > -13.8 && lufs.IntegratedLufs < -11.8, "LUFS helper gives a plausible value", lufs.IntegratedLufs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " LUFS");
            Check(Math.Abs(lufs.PeakDbfs - (-12.04)) < 0.2, "peak dBFS", lufs.PeakDbfs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));

            using var player = new PreviewPlayer();

            // Region loop [1..2] starting at 1.6 s and keeping playing after the wrap.
            bool started = player.Start(wav, MusicMixProvider.LoopRegion, 1.0f, 2.0f, -5f, 0f, 0f, 1.6f, out string err);
            if (!started)
            {
                Note("audio output unavailable, PreviewPlayer playback checks skipped: " + err);
                return;
            }
            Thread.Sleep(1600);
            float pos = player.PositionSeconds;
            Check(player.Active && !player.IsFinished, "region: still playing after wrap", $"pos={pos:0.000} s, active={player.Active}, finished={player.IsFinished}");
            Check(pos >= 0.90f && pos <= 2.05f, "region: position wrapped inside [loopStart, loopEnd]", $"{pos:0.000} s");

            // Live gain + seek while playing.
            player.SetGainDb(-6f);
            player.Seek(1.5f);
            Thread.Sleep(250);
            float pos2 = player.PositionSeconds;
            Check(player.Active && pos2 >= 1.35f && pos2 <= 2.05f, "seek while playing", $"{pos2:0.000} s");

            // Pause / resume.
            player.Pause();
            Thread.Sleep(200);
            float pausedPos = player.PositionSeconds;
            Thread.Sleep(300);
            float pausedPos2 = player.PositionSeconds;
            Check(player.IsPaused && Math.Abs(pausedPos2 - pausedPos) < 0.05f, "pause freezes the position", $"{pausedPos:0.000} -> {pausedPos2:0.000}");
            player.Resume();
            Thread.Sleep(150);
            Check(player.Active && !player.IsPaused, "resume keeps playing");

            // Whole-segment loop [1..2] via start/end.
            started = player.Start(wav, MusicMixProvider.LoopWhole, 0f, 0f, 0f, 1.0f, 2.0f, 1.7f, out err);
            Check(started, "whole segment start", err ?? "ok");
            Thread.Sleep(1300);
            float pos3 = player.PositionSeconds;
            Check(player.Active && !player.IsFinished && pos3 >= 0.90f && pos3 <= 2.05f, "whole segment wraps inside [start, end]", $"{pos3:0.000} s");

            // Once mode with end: finishes on its own.
            started = player.Start(wav, MusicMixProvider.LoopOnce, 0f, 0f, 0f, 0f, 1.5f, 1.0f, out err);
            Check(started, "once start", err ?? "ok");
            Thread.Sleep(1100);
            Check(player.IsFinished, "once: finishes at end", $"finished={player.IsFinished}, pos={player.PositionSeconds:0.000} s");

            player.Stop();
            Check(!player.Active, "stop releases the output");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    /// <summary>Synthetic layer for the PrefetchLayer test: sample(frame, ch) = (frame % 10007) + ch * 0.25.</summary>
    private sealed class RampLayer : IAudioLayer
    {
        private readonly long _frames;
        private readonly int _channels;
        private readonly int _sampleRate;
        private long _pos;
        public volatile bool Disposed;
        public int Seeks;

        public RampLayer(long frames, int channels, int sampleRate)
        {
            _frames = frames;
            _channels = channels;
            _sampleRate = sampleRate;
        }

        public int SampleRate => _sampleRate;
        public int Channels => _channels;
        public long Frames => _frames;
        public long Position => _pos;

        public static float Expected(long frame, int ch) => (frame % 10007) + ch * 0.25f;

        public int Read(float[] dest, int frames)
        {
            if (Disposed || frames <= 0 || _pos >= _frames) return 0;
            int n = (int)Math.Min(frames, Math.Min(_frames - _pos, dest.Length / _channels));
            for (int i = 0; i < n; i++)
                for (int c = 0; c < _channels; c++)
                    dest[i * _channels + c] = Expected(_pos + i, c);
            _pos += n;
            return n;
        }

        public void Seek(long frame)
        {
            Seeks++;
            if (frame < 0) frame = 0;
            if (frame > _frames) frame = _frames;
            _pos = frame;
        }

        public void Dispose() => Disposed = true;
    }

    private static void TestPrefetchLayer()
    {
        const int sampleRate = 44100;
        const int channels = 2;
        const long frames = 300000; // > 3 s buffer (132300 frames), so the ring buffer wraps several times
        var inner = new RampLayer(frames, channels, sampleRate);
        var layer = new PrefetchLayer(inner);
        bool seqOk = true;
        long got = 0;
        var buf = new float[4096 * channels];
        int guard = 0;
        while (guard++ < 10000)
        {
            int n = layer.Read(buf, 4096);
            if (n <= 0) break;
            for (int i = 0; i < n && seqOk; i++)
                for (int c = 0; c < channels; c++)
                    if (buf[i * channels + c] != RampLayer.Expected(got + i, c)) { seqOk = false; break; }
            got += n;
        }
        Check(seqOk && got == frames, "prefetch: sequential read across ring-buffer wrap", $"frames={got}/{frames}");
        Check(layer.Read(buf, 4096) == 0, "prefetch: returns 0 at end of stream");

        // Seek backwards and forwards while playing; decoded data must restart at the new position.
        bool seekOk = true;
        long[] seekTargets = { 220500, 1000, 295000, 70000 };
        foreach (long target in seekTargets)
        {
            layer.Seek(target);
            int want = (int)Math.Min(4096, frames - target);
            int n = 0;
            int spins = 0;
            while (n < want && spins++ < 1000)
            {
                int r = layer.Read(buf, want - n);
                if (r <= 0) break;
                for (int i = 0; i < r; i++)
                    for (int c = 0; c < channels; c++)
                        if (buf[i * channels + c] != RampLayer.Expected(target + n + i, c)) seekOk = false;
                n += r;
            }
            if (n != want) seekOk = false;
        }
        if (inner.Seeks < seekTargets.Length) seekOk = false;
        Check(seekOk, "prefetch: seek backwards/forwards resumes at the exact frame", $"inner seeks={inner.Seeks}");

        // Seek to the same position repeatedly (like a loop region wrap) and read each time.
        bool loopOk = true;
        for (int k = 0; k < 5; k++)
        {
            layer.Seek(12345);
            int n = 0;
            while (n < 2048)
            {
                int r = layer.Read(buf, 2048 - n);
                if (r <= 0) break;
                for (int i = 0; i < r; i++)
                    if (buf[i * channels] != RampLayer.Expected(12345 + n + i, 0)) loopOk = false;
                n += r;
            }
            if (n != 2048) loopOk = false;
        }
        Check(loopOk, "prefetch: repeated seek to the loop point decodes from there every time");

        layer.Dispose();
        Check(inner.Disposed, "prefetch: dispose stops the producer thread and disposes the inner layer");
    }

    private static float CompareSeq(IAudioLayer layer, DecodedAudio reference, long startFrame, int frames)
    {
        int ch = layer.Channels;
        var tmp = new float[8192 * ch];
        long done = 0;
        float maxDiff = 0f;
        int guard = 0;
        while (done < frames && guard++ < 100000)
        {
            int want = (int)Math.Min(8192, frames - done);
            int r = layer.Read(tmp, want);
            if (r <= 0) return 1f; // unexpected end of stream
            long refBase = (startFrame + done) * ch;
            for (int i = 0; i < r * ch; i++)
            {
                long ri = refBase + i;
                if (ri >= reference.Samples.Length) return 1f;
                float d = Math.Abs(tmp[i] - reference.Samples[ri]);
                if (d > maxDiff) maxDiff = d;
            }
            done += r;
        }
        return done == frames ? maxDiff : 1f;
    }

    /// <summary>
    /// Real-file check of the streaming path used by the game: the first audio file referenced by
    /// the tested pack (or an ExamplePack audio file next to the pack) is opened as MP3 stream +
    /// PrefetchLayer and compared sample-for-sample with the full decode.
    /// </summary>
    private static void TestMp3Prefetch(string packPath)
    {
        string packDir = Path.GetDirectoryName(Path.GetFullPath(packPath)) ?? "";
        string mp3 = FindSampleMp3(packDir);
        if (mp3 == null)
        {
            Note("no sample mp3 found next to the pack / in ExamplePack\\audio, MP3 prefetch check skipped");
            return;
        }
        string mp3Name = Path.GetFileName(mp3);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var stream = AudioSourceFactory.Open(mp3, out string info, out string err, streaming: true);
        Check(stream != null, $"mp3 prefetch: opens {mp3Name} as a prefetch stream", stream != null ? info : (err ?? "null"));
        if (stream == null) return;
        try
        {
            var reference = PcmDecoder.Decode(mp3);
            int ch = stream.Channels;
            bool fmtOk = stream.SampleRate == reference.SampleRate && ch == reference.Channels;
            Check(fmtOk && info != null && info.Contains("prefetch"), "mp3 prefetch: format matches the full decode",
                $"{stream.SampleRate} Hz, {ch} ch, {stream.Frames} frames; {info}");

            // Sequential read of the first 2 s must equal the full decode sample-for-sample.
            int n = (int)Math.Min((long)(stream.SampleRate * 2), reference.Frames);
            float d1 = CompareSeq(stream, reference, 0, n);
            Check(d1 <= 1e-4f, "mp3 prefetch: first 2 s match the full decode", $"max diff {d1:E1}");

            // Jump far ahead (beyond the 3 s prefetch buffer) and compare 0.5 s.
            long target = Math.Min(reference.Frames - stream.SampleRate / 2, (long)(stream.SampleRate * 60.0));
            if (target < 0) target = 0;
            stream.Seek(target);
            float d2 = CompareSeq(stream, reference, target, stream.SampleRate / 2);
            Check(d2 <= 1e-4f, "mp3 prefetch: seek to 60 s matches the full decode", $"max diff {d2:E1}, target frame {target}");

            // Jump back near the start (like a loop wrap) and compare again.
            stream.Seek(12345);
            float d3 = CompareSeq(stream, reference, 12345, 20000);
            Check(d3 <= 1e-4f, "mp3 prefetch: seek back and wrap-around read match the full decode", $"max diff {d3:E1}");
        }
        finally
        {
            stream.Dispose();
        }
        sw.Stop();
        Note($"mp3 prefetch check took {sw.ElapsedMilliseconds} ms");
    }

    /// <summary>First MP3 audio file referenced by pack.json, else a nearby ExamplePack audio file.</summary>
    private static string FindSampleMp3(string packDir)
    {
        try
        {
            var doc = PackDocument.Load(Path.Combine(packDir, "pack.json"));
            foreach (var t in doc.Tracks)
            {
                if (string.IsNullOrWhiteSpace(t.Instrumental)) continue;
                string candidate = Path.GetFullPath(Path.Combine(packDir, t.Instrumental.Replace('/', Path.DirectorySeparatorChar)));
                if (File.Exists(candidate)) return candidate;
            }
        }
        catch { }

        string[] dirs =
        {
            Path.Combine(packDir, "audio"),
            Path.GetFullPath(Path.Combine(packDir, "..", "ExamplePack", "audio")),
            Path.GetFullPath(Path.Combine(packDir, "..", "..", "packs", "example_pack", "audio")),
        };
        foreach (string dir in dirs)
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                string[] files = Directory.GetFiles(dir, "*.mp3");
                if (files.Length > 0)
                {
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    return files[0];
                }
            }
            catch { }
        }
        return null;
    }

    private static void WriteToneWav(string path, double seconds, int sampleRate, int channels, double freq, double amplitude)
    {
        int frames = (int)Math.Round(seconds * sampleRate);
        int dataBytes = frames * channels * 2;
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)channels);
        bw.Write(sampleRate);
        bw.Write(sampleRate * channels * 2);
        bw.Write((short)(channels * 2));
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        for (int f = 0; f < frames; f++)
        {
            double v = amplitude * Math.Sin(2.0 * Math.PI * freq * f / sampleRate);
            short s = (short)Math.Round(v * 32767.0);
            for (int c = 0; c < channels; c++) bw.Write(s);
        }
    }
}
