using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using NAudio.Wave;
using NLayer;

namespace NineSolsMusicReplacer;

/// <summary>
/// A sequential source of interleaved 32-bit float PCM frames with a seekable read cursor.
/// Implementations either stream compressed files on demand (MP3) or wrap fully decoded PCM (WAV).
/// All calls happen under the MusicMixProvider lock (audio thread + seek/loop logic).
/// </summary>
internal interface IAudioLayer : IDisposable
{
    int SampleRate { get; }
    int Channels { get; }
    long Frames { get; }

    /// <summary>Reads up to <paramref name="frames"/> frames into dest (starting at dest[0]). Returns frames read (0 at EOF).</summary>
    int Read(float[] dest, int frames);

    /// <summary>Moves the read cursor to an absolute frame (0-based).</summary>
    void Seek(long frame);
}

/// <summary>
/// Streaming MP3 layer using NAudio's Mp3FileReader (native Windows ACM decoder).
/// Opening only builds the frame index (tens of ms); samples are decoded on demand, so playback
/// starts almost immediately instead of waiting for a full-track decode (~1 s for a 150 s track).
/// </summary>
internal sealed class Mp3FileLayer : IAudioLayer
{
    private readonly Mp3FileReader _reader;
    private readonly int _channels;
    private readonly int _sampleRate;
    private readonly int _blockAlign;
    private readonly long _frames;
    private byte[] _bytes = new byte[16 * 1024];
    private bool _failed;

    public Mp3FileLayer(string path)
    {
        _reader = new Mp3FileReader(path);
        var fmt = _reader.WaveFormat;
        if (fmt.Encoding != WaveFormatEncoding.Pcm || fmt.BitsPerSample != 16)
        {
            _reader.Dispose();
            throw new InvalidDataException($"NAudio returned unexpected format {fmt.Encoding}/{fmt.BitsPerSample}-bit");
        }
        _channels = fmt.Channels;
        _sampleRate = fmt.SampleRate;
        _blockAlign = _channels * 2;
        if (_channels <= 0 || _sampleRate <= 0 || _blockAlign <= 0)
        {
            _reader.Dispose();
            throw new InvalidDataException($"MP3 stream has invalid format (channels={_channels}, sampleRate={_sampleRate})");
        }
        _frames = _reader.Length / _blockAlign;
        if (_frames <= 0)
        {
            _reader.Dispose();
            throw new InvalidDataException("MP3 stream has no audio frames");
        }
    }

    public int SampleRate => _sampleRate;
    public int Channels => _channels;
    public long Frames => _frames;

    public int Read(float[] dest, int frames)
    {
        if (_failed || frames <= 0) return 0;
        int wantFrames = Math.Min(frames, dest.Length / _channels);
        if (wantFrames <= 0) return 0;
        int wantBytes = wantFrames * _blockAlign;
        if (_bytes.Length < wantBytes) _bytes = new byte[wantBytes];

        int got = 0;
        try
        {
            while (got < wantBytes)
            {
                int n = _reader.Read(_bytes, got, wantBytes - got);
                if (n <= 0) break;
                got += n;
            }
        }
        catch
        {
            _failed = true;
        }

        int gotFrames = got / _blockAlign;
        int si = 0;
        int di = 0;
        int samples = gotFrames * _channels;
        for (int i = 0; i < samples; i++)
        {
            short s = (short)(_bytes[si] | (_bytes[si + 1] << 8));
            si += 2;
            dest[di++] = s / 32768f;
        }
        return gotFrames;
    }

    public void Seek(long frame)
    {
        if (_failed) return;
        if (frame < 0) frame = 0;
        if (frame > _frames) frame = _frames;
        _reader.Position = frame * _blockAlign;
    }

    public void Dispose()
    {
        try { _reader.Dispose(); } catch { }
    }
}

