using System;
using System.Threading;
using NAudio.Wave;

namespace NineSolsMusicReplacer;

/// <summary>
/// Sample source for NAudio's WaveOutEvent (Windows winmm). Completely independent from Unity's
/// audio system (Nine Sols runs with Unity audio disabled because it uses Wwise).
/// Streams the main layer (and optional same-rate vocal layer) on demand, mixes sample-accurately,
/// handles fade in/out, whole-track / region / once looping, live vocal-layer volume and
/// pause-menu ducking (-10 dB like the game's GamePlay bus under MenuPauseSFX).
/// Output format: 16-bit PCM, channels/sample rate of the main (instrumental) layer.
/// </summary>
internal sealed class MusicMixProvider : IWaveProvider, IDisposable
{
    public const int LoopWhole = 0;
    public const int LoopRegion = 1;
    public const int LoopOnce = 2;

    /// <summary>-10 dB amplitude, the same duck the game applies to its GamePlay bus while the pause menu is open.</summary>
    public const float PauseDuckLevel = 0.31622777f;

    private const int ChunkFrames = 4096;
    private const int OutputBytesPerSample = 2;

    private readonly object _lock = new object();

    private readonly WaveFormat _format;
    private readonly int _channels;
    private readonly int _sampleRate;

    private readonly IAudioLayer _inst;
    private long _instFrames; // may shrink if the stream ends earlier than its header claimed

    private readonly IAudioLayer _vox; // same-rate streaming vocal layer (null if none / different rate)
    private readonly long _voxFrames;
    private readonly int _voxChannels;

    private readonly float[] _voxDecodedData; // different-rate vocal layer: fully decoded + linear resampling
    private readonly long _voxDecodedFrames;
    private readonly int _voxDecodedChannels;
    private readonly double _voxRateStep; // decoded vox frames per output frame

    private readonly bool _hasVox;

    private readonly float[] _instChunk;
    private int _instChunkPos;
    private int _instChunkLen;
    private long _instSourceFrame;

    private readonly float[] _voxChunk;
    private int _voxChunkPos;
    private int _voxChunkLen;
    private bool _voxExhausted;

    private readonly long _startFrame; // playback range start (track "start" / 0)
    private long _endFrame;            // playback range end (track "end" / file length)

    private int _loopMode;
    private long _loopStart;
    private long _loopEnd;

    private long _pos;
    private volatile bool _finished;
    private volatile bool _disposed;

    // Control fields are written by the Unity main thread (volume / vocal toggle / pause ducking)
    // every frame and read by the audio thread. They are volatile and lock-free on purpose: the
    // main thread must never wait for the audio thread while it decodes the next chunk.
    private volatile float _baseGain;
    private volatile float _fade;
    private volatile float _fadeTarget;
    private volatile float _fadeStep;

    private volatile float _voxMix;
    private volatile float _voxTarget;
    private volatile float _voxStep;

    private volatile float _duck = 1f;
    private volatile float _duckTarget = 1f;
    private volatile float _duckStep = 1f;

