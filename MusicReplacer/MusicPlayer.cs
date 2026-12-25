using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BepInEx.Logging;
using NAudio.Wave;
using UnityEngine;

namespace NineSolsMusicReplacer;

/// <summary>
/// Own audio engine. Output goes directly to Windows audio via NAudio's WaveOutEvent (winmm),
/// independent from Unity's audio system (Nine Sols uses Wwise; Unity AudioClip creation returns
/// a clip with zero channels in this game). Two sample-synced layers: main (full mix or
/// instrumental) + optional vocal layer. Audio is streamed on demand (MP3 via native ACM /
/// NLayer) so playback starts right away without waiting for a full-track decode.
/// Opening the file, building the mixer and opening the output device all happen on a worker
/// thread: the Unity main thread only swaps references, so starting music cannot hitch a frame.
/// Handles fade in/out, pause-menu ducking, whole/region/once looping.
/// </summary>
public sealed class MusicPlayer : MonoBehaviour
{
    public static MusicPlayer Instance { get; private set; }

    /// <summary>Ducking transition, matching the game's GamePlay bus volume move (1000 ms linear).</summary>
    private const float PauseDuckSeconds = 1.0f;

    /// <summary>
    /// Time to keep the winmm output alive after the mixer has finished. WaveOutEvent queues
    /// 200 ms of audio ahead of the speaker; stopping it immediately discards that tail and
    /// makes the fade-out sound cut off at ~30% volume. 350 ms lets every queued buffer play.
    /// </summary>
    private const float OutputDrainSeconds = 0.35f;

    private ManualLogSource _log;

    private TrackDef _track;
    private string _currentEvent;
    private bool _active;        // we own the current event (loading, playing or fading out)
    private bool _started;       // output device was actually started
    private bool _stopping;      // fading out
    private bool _paused;        // device paused via Pause()
    private bool _pauseDucked;   // game pause menu is open -> duck music like the GamePlay bus
    private int _token;
    private CancellationTokenSource _loadCts;

    private MusicMixProvider _synth;
    private WaveOutEvent _output;

    private float _gameVolume = 1f;
    private float _drainUntil = -1f;

    // Some modded bosses re-post the same BGM event every frame: keep the "already playing" log
    // line from flooding the log (at most one line per 2 s, with a call count).
    private uint _alreadyPlayingLastLog;
    private int _alreadyPlayingCount;
    private bool _alreadyPlayingLogged;

    public string CurrentEvent => _active ? _currentEvent : null;
    public bool IsActive => _active;

    internal static MusicPlayer Create(ManualLogSource log)
    {
        if (Instance != null) return Instance;
        var go = new GameObject("NineSolsMusicReplacer_Player");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        Instance = go.AddComponent<MusicPlayer>();
        Instance._log = log;
        return Instance;
    }

    /// <summary>Called when the game starts a mapped BGM event. Returns true if we take over.</summary>
    public bool PlayEvent(string eventName, TrackDef track)
    {
        if (!ModConfig.Enabled.Value) return false;
        if (track == null) return false;

        if (_active && !_stopping && _currentEvent == eventName)
        {
            _alreadyPlayingCount++;
            uint now = unchecked((uint)Environment.TickCount);
            if (!_alreadyPlayingLogged || unchecked(now - _alreadyPlayingLastLog) >= 2000)
            {
                string extra = _alreadyPlayingLogged && _alreadyPlayingCount > 1
                    ? $" ({_alreadyPlayingCount} calls since last message)" : "";
                _log.LogInfo($"[MGR] '{eventName}' is already playing, not restarting{extra}");
                _alreadyPlayingLogged = true;
                _alreadyPlayingLastLog = now;
                _alreadyPlayingCount = 0;
            }
            return true;
        }
        _alreadyPlayingLogged = false;
        _alreadyPlayingCount = 0;

        // Switching from another track (or from a fade-out): stop the previous one right away.
        CancelLoadAndCleanup();

        _track = track;
        _currentEvent = eventName;
        _active = true;
        _started = false;
        _stopping = false;
        _paused = false;

        _log.LogInfo($"[MGR] Playing replacement for '{eventName}': {track.Title} ({Path.GetFileName(track.InstrumentalPath)}" +
                     (track.HasVocals ? " + vocal layer)" : ")"));
        _token++;
        var requestSw = Stopwatch.StartNew();
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        StartCoroutine(LoadAndStart(track, _token, cts, requestSw));
        return true;
    }