/// <summary>
/// Managed NLayer streaming fallback for MP3 files the native ACM decoder cannot handle.
/// </summary>
internal sealed class NLayerFileLayer : IAudioLayer
{
    private readonly MpegFile _file;
    private readonly int _channels;
    private readonly int _sampleRate;
    private readonly long _frames;

    public NLayerFileLayer(string path)
    {
        _file = new MpegFile(path);
        _channels = _file.Channels;
        _sampleRate = _file.SampleRate;
        if (_channels <= 0 || _sampleRate <= 0)
        {
            _file.Dispose();
            throw new InvalidDataException($"MP3 stream has invalid format (channels={_channels}, sampleRate={_sampleRate})");
        }
        long lengthBytes = _file.Length;
        if (lengthBytes <= 0)
        {
            _file.Dispose();
            throw new InvalidDataException("NLayer could not determine the MP3 length");
        }
        _frames = lengthBytes / (4L * _channels);
        if (_frames <= 0)
        {
            _file.Dispose();
            throw new InvalidDataException("MP3 stream has no audio frames");
        }
    }

    public int SampleRate => _sampleRate;
    public int Channels => _channels;
    public long Frames => _frames;

    public int Read(float[] dest, int frames)
    {
        if (frames <= 0) return 0;
        int wantSamples = Math.Min(frames, dest.Length / _channels) * _channels;
        if (wantSamples <= 0) return 0;
        int got = 0;
        try
        {
            while (got < wantSamples)
            {
                int n = _file.ReadSamples(dest, got, wantSamples - got);
                if (n <= 0) break;
                got += n;
            }
        }
        catch
        {
            // Treat a corrupt frame as end of stream.
        }
        return got / _channels;
    }

    public void Seek(long frame)
    {
        if (frame < 0) frame = 0;
        if (frame > _frames) frame = _frames;
        _file.Position = frame * _channels * 4L;
    }

    public void Dispose()
    {
        try { _file.Dispose(); } catch { }
    }
}

/// <summary>
/// Streaming wrapper that decodes the inner layer on its own dedicated background thread into a
/// ring buffer of a few seconds, so the audio output thread only copies from memory.
/// Plain streaming decodes on NAudio's playback thread (ThreadPool); under heavy load (for example
/// a modded boss that re-posts Wwise events every frame) those decodes can arrive late and cause
/// audible stutters. The producer thread owns the inner layer exclusively (Read, Seek, Dispose);
/// the consumer's Read/Seek are serialized by <c>_gate</c>, and Read blocks only while the buffer
/// is empty (normal playback keeps a multi-second cushion).
/// </summary>
internal sealed class PrefetchLayer : IAudioLayer
{
    public const float BufferSeconds = 3f;
    private const int MaxChunkFrames = 8192;
    private const int JoinTimeoutMs = 3000;

    private readonly IAudioLayer _inner;
    private readonly int _channels;
    private readonly int _sampleRate;
    private readonly long _frames;
    private readonly int _capacityFrames;
    private readonly int _chunkFrames;
    private readonly float[] _ring;

    private readonly object _gate = new object();
    private readonly Thread _thread;

    private long _readPos;   // absolute stream frame index of the consumer's next frame
    private long _writePos;  // absolute stream frame index of the producer's next frame
    private long _seekFrame;
    private bool _seekPending;
    private bool _eof;
    private bool _disposed;
    private long _generation;

    public PrefetchLayer(IAudioLayer inner)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _channels = inner.Channels;
        _sampleRate = inner.SampleRate;
        _frames = inner.Frames;
        if (_channels <= 0 || _sampleRate <= 0)
        {
            try { inner.Dispose(); } catch { }
            throw new InvalidDataException($"Invalid audio format for prefetch (channels={_channels}, sampleRate={_sampleRate})");
        }