    public MusicMixProvider(IAudioLayer inst, IAudioLayer voxStream, DecodedAudio voxDecoded, int loopMode,
        float loopStartSeconds, float loopEndSeconds, float baseGain, float fadeInSeconds,
        float startSeconds = 0f, float endSeconds = 0f)
    {
        if (inst == null) throw new ArgumentNullException(nameof(inst));
        _inst = inst;
        _channels = inst.Channels;
        _sampleRate = inst.SampleRate;
        _instFrames = inst.Frames;
        _format = new WaveFormat(_sampleRate, 16, _channels);
        _instChunk = new float[ChunkFrames * _channels];

        if (voxStream != null && voxStream.Frames > 0)
        {
            _vox = voxStream;
            _voxFrames = voxStream.Frames;
            _voxChannels = voxStream.Channels;
            _voxChunk = new float[ChunkFrames * _voxChannels];
            _voxExhausted = false;
            _hasVox = true;
        }
        else if (voxDecoded != null && voxDecoded.Frames > 0)
        {
            _voxDecodedData = voxDecoded.Samples;
            _voxDecodedFrames = voxDecoded.Frames;
            _voxDecodedChannels = voxDecoded.Channels;
            _voxRateStep = (double)voxDecoded.SampleRate / _sampleRate;
            _hasVox = true;
        }

        // Optional playback segment: start..end (0 = file start / file end). Invalid ranges
        // fall back to the whole file (MusicPlayer logs a warning for pack-driven requests).
        if (float.IsNaN(startSeconds) || float.IsInfinity(startSeconds) || startSeconds < 0f) startSeconds = 0f;
        if (float.IsNaN(endSeconds) || float.IsInfinity(endSeconds) || endSeconds < 0f) endSeconds = 0f;
        // "end" is not used by region loops: playback is governed by loopStart..loopEnd.
        if (loopMode == LoopRegion) endSeconds = 0f;
        long rangeStart = (long)Math.Round(startSeconds * _sampleRate);
        long rangeEnd = endSeconds > 0f ? (long)Math.Round(endSeconds * _sampleRate) : _instFrames;
        if (rangeEnd > _instFrames) rangeEnd = _instFrames;
        if (rangeEnd <= rangeStart || rangeStart >= _instFrames)
        {
            rangeStart = 0;
            rangeEnd = _instFrames;
        }
        _startFrame = rangeStart;
        _endFrame = rangeEnd;

        _loopMode = loopMode;
        if (loopMode == LoopRegion)
        {
            if (float.IsNaN(loopStartSeconds) || float.IsInfinity(loopStartSeconds)) loopStartSeconds = 0f;
            if (float.IsNaN(loopEndSeconds) || float.IsInfinity(loopEndSeconds)) loopEndSeconds = 0f;
            long start = (long)Math.Round(Math.Max(0f, loopStartSeconds) * _sampleRate);
            long end = (long)Math.Round(loopEndSeconds * _sampleRate);
            if (end <= start || end > _endFrame || _startFrame >= end)
            {
                _loopMode = LoopWhole;
            }
            else
            {
                _loopStart = start;
                _loopEnd = end;
            }
        }

        if (_startFrame > 0) SeekBoth(_startFrame);

        _baseGain = baseGain;
        _fade = 0f;
        _fadeTarget = 1f;
        _fadeStep = StepFor(fadeInSeconds);
        _voxStep = StepFor(0.25f);
    }

    public WaveFormat WaveFormat => _format;

    public bool Finished => _finished;

    public bool HasVocals => _hasVox;

    /// <summary>Current playback position in seconds (for logging/diagnostics).</summary>
    public float PositionSeconds => Interlocked.Read(ref _pos) / (float)_sampleRate;

    public float FadeLevel => _fade;

    public float DuckLevel => _duck;

    public void SetBaseGain(float gain) => _baseGain = gain;

    public void SetVoxImmediate(float mix)
    {
        _voxMix = mix;
        _voxTarget = mix;
    }

    public void SetVoxTarget(float target, float fadeSeconds)
    {
        if (_voxTarget == target) return;
        _voxStep = StepFor(fadeSeconds);
        _voxTarget = target;
    }

    /// <summary>Changes the pause-menu ducking factor (1 = normal, PauseDuckLevel = -10 dB) over the given time.</summary>
    public void SetDuckTarget(float target, float seconds)
    {
        target = Math.Max(0f, Math.Min(1f, target));
        if (Math.Abs(_duckTarget - target) < 0.0001f) return;
        if (seconds <= 0.0001f)
        {
            _duck = target;
            _duckStep = 1f;
        }
        else
        {
            float delta = Math.Abs(target - _duck);
            _duckStep = delta > 0f ? delta / (seconds * _sampleRate) : 1f;
        }
        _duckTarget = target;
    }

    public void SetDuckImmediate(float level)
    {
        level = Math.Max(0f, Math.Min(1f, level));
        _duck = level;
        _duckTarget = level;
        _duckStep = 1f;
    }

    public void BeginFadeOut(float seconds)
    {
        _fadeStep = StepFor(seconds);
        if (seconds <= 0f) _fade = 0f;
        _fadeTarget = 0f;
    }