    /// <summary>Fade out and stop the current replacement track.</summary>
    public void Stop(float fadeSeconds, string reason = null)
    {
        if (!_active) return;

        if (!_started)
        {
            // Nothing audible yet (still starting): drop it immediately. The worker sees the
            // cancellation before starting the device, and the coroutine disposes any result.
            CancelLoadAndCleanup();
            _active = false;
            _log.LogInfo($"[MGR] Cancelled '{_currentEvent}' while loading ({reason ?? "no reason"})");
            ClearCurrent();
            return;
        }

        if (_stopping) return;
        _stopping = true;
        float fade = fadeSeconds > 0f ? Mathf.Min(fadeSeconds, 5f) : 0.25f;
        _synth?.BeginFadeOut(fade);
        _log.LogInfo($"[MGR] Stopping '{_currentEvent}' ({reason ?? "no reason"}, fade {fade:F2}s)");
    }

    /// <summary>Full device pause (not used by the pause menu; kept for the dead PauseAllSound path).</summary>
    public void Pause()
    {
        if (!_active || _paused || !_started) return;
        try
        {
            _output?.Pause();
            _paused = true;
            _log.LogInfo($"[MGR] Paused ({_currentEvent} at {_synth?.PositionSeconds ?? 0f:F2}s)");
        }
        catch (Exception e)
        {
            _log.LogWarning($"[MGR] Pause failed: {e.Message}");
        }
    }

    public void Resume()
    {
        if (!_active || !_paused) return;
        _paused = false;
        if (_started && !_stopping)
        {
            try { _output?.Play(); }
            catch (Exception e) { _log.LogWarning($"[MGR] Resume failed: {e.Message}"); }
        }
        _log.LogInfo($"[MGR] Resumed ({_currentEvent})");
    }

    /// <summary>
    /// Game pause menu opened/closed. Mirrors what the game's own MenuPauseSFX/MenuResumeSFX do to
    /// the GamePlay bus: duck by 10 dB over 1 s (BGM bus itself keeps playing) and restore on resume.
    /// The actual level is applied in Update, which also picks up live config changes.
    /// </summary>
    public void OnPauseMenu(bool shown)
    {
        if (_pauseDucked == shown) return;
        _pauseDucked = shown;
        if (!ModConfig.PauseWithGame.Value)
        {
            _log.LogInfo($"[MGR] Pause menu {(shown ? "opened" : "closed")} (Pause With Game = false, music volume unchanged)");
            return;
        }
        _log.LogInfo($"[MGR] Pause menu {(shown ? "opened -> ducking music -10 dB" : "closed -> restoring music")} over {PauseDuckSeconds:F2}s");
    }

    /// <summary>Immediate stop, used on scene unload / plugin destroy.</summary>
    public void StopImmediate(string reason)
    {
        if (!_active && !_started) return;
        _log.LogInfo($"[MGR] StopImmediate ({reason}, pos {_synth?.PositionSeconds ?? 0f:F2}s)");
        CancelLoadAndCleanup();
        _active = false;
        ClearCurrent();
    }

    public void SetGameVolume(float v) => _gameVolume = Mathf.Clamp01(v);

    // ---------------------------------------------------------------- internals

    private void ClearCurrent()
    {
        _currentEvent = null;
        _track = null;
        _stopping = false;
        _paused = false;
        _pauseDucked = false;
        _alreadyPlayingLogged = false;
        _alreadyPlayingCount = 0;
    }

    private void CancelLoadAndCleanup()
    {
        _token++;
        var cts = _loadCts;
        _loadCts = null;
        if (cts != null)
        {
            try { cts.Cancel(); } catch { }
            try { cts.Dispose(); } catch { }
        }
        CleanupOutput();
    }

    private void CleanupOutput()
    {
        var output = _output;
        var synth = _synth;
        _output = null;
        _synth = null;
        _started = false;
        _paused = false;
        _drainUntil = -1f;
        if (output != null)
        {
            try { output.Stop(); } catch { }
            try { output.Dispose(); } catch { }
        }
        // Dispose the provider (and with it the layers) only after the output device is released.
        if (synth != null)
        {
            try { synth.Dispose(); } catch { }
        }
    }