        long wanted = (long)Math.Ceiling(_sampleRate * (double)BufferSeconds);
        if (wanted < 4096) wanted = 4096;
        if (_frames > 0 && wanted > _frames) wanted = _frames; // tiny files need no more than their length
        if (wanted < 1) wanted = 1;
        long maxFrames = int.MaxValue / Math.Max(1, _channels);
        if (wanted > maxFrames) wanted = maxFrames;
        _capacityFrames = (int)wanted;
        _chunkFrames = Math.Min(MaxChunkFrames, _capacityFrames);
        _ring = new float[_capacityFrames * _channels];

        _thread = new Thread(ProducerLoop)
        {
            IsBackground = true,
            Name = "MusicChanger-Prefetch",
            Priority = ThreadPriority.AboveNormal,
        };
        try
        {
            _thread.Start();
        }
        catch
        {
            try { inner.Dispose(); } catch { }
            throw;
        }
    }

    public int SampleRate => _sampleRate;
    public int Channels => _channels;
    public long Frames => _frames;

    public int Read(float[] dest, int frames)
    {
        if (frames <= 0) return 0;
        int want = Math.Min(frames, dest.Length / _channels);
        if (want <= 0) return 0;
        lock (_gate)
        {
            // Wait for decoded data, end of stream or disposal (normally the ring already has data).
            while (!_disposed && _readPos >= _writePos && !_eof) Monitor.Wait(_gate);
            if (_disposed) return 0;
            long avail = _writePos - _readPos;
            if (avail <= 0) return 0;

            int n = (int)Math.Min(want, avail);
            int cap = _capacityFrames;
            int start = (int)(_readPos % cap);
            int first = Math.Min(n, cap - start);
            Array.Copy(_ring, start * _channels, dest, 0, first * _channels);
            int rest = n - first;
            if (rest > 0) Array.Copy(_ring, 0, dest, first * _channels, rest * _channels);
            _readPos += n;
            Monitor.PulseAll(_gate); // frees ring space for the producer
            return n;
        }
    }

    public void Seek(long frame)
    {
        if (frame < 0) frame = 0;
        if (frame > _frames) frame = _frames;
        lock (_gate)
        {
            if (_disposed) return;
            _readPos = frame;
            _writePos = frame;
            _seekFrame = frame;
            _seekPending = true;
            _eof = false;
            _generation++;
            Monitor.PulseAll(_gate);
        }
    }

    private void ProducerLoop()
    {
        var scratch = new float[_chunkFrames * _channels];
        try
        {
            while (true)
            {
                long gen;
                int toRead;
                bool doSeek;
                long seekFrame;
                lock (_gate)
                {
                    while (true)
                    {
                        if (_disposed) return;
                        if (_seekPending)
                        {
                            _seekPending = false;
                            _readPos = _seekFrame;
                            _writePos = _seekFrame;
                            _eof = false;
                            seekFrame = _seekFrame;
                            gen = ++_generation;
                            doSeek = true;
                            toRead = 0;
                            break;
                        }
                        if (_eof || _writePos - _readPos >= _capacityFrames)
                        {
                            Monitor.Wait(_gate);
                            continue;
                        }
                        gen = _generation;
                        doSeek = false;
                        seekFrame = 0;
                        int used = (int)(_writePos - _readPos);
                        toRead = Math.Min(_chunkFrames, _capacityFrames - used);
                        break;
                    }
                }

                if (doSeek)
                {
                    try { _inner.Seek(seekFrame); } catch { }
                    continue;
                }

                // Decode outside the lock: the consumer is never blocked by decoder work.
                int n;
                try { n = _inner.Read(scratch, toRead); }
                catch { n = 0; }

                lock (_gate)
                {
                    if (_disposed) return;
                    if (n <= 0)
                    {
                        // Real end of stream only if no seek arrived while decoding.
                        if (gen == _generation && !_seekPending)
                        {
                            _eof = true;
                            Monitor.PulseAll(_gate);
                        }
                        continue;
                    }
                    if (gen != _generation || _seekPending) continue; // decoded data is stale after a seek

                    int cap = _capacityFrames;
                    int start = (int)(_writePos % cap);
                    int first = Math.Min(n, cap - start);
                    Array.Copy(scratch, 0, _ring, start * _channels, first * _channels);
                    int rest = n - first;
                    if (rest > 0) Array.Copy(scratch, first * _channels, _ring, 0, rest * _channels);
                    _writePos += n;
                    Monitor.PulseAll(_gate);
                }
            }
        }
        catch
        {
            // Fall through to the finally block so the consumer is never left waiting.
        }
        finally
        {
            lock (_gate)
            {
                _eof = true;
                Monitor.PulseAll(_gate);
            }
            try { _inner.Dispose(); } catch { }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _generation++;
            Monitor.PulseAll(_gate);
        }
        try
        {
            if (Thread.CurrentThread != _thread) _thread.Join(JoinTimeoutMs);
        }
        catch { }
    }
}