    /// <summary>
    /// Moves the playback cursor to an absolute position in seconds (used by the pack editor's
    /// preview player). Safe to call while playing; loop boundaries still apply afterwards.
    /// </summary>
    public void SeekToSeconds(float seconds)
    {
        if (float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
        lock (_lock)
        {
            if (_disposed) return;
            long frame = (long)Math.Round(seconds * _sampleRate);
            if (frame < 0) frame = 0;
            if (frame > _instFrames) frame = _instFrames;
            SeekBoth(frame);
            _finished = false;
        }
    }

    private float StepFor(float seconds) => seconds <= 0.0001f ? 1f : 1f / (seconds * _sampleRate);

    private static float MoveTowards(float current, float target, float maxDelta)
    {
        if (Math.Abs(target - current) <= maxDelta) return target;
        return current + Math.Sign(target - current) * maxDelta;
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        lock (_lock)
        {
            int bytesPerFrame = OutputBytesPerSample * _channels;
            int frames = count / bytesPerFrame;
            int i = offset;

            if (_finished || _disposed)
            {
                if (count > 0) Array.Clear(buffer, offset, count);
                return count;
            }

            int remaining = frames;
            while (remaining > 0 && !_finished)
            {
                long boundary = _loopMode == LoopRegion ? _loopEnd : _endFrame;
                if (_pos >= boundary)
                {
                    if (!WrapOrFinish()) break;
                    continue;
                }

                if (_instChunkPos >= _instChunkLen && !FillInstChunk())
                {
                    // Stream ended at or before the current position: trust the actual stream end.
                    long actualEnd = _instSourceFrame;
                    if (actualEnd <= 0)
                    {
                        _finished = true;
                        break;
                    }
                    if (actualEnd < _instFrames) _instFrames = actualEnd;
                    if (_endFrame > _instFrames) _endFrame = _instFrames;
                    if (_loopMode == LoopRegion)
                    {
                        _loopEnd = Math.Min(_loopEnd, _endFrame);
                        if (_loopEnd <= _loopStart) _loopMode = LoopWhole;
                    }
                    if (_pos < _endFrame) _pos = _endFrame;
                    continue;
                }

                long currentBoundary = _loopMode == LoopRegion ? _loopEnd : _endFrame;
                int available = _instChunkLen - _instChunkPos;
                long toBoundary = currentBoundary - _pos;
                if (toBoundary <= 0) continue;
                int n = (int)Math.Min(remaining, Math.Min((long)available, toBoundary));
                if (n <= 0)
                {
                    if (available <= 0) continue;
                    break;
                }

                int rendered = RenderFrames(n, buffer, ref i);
                remaining -= rendered;
                if (rendered < n || _finished) break;
            }

            int written = i - offset;
            if (written < count) Array.Clear(buffer, offset + written, count - written);
            return count;
        }
    }

    private bool FillInstChunk()
    {
        int n;
        try
        {
            n = _inst.Read(_instChunk, ChunkFrames);
        }
        catch
        {
            n = 0;
        }
        if (n <= 0)
        {
            _instChunkPos = 0;
            _instChunkLen = 0;
            return false;
        }
        _instSourceFrame += n;
        _instChunkPos = 0;
        _instChunkLen = n;
        return true;
    }

    private void FillVoxChunk()
    {
        if (_vox == null || _voxExhausted) return;
        int n;
        try
        {
            n = _vox.Read(_voxChunk, ChunkFrames);
        }
        catch
        {
            n = 0;
        }
        if (n <= 0)
        {
            _voxExhausted = true;
            _voxChunkPos = 0;
            _voxChunkLen = 0;
            return;
        }
        _voxChunkPos = 0;
        _voxChunkLen = n;
    }

    private bool WrapOrFinish()
    {
        if (_loopMode == LoopRegion)
        {
            if (_loopEnd > _loopStart && _loopStart < _endFrame && _endFrame > _startFrame)
            {
                SeekBoth(_loopStart);
                return true;
            }
            _loopMode = LoopWhole;
        }
        if (_loopMode == LoopWhole)
        {
            if (_endFrame > _startFrame && _instFrames > 0)
            {
                SeekBoth(_startFrame);
                return true;
            }
        }
        _finished = true;
        return false;
    }

    private void SeekBoth(long frame)
    {
        if (frame < 0) frame = 0;
        if (frame > _instFrames) frame = _instFrames;
        try { _inst.Seek(frame); } catch { }
        _instChunkPos = 0;
        _instChunkLen = 0;
        _instSourceFrame = frame;
        _pos = frame;

        if (_vox != null)
        {
            if (frame < _voxFrames)
            {
                try
                {
                    _vox.Seek(frame);
                    _voxExhausted = false;
                }
                catch
                {
                    _voxExhausted = true;
                }
            }
            else
            {
                _voxExhausted = true;
            }
            _voxChunkPos = 0;
            _voxChunkLen = 0;
        }
    }

    private int RenderFrames(int n, byte[] buffer, ref int i)
    {
        int done = 0;
        for (; done < n; done++)
        {
            // --- fades / ducking ---
            if (_fade != _fadeTarget) _fade = MoveTowards(_fade, _fadeTarget, _fadeStep);
            if (_voxMix != _voxTarget) _voxMix = MoveTowards(_voxMix, _voxTarget, _voxStep);
            if (_duck != _duckTarget) _duck = MoveTowards(_duck, _duckTarget, _duckStep);

            if (_fade <= 0f && _fadeTarget <= 0f)
            {
                _finished = true;
                break;
            }

            // Smoothstep amplitude curve: zero slope at both ends, so fade-in/out never snap.
            float shaped = _fade * _fade * (3f - 2f * _fade);
            float gain = _baseGain * shaped * _duck;
            bool wantVox = _hasVox && _voxMix > 0.0005f;
            float voxGain = gain * _voxMix;

            // Keep the streaming vocal layer in lockstep with the instrumental on every frame,
            // even while its mix is zero, so a live toggle stays in sync.
            bool voxStreamReady = false;
            if (_vox != null && !_voxExhausted)
            {
                if (_voxChunkPos >= _voxChunkLen) FillVoxChunk();
                voxStreamReady = !_voxExhausted && _voxChunkPos < _voxChunkLen;
            }

            long curPos = _pos + done;
            long instBase = (long)(_instChunkPos + done) * _channels;

            long voxIndex = 0;
            float voxFrac = 0f;
            bool voxDecodedReady = false;
            if (wantVox && _voxDecodedData != null)
            {
                double vp = curPos * _voxRateStep;
                voxIndex = (long)vp;
                voxFrac = (float)(vp - voxIndex);
                voxDecodedReady = voxIndex < _voxDecodedFrames;
            }

            for (int ch = 0; ch < _channels; ch++)
            {
                float v = _instChunk[instBase + ch] * gain;
                if (wantVox)
                {
                    if (_vox != null)
                    {
                        if (voxStreamReady) v += SampleVoxStream(ch) * voxGain;
                    }
                    else if (voxDecodedReady)
                    {
                        v += SampleVoxDecoded(voxIndex, ch, voxFrac) * voxGain;
                    }
                }
                if (v > 1f) v = 1f;
                else if (v < -1f) v = -1f;
                short s = (short)(v * 32767f);
                buffer[i++] = (byte)s;
                buffer[i++] = (byte)(s >> 8);
            }

            if (_vox != null && !_voxExhausted && voxStreamReady) _voxChunkPos++;
        }

        _instChunkPos += done;
        _pos += done;
        return done;
    }

    private float SampleVoxStream(int outCh)
    {
        long b = (long)_voxChunkPos * _voxChannels;
        if (_voxChannels == _channels) return _voxChunk[b + outCh];
        if (_voxChannels == 1) return _voxChunk[b];
        if (_channels == 1)
        {
            float sum = 0f;
            for (int c = 0; c < _voxChannels; c++) sum += _voxChunk[b + c];
            return sum / _voxChannels;
        }
        return _voxChunk[b + Math.Min(outCh, _voxChannels - 1)];
    }

    private float SampleVoxDecoded(long frame, int outCh, float frac)
    {
        if (frame >= _voxDecodedFrames) return 0f;
        float a = VoxDecodedFrameSample(frame, outCh);
        if (frac > 0.0001f && frame + 1 < _voxDecodedFrames)
        {
            float b = VoxDecodedFrameSample(frame + 1, outCh);
            return a + (b - a) * frac;
        }
        return a;
    }

    private float VoxDecodedFrameSample(long frame, int outCh)
    {
        long b = frame * _voxDecodedChannels;
        if (_voxDecodedChannels == _channels) return _voxDecodedData[b + outCh];
        if (_voxDecodedChannels == 1) return _voxDecodedData[b];
        if (_channels == 1)
        {
            float sum = 0f;
            for (int c = 0; c < _voxDecodedChannels; c++) sum += _voxDecodedData[b + c];
            return sum / _voxDecodedChannels;
        }
        return _voxDecodedData[b + Math.Min(outCh, _voxDecodedChannels - 1)];
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _finished = true;
            try { _inst?.Dispose(); } catch { }
            try { _vox?.Dispose(); } catch { }
        }
    }
}