    private sealed class StartResult
    {
        public MusicMixProvider Synth;
        public WaveOutEvent Output;
        public bool Success;
        public bool Cancelled;
        public string Error;
        public List<string> Info;
        public List<string> Warnings;
        public string StartedLine;

        public void DisposeOutput()
        {
            var output = Output;
            var synth = Synth;
            Output = null;
            Synth = null;
            if (output != null)
            {
                try { output.Stop(); } catch { }
                try { output.Dispose(); } catch { }
            }
            if (synth != null)
            {
                try { synth.Dispose(); } catch { }
            }
        }
    }

    private IEnumerator LoadAndStart(TrackDef track, int token, CancellationTokenSource cts, Stopwatch requestSw)
    {
        float gain = ComputeGain(track);
        float fadeIn = ModConfig.FadeInSeconds.Value;
        bool vocalEnabled = ModConfig.VocalLayer.Value;
        bool streaming = ModConfig.Streaming.Value;
        bool initialDuck = _pauseDucked && ModConfig.PauseWithGame.Value;
        var ct = cts.Token;

        Task<StartResult> task;
        try
        {
            // LongRunning: dedicated thread, not the thread pool (which can be starved while the
            // game loads the boss scene). Everything expensive (file open, device open) runs here.
            task = Task.Factory.StartNew(() => StartWorker(track, gain, fadeIn, vocalEnabled, streaming, initialDuck, ct),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        catch (Exception e)
        {
            _log.LogError($"[MGR] Could not start worker for '{track.Event}': {e.GetType().Name}: {e.Message}");
            CleanupOutput();
            _active = false;
            ClearCurrent();
            yield break;
        }
        while (!task.IsCompleted) yield return null;

        if (task.IsFaulted)
        {
            var err = task.Exception?.GetBaseException();
            if (token == _token)
            {
                _log.LogError($"[MGR] Could not start '{track.Event}': {err?.GetType().Name}: {err?.Message}; staying silent for this fight");
                CleanupOutput();
                _active = false;
                ClearCurrent();
            }
            yield break;
        }

        var res = task.Result;
        if (token != _token)
        {
            // Superseded or cancelled while the worker was running: release whatever it opened.
            res.DisposeOutput();
            yield break;
        }

        if (res.Warnings != null)
        {
            foreach (var w in res.Warnings) _log.LogWarning(w);
        }
        if (!res.Success)
        {
            if (!res.Cancelled)
            {
                _log.LogError($"[MGR] Could not start '{track.Event}': {res.Error}; staying silent for this fight");
                CleanupOutput();
                _active = false;
                ClearCurrent();
            }
            yield break;
        }

        if (res.Info != null)
        {
            foreach (var line in res.Info) _log.LogInfo(line);
        }

        CleanupOutput(); // drops the previous track's output, if any
        _synth = res.Synth;
        _output = res.Output;
        _started = true;
        _stopping = false;
        if (ReferenceEquals(_loadCts, cts)) _loadCts = null;
        cts.Dispose();
        _log.LogInfo(res.StartedLine + $" (ready {requestSw.ElapsedMilliseconds} ms)");
    }

    /// <summary>
    /// Background part of starting a track: opens the audio layer(s), builds the mixer and opens /
    /// starts the winmm output device. Runs on a dedicated worker thread, never on the Unity thread.
    /// </summary>
    private StartResult StartWorker(TrackDef track, float gain, float fadeInSeconds, bool vocalEnabled, bool streaming, bool initialDuck, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var res = new StartResult { Info = new List<string>(), Warnings = new List<string>() };
        IAudioLayer instLayer = null;
        OpenedVocal voxRes = null;
        MusicMixProvider synth = null;
        WaveOutEvent output = null;

        try
        {
            var swOpen = Stopwatch.StartNew();
            instLayer = AudioSourceFactory.Open(track.InstrumentalPath, out var instInfo, out var instError, streaming);
            swOpen.Stop();
            if (instLayer == null)
            {
                res.Error = $"could not open '{track.InstrumentalPath}' ({instError ?? "unknown error"})";
                return res;
            }
            if (ct.IsCancellationRequested)
            {
                instLayer.Dispose();
                res.Cancelled = true;
                return res;
            }

            int instSampleRate = instLayer.SampleRate;
            int instChannels = instLayer.Channels;
            float instLength = instSampleRate > 0 ? instLayer.Frames / (float)instSampleRate : 0f;
            res.Info.Add($"[MGR] Opened instrumental {Path.GetFileName(track.InstrumentalPath)}: {instLength:F1}s, {instSampleRate} Hz, {instChannels} ch [{instInfo}] ({swOpen.ElapsedMilliseconds} ms)");

            if (track.HasVocals)
            {
                voxRes = AudioSourceFactory.OpenVocal(track.VocalsPath, instSampleRate, streaming);
                if (voxRes != null && voxRes.Ok)
                {
                    res.Info.Add($"[MGR] Opened vocals {Path.GetFileName(track.VocalsPath)}: {voxRes.LengthSeconds:F1}s, {voxRes.Info} ({voxRes.ElapsedMs} ms)");
                }
                else
                {
                    res.Warnings.Add($"[MGR] Vocal layer '{Path.GetFileName(track.VocalsPath)}' could not be loaded ({voxRes?.Error ?? "unknown error"}); continuing without it");
                    voxRes = null;
                }
                if (ct.IsCancellationRequested)
                {
                    instLayer.Dispose();
                    voxRes?.Dispose();
                    res.Cancelled = true;
                    return res;
                }
            }

            // Optional playback segment start..end (0 = file boundary). "end" is ignored
            // for region loops: playback is governed by loopStart..loopEnd only.
            float start = Math.Max(0f, track.Start);
            bool regionRequested = track.Loop == "region";
            float end = regionRequested ? instLength : (track.End > 0f ? track.End : instLength);
            if (regionRequested)
            {
                if (start >= instLength)
                {
                    res.Warnings.Add($"[MGR] '{track.Event}': segment start {track.Start:F2}s is past the {instLength:F2}s file end; starting from 0");
                    start = 0f;
                }
            }
            else
            {
                if (track.End > 0f && track.End > instLength)
                {
                    res.Warnings.Add($"[MGR] '{track.Event}': segment end {track.End:F2}s is past the {instLength:F2}s file end; clamped");
                    end = instLength;
                }
                if (track.Start > 0f || track.End > 0f)
                {
                    if (start >= instLength || end <= start)
                    {
                        res.Warnings.Add($"[MGR] '{track.Event}': invalid segment [{track.Start:F2}, {(track.End > 0f ? track.End.ToString("F2") : "end")}] for {instLength:F2}s track; playing the whole track");
                        start = 0f;
                        end = instLength;
                    }
                }
            }
            bool hasSegment = start > 0f || end < instLength - 0.0005f;
            string segmentLog = hasSegment ? $" segment=[{start:F2},{end:F2}]" : "";

            int loopMode = MusicMixProvider.LoopWhole;
            string loopLog = " loop=whole";
            if (track.Loop == "once")
            {
                loopMode = MusicMixProvider.LoopOnce;
                loopLog = " loop=once";
            }
            else if (regionRequested)
            {
                if (track.LoopEnd > track.LoopStart && track.LoopStart >= 0f && track.LoopEnd <= instLength && start < track.LoopEnd)
                {
                    loopMode = MusicMixProvider.LoopRegion;
                    loopLog = $" loop=[{track.LoopStart:F2},{track.LoopEnd:F2}]";
                }
                else
                {
                    res.Warnings.Add($"[MGR] '{track.Event}': invalid loop region [{track.LoopStart:F2}, {track.LoopEnd:F2}] for {instLength:F2}s track" +
                                     (hasSegment ? $"; playing segment from {start:F2}s to the end" : "; looping whole track"));
                }
            }

            synth = new MusicMixProvider(instLayer, voxRes?.Stream, voxRes?.Decoded, loopMode, track.LoopStart, track.LoopEnd, gain, fadeInSeconds, start, end);
            synth.SetVoxImmediate(synth.HasVocals && vocalEnabled ? 1f : 0f);
            if (initialDuck) synth.SetDuckImmediate(MusicMixProvider.PauseDuckLevel);

            if (ct.IsCancellationRequested)
            {
                synth.Dispose(); // also disposes the layers
                res.Cancelled = true;
                return res;
            }

            var swInit = Stopwatch.StartNew();
            output = new WaveOutEvent { DesiredLatency = 200, NumberOfBuffers = 4 };
            output.Init(synth);
            swInit.Stop();
            var swPlay = Stopwatch.StartNew();
            output.Play();
            swPlay.Stop();

            if (ct.IsCancellationRequested)
            {
                output.Dispose();
                synth.Dispose();
                res.Cancelled = true;
                return res;
            }

            sw.Stop();
            res.Synth = synth;
            res.Output = output;
            res.Success = true;
            res.StartedLine = $"[MGR] Started '{track.Title}' inst={instLength:F1}s ({instSampleRate} Hz, {instChannels} ch)" +
                              (synth.HasVocals ? $" vox={voxRes.LengthSeconds:F1}s ({voxRes.SampleRate} Hz, {voxRes.Channels} ch)" : "") +
                              segmentLog +
                              loopLog +
                              (initialDuck ? " ducked" : "") +
                              $" (output init {swInit.ElapsedMilliseconds} ms, play {swPlay.ElapsedMilliseconds} ms, worker {sw.ElapsedMilliseconds} ms)";
            return res;
        }
        catch (Exception e)
        {
            try { output?.Dispose(); } catch { }
            if (synth != null)
            {
                try { synth.Dispose(); } catch { }
            }
            else
            {
                try { instLayer?.Dispose(); } catch { }
                try { voxRes?.Dispose(); } catch { }
            }
            res.Synth = null;
            res.Output = null;
            res.Success = false;
            res.Error = $"{e.GetType().Name}: {e.Message}";
            return res;
        }
    }

    private float ComputeGain(TrackDef track)
    {
        float baseVol = ModConfig.Volume.Value * (track?.GainLinear ?? 1f);
        if (ModConfig.FollowGameVolume.Value) baseVol *= _gameVolume;
        return Mathf.Clamp01(baseVol);
    }

    private void Update()
    {
        // Let the queued winmm buffers finish playing before releasing the output.
        if (_drainUntil >= 0f)
        {
            if (Time.unscaledTime >= _drainUntil)
            {
                CleanupOutput();
            }
            return;
        }

        if (!_active) return;

        if (!ModConfig.Enabled.Value)
        {
            Stop(0.15f, "replacement disabled in config");
        }

        if (!_started) return;

        var synth = _synth;
        var output = _output;
        if (synth == null || output == null) return;

        // These control calls are lock-free: Update never waits for the audio thread.
        synth.SetBaseGain(ComputeGain(_track));

        // vocal layer mix: live toggle from config
        float voxTarget = _track != null && _track.HasVocals && ModConfig.VocalLayer.Value ? 1f : 0f;
        synth.SetVoxTarget(voxTarget, 0.25f);

        // pause-menu ducking: -10 dB while the pause menu is open, like the game's GamePlay bus
        float duckTarget = _pauseDucked && ModConfig.PauseWithGame.Value ? MusicMixProvider.PauseDuckLevel : 1f;
        synth.SetDuckTarget(duckTarget, PauseDuckSeconds);

        // finished: fade-out completed or "once" track reached the end
        if (synth.Finished)
        {
            if (_stopping)
                _log.LogInfo($"[MGR] Stopped '{_currentEvent}'");
            else
                _log.LogInfo($"[MGR] '{_currentEvent}' finished (loop=once)");
            _active = false;
            ClearCurrent();
            _drainUntil = Time.unscaledTime + OutputDrainSeconds;
            return;
        }

        // device stopped unexpectedly (unplugged / error) - do not leave a zombie state
        if (!_paused && !_stopping && output.PlaybackState == PlaybackState.Stopped)
        {
            _log.LogWarning($"[MGR] Audio output stopped unexpectedly for '{_currentEvent}' (pos {synth.PositionSeconds:F2}s)");
            _active = false;
            ClearCurrent();
            CleanupOutput();
        }
    }

    private void OnDestroy()
    {
        CancelLoadAndCleanup();
        if (Instance == this) Instance = null;
    }
}