/// <summary>In-memory PCM layer (used for WAV files and as a last-resort MP3 fallback).</summary>
internal sealed class DecodedLayer : IAudioLayer
{
    private readonly float[] _samples;
    private readonly int _channels;
    private readonly int _sampleRate;
    private readonly long _frames;
    private long _pos;

    public DecodedLayer(DecodedAudio audio)
    {
        _samples = audio.Samples;
        _channels = audio.Channels;
        _sampleRate = audio.SampleRate;
        _frames = audio.Frames;
    }

    public int SampleRate => _sampleRate;
    public int Channels => _channels;
    public long Frames => _frames;

    public int Read(float[] dest, int frames)
    {
        if (frames <= 0 || _pos >= _frames) return 0;
        int n = (int)Math.Min(frames, Math.Min(_frames - _pos, dest.Length / _channels));
        if (n <= 0) return 0;
        Array.Copy(_samples, _pos * _channels, dest, 0, n * _channels);
        _pos += n;
        return n;
    }

    public void Seek(long frame)
    {
        if (frame < 0) frame = 0;
        if (frame > _frames) frame = _frames;
        _pos = frame;
    }

    public void Dispose() { }
}

internal static partial class AudioSourceFactory
{
    /// <summary>
    /// Opens an audio file as a streaming/decoded layer. MP3 is streamed through NAudio's native ACM
    /// decoder (NLayer managed streaming or full decode as fallback) and wrapped in a
    /// <see cref="PrefetchLayer"/> so decoding runs on its own background thread; WAV is decoded
    /// fully (fast). Returns null and an error description when the file cannot be opened.
    /// </summary>
    public static IAudioLayer Open(string path, out string info, out string error, bool streaming = true)
    {
        info = null;
        error = null;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        try
        {
            if (ext == ".mp3")
            {
                if (!streaming)
                {
                    // Classic mode: decode the whole track up front so nothing is decoded during playback.
                    var audio = PcmDecoder.Decode(path);
                    info = "full decode" + (PcmDecoder.LastAcmError != null ? $" (NLayer fallback: {PcmDecoder.LastAcmError})" : " (ACM)");
                    return new DecodedLayer(audio);
                }
                try
                {
                    var layer = new Mp3FileLayer(path);
                    info = "ACM stream, prefetch 3s";
                    return new PrefetchLayer(layer);
                }
                catch (Exception acmError)
                {
                    string acmMsg = $"{acmError.GetType().Name}: {acmError.Message}";
                    try
                    {
                        var layer = new NLayerFileLayer(path);
                        info = $"NLayer stream, prefetch 3s; ACM failed: {acmMsg}";
                        return new PrefetchLayer(layer);
                    }
                    catch (Exception nlayerError)
                    {
                        var audio = PcmDecoder.DecodeMp3WithNLayer(path);
                        info = $"NLayer full decode; ACM failed: {acmMsg}; NLayer stream failed: {nlayerError.Message}";
                        return new DecodedLayer(audio);
                    }
                }
            }
            if (ext == ".wav")
            {
                var audio = PcmDecoder.DecodeWav(path);
                info = "WAV decoded";
                return new DecodedLayer(audio);
            }
            error = $"Unsupported audio format '{ext}' (supported: .mp3, .wav)";
            return null;
        }
        catch (Exception e)
        {
            error = $"{e.GetType().Name}: {e.Message}";
            return null;
        }
    }
}

