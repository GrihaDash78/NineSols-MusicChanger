using System;
using NAudio.Wave;
using NineSolsMusicReplacer;

namespace PackTool;

/// <summary>
/// Preview player for the pack editor. Uses the plugin's own MusicMixProvider + streaming layers
/// (same loop/fade/gain/segment behavior as in game), just in "whole" / "region" / "once" modes
/// without vocal layers, pause ducking or game fades.
/// </summary>
internal sealed class PreviewPlayer : IDisposable
{
    private const int DesiredLatencyMs = 120;
    private const int BufferCount = 3;

    // winmm keeps about (BufferCount-1)/BufferCount of the requested latency queued ahead of what
    // is heard, while the provider position is already past those samples. Subtract that estimate
    // so the displayed seconds match what is coming out of the speakers.
    private const float LatencyCompensationSeconds = (BufferCount - 1) / (float)BufferCount * (DesiredLatencyMs / 1000f);

    private WaveOutEvent _output;
    private MusicMixProvider _provider;

    public bool Active => _provider != null;

    public bool IsPaused => _output != null && _output.PlaybackState == PlaybackState.Paused;

    public bool IsFinished => _provider != null && _provider.Finished;

    /// <summary>Playback position in seconds (estimated audible position).</summary>
    public float PositionSeconds => _provider == null ? 0f : Math.Max(0f, _provider.PositionSeconds - LatencyCompensationSeconds);

    public bool Start(string audioPath, int loopMode, float loopStartSeconds, float loopEndSeconds, float gainDb,
        float startSeconds, float endSeconds, float startAtSeconds, out string error)
    {
        Stop();
        error = null;

        var layer = AudioSourceFactory.Open(audioPath, out _, out error, streaming: true);
        if (layer == null) return false;

        MusicMixProvider provider = null;
        WaveOutEvent output = null;
        try
        {
            provider = new MusicMixProvider(layer, null, null, loopMode, loopStartSeconds, loopEndSeconds,
                DbToLinear(gainDb), 0.03f, startSeconds, endSeconds);
            if (startAtSeconds > 0.0005f) provider.SeekToSeconds(startAtSeconds);

            output = new WaveOutEvent { DesiredLatency = DesiredLatencyMs, NumberOfBuffers = BufferCount };
            output.Init(provider);
            output.Play();
        }
        catch (Exception ex)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
            try { output?.Dispose(); } catch { }
            try { if (provider != null) provider.Dispose(); else layer.Dispose(); } catch { }
            return false;
        }

        _provider = provider;
        _output = output;
        return true;
    }

    public void Pause()
    {
        _output?.Pause();
    }

    public void Resume()
    {
        _output?.Play();
    }

    public void Seek(float seconds)
    {
        _provider?.SeekToSeconds(seconds);
    }

    /// <summary>Live gain change (does not restart playback).</summary>
    public void SetGainDb(float gainDb)
    {
        _provider?.SetBaseGain(DbToLinear(gainDb));
    }

    public void Stop()
    {
        var output = _output;
        var provider = _provider;
        _output = null;
        _provider = null;
        try { output?.Stop(); } catch { }
        try { output?.Dispose(); } catch { }
        try { provider?.Dispose(); } catch { }
    }

    public static float DbToLinear(float gainDb) => (float)Math.Pow(10.0, gainDb / 20.0);

    public void Dispose()
    {
        Stop();
    }
}