/// <summary>Result of opening the optional vocal layer against the instrumental's sample rate.</summary>
internal sealed class OpenedVocal
{
    /// <summary>Same-rate vocal layer streamed in lockstep with the instrumental (null when absent).</summary>
    public IAudioLayer Stream;

    /// <summary>Different-rate vocal layer, fully decoded so the mixer can resample it (null when absent).</summary>
    public DecodedAudio Decoded;

    public string Info;
    public string Error;
    public long ElapsedMs;

    public bool Ok => Stream != null || Decoded != null;

    public float LengthSeconds => Stream != null
        ? (Stream.SampleRate > 0 ? Stream.Frames / (float)Stream.SampleRate : 0f)
        : (Decoded != null ? Decoded.Length : 0f);

    public float SampleRate => Stream != null ? Stream.SampleRate : (Decoded != null ? Decoded.SampleRate : 0);

    public int Channels => Stream != null ? Stream.Channels : (Decoded != null ? Decoded.Channels : 0);

    public void Dispose()
    {
        try { Stream?.Dispose(); } catch { }
        Stream = null;
    }
}

internal static partial class AudioSourceFactory
{
    /// <summary>
    /// Opens the vocal layer. When its sample rate matches the instrumental it comes back as a
    /// streaming layer (MP3 via <see cref="Open"/>, WAV as an in-memory layer); a different sample
    /// rate needs resampling, so that rare case is fully decoded and returned via Decoded.
    /// </summary>
    public static OpenedVocal OpenVocal(string path, int instSampleRate, bool streaming = true)
    {
        var res = new OpenedVocal();
        var sw = Stopwatch.StartNew();
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".wav")
            {
                var audio = PcmDecoder.DecodeWav(path);
                if (audio.SampleRate == instSampleRate)
                {
                    res.Stream = new DecodedLayer(audio);
                    res.Info = $"WAV {audio.SampleRate} Hz, {audio.Channels} ch";
                }
                else
                {
                    res.Decoded = audio;
                    res.Info = $"WAV {audio.SampleRate} Hz, {audio.Channels} ch -> resampled to {instSampleRate} Hz";
                }
            }
            else if (ext == ".mp3")
            {
                if (!streaming)
                {
                    var audio = PcmDecoder.Decode(path);
                    if (audio.SampleRate == instSampleRate)
                    {
                        res.Stream = new DecodedLayer(audio);
                        res.Info = $"{audio.SampleRate} Hz, {audio.Channels} ch [full decode]";
                    }
                    else
                    {
                        res.Decoded = audio;
                        res.Info = $"{audio.SampleRate} Hz, {audio.Channels} ch -> resampled to {instSampleRate} Hz";
                    }
                }
                else
                {
                    var layer = Open(path, out var info, out var err);
                    if (layer == null)
                    {
                        res.Error = err;
                    }
                    else if (layer.SampleRate == instSampleRate)
                    {
                        res.Stream = layer;
                        res.Info = $"{layer.SampleRate} Hz, {layer.Channels} ch [{info}]";
                    }
                    else
                    {
                        layer.Dispose();
                        var audio = PcmDecoder.Decode(path);
                        res.Decoded = audio;
                        res.Info = $"{audio.SampleRate} Hz, {audio.Channels} ch -> resampled to {instSampleRate} Hz";
                    }
                }
            }
            else
            {
                res.Error = $"unsupported audio format '{ext}' (supported: .mp3, .wav)";
            }
        }
        catch (Exception e)
        {
            res.Error = $"{e.GetType().Name}: {e.Message}";
        }
        sw.Stop();
        res.ElapsedMs = sw.ElapsedMilliseconds;
        return res;
    }
}
