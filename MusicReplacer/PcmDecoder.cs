using System;
using System.IO;
using System.Text;
using NAudio.Wave;
using NLayer;

namespace NineSolsMusicReplacer;

/// <summary>Decoded audio: interleaved 32-bit float samples in [-1, 1].</summary>
internal sealed class DecodedAudio
{
    public float[] Samples;
    public int Channels;
    public int SampleRate;

    public int Frames => Channels > 0 ? Samples.Length / Channels : 0;
    public float Length => SampleRate > 0 ? Frames / (float)SampleRate : 0f;
}

/// <summary>
/// Full-file decoding of audio files into in-memory PCM. Used for WAV files and for the rare
/// vocal layer whose sample rate differs from the instrumental (needs resampling). The main
/// playback path for MP3 streams through AudioLayer instead (instant start, low memory).
/// </summary>
internal static class PcmDecoder
{
    public static DecodedAudio Decode(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        switch (ext)
        {
            case ".mp3": return DecodeMp3(path);
            case ".wav": return DecodeWav(path);
            default: throw new NotSupportedException($"No managed decoder for '{ext}'");
        }
    }

    public static bool CanDecode(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext == ".mp3" || ext == ".wav";
    }

    // ---------------------------------------------------------------- MP3

    /// <summary>Last error from the primary (fast native ACM) MP3 decoder, for diagnostics.</summary>
    public static string LastAcmError;

    private static DecodedAudio DecodeMp3(string path)
    {
        // Primary: NAudio Mp3FileReader (native Windows ACM MP3 decoder) - several times faster than
        // the managed NLayer decoder, which matters in Unity's Mono (4.5 s vs ~0.5 s for a 150 s track).
        LastAcmError = null;
        try
        {
            return DecodeMp3WithNAudio(path);
        }
        catch (Exception e)
        {
            LastAcmError = $"{e.GetType().Name}: {e.Message}";
        }
        // Fallback: fully managed NLayer decoder.
        return DecodeMp3WithNLayer(path);
    }

    private static DecodedAudio DecodeMp3WithNAudio(string path)
    {
        using (var reader = new Mp3FileReader(path))
        {
            var fmt = reader.WaveFormat;
            if (fmt.Encoding != WaveFormatEncoding.Pcm || fmt.BitsPerSample != 16)
                throw new InvalidDataException($"NAudio returned unexpected format {fmt.Encoding}/{fmt.BitsPerSample}-bit");

            int channels = fmt.Channels;
            int sampleRate = fmt.SampleRate;
            if (channels <= 0 || sampleRate <= 0)
                throw new InvalidDataException($"MP3 stream has invalid format (channels={channels}, sampleRate={sampleRate})");

            var builder = new FloatBuilder(1 << 20);
            var bytes = new byte[64 * 1024];
            var floats = new float[bytes.Length / 2];
            int read;
            while ((read = reader.Read(bytes, 0, bytes.Length)) > 0)
            {
                int n = read / 2;
                for (int i = 0; i < n; i++)
                    floats[i] = (short)(bytes[i * 2] | (bytes[i * 2 + 1] << 8)) / 32768f;
                builder.Append(floats, n);
            }
            return Finish(builder, channels, sampleRate);
        }
    }

    internal static DecodedAudio DecodeMp3WithNLayer(string path)
    {
        using (var file = new MpegFile(path))
        {
            int channels = file.Channels;
            int sampleRate = file.SampleRate;
            if (channels <= 0 || sampleRate <= 0)
                throw new InvalidDataException($"MP3 stream has invalid format (channels={channels}, sampleRate={sampleRate})");

            var builder = new FloatBuilder(1 << 20);
            var buffer = new float[64 * 1024];
            int read;
            while ((read = file.ReadSamples(buffer, 0, buffer.Length)) > 0)
                builder.Append(buffer, read);

            return Finish(builder, channels, sampleRate);
        }
    }

    private static DecodedAudio Finish(FloatBuilder builder, int channels, int sampleRate)
    {
        var samples = builder.ToArray();
        // Trim partial trailing frame and clamp to [-1, 1].
        int frames = samples.Length / channels;
        int used = frames * channels;
        if (used != samples.Length) Array.Resize(ref samples, used);
        for (int i = 0; i < samples.Length; i++)
        {
            float v = samples[i];
            if (v > 1f) samples[i] = 1f;
            else if (v < -1f) samples[i] = -1f;
        }

        if (frames == 0)
            throw new InvalidDataException("MP3 decoder produced no samples");

        return new DecodedAudio { Samples = samples, Channels = channels, SampleRate = sampleRate };
    }

    // ---------------------------------------------------------------- WAV

    internal static DecodedAudio DecodeWav(string path)
    {
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var br = new BinaryReader(fs))
        {
            if (Encoding.ASCII.GetString(br.ReadBytes(4)) != "RIFF") throw new InvalidDataException("Not a RIFF file");
            br.ReadUInt32(); // riff size
            if (Encoding.ASCII.GetString(br.ReadBytes(4)) != "WAVE") throw new InvalidDataException("Not a WAVE file");

            int format = 0, channels = 0, sampleRate = 0, blockAlign = 0, bits = 0;
            long dataStart = -1;
            long dataSize = 0;

            while (fs.Position + 8 <= fs.Length)
            {
                string id = Encoding.ASCII.GetString(br.ReadBytes(4));
                uint size = br.ReadUInt32();
                long chunkStart = fs.Position;
                if (id == "fmt ")
                {
                    format = br.ReadUInt16();
                    channels = br.ReadUInt16();
                    sampleRate = br.ReadInt32();
                    br.ReadInt32(); // byte rate
                    blockAlign = br.ReadUInt16();
                    bits = br.ReadUInt16();
                    if (format == 0xFFFE && size >= 40)
                    {
                        // WAVE_FORMAT_EXTENSIBLE: sub-format GUID starts at offset 24, first 2 bytes = actual format tag
                        fs.Position = chunkStart + 24;
                        format = br.ReadUInt16();
                    }
                }
                else if (id == "data")
                {
                    dataStart = chunkStart;
                    dataSize = Math.Min(size, fs.Length - chunkStart);
                    break;
                }
                fs.Position = chunkStart + size + (size & 1);
            }

            if (dataStart < 0) throw new InvalidDataException("WAV has no data chunk");
            if (channels <= 0 || sampleRate <= 0 || blockAlign <= 0) throw new InvalidDataException("WAV has invalid fmt chunk");
            bool isFloat = format == 3;
            bool isPcm = format == 1;
            if (!isFloat && !isPcm) throw new InvalidDataException($"Unsupported WAV format tag {format}");

            int bytesPerSample = bits / 8;
            int frames = (int)(dataSize / blockAlign);
            var samples = new float[frames * channels];
            fs.Position = dataStart;
            var bytes = br.ReadBytes((int)dataSize);
            int pos = 0;
            for (int f = 0; f < frames; f++)
            {
                for (int c = 0; c < channels; c++)
                {
                    float v;
                    if (isFloat)
                    {
                        if (bytesPerSample == 4) v = BitConverter.ToSingle(bytes, pos);
                        else if (bytesPerSample == 8) v = (float)BitConverter.ToDouble(bytes, pos);
                        else throw new InvalidDataException($"Unsupported float WAV bit depth {bits}");
                    }
                    else if (bytesPerSample == 1) v = (bytes[pos] - 128) / 128f;
                    else if (bytesPerSample == 2) v = BitConverter.ToInt16(bytes, pos) / 32768f;
                    else if (bytesPerSample == 3)
                    {
                        int s = bytes[pos] | (bytes[pos + 1] << 8) | ((sbyte)bytes[pos + 2] << 16);
                        v = s / 8388608f;
                    }
                    else if (bytesPerSample == 4) v = BitConverter.ToInt32(bytes, pos) / 2147483648f;
                    else throw new InvalidDataException($"Unsupported PCM WAV bit depth {bits}");
                    pos += bytesPerSample;
                    samples[f * channels + c] = v > 1f ? 1f : v < -1f ? -1f : v;
                }
            }

            if (frames == 0) throw new InvalidDataException("WAV has no samples");
            return new DecodedAudio { Samples = samples, Channels = channels, SampleRate = sampleRate };
        }
    }

    private sealed class FloatBuilder
    {
        private float[] _data;
        private int _count;

        public FloatBuilder(int capacity) { _data = new float[capacity]; }

        public void Append(float[] src, int count)
        {
            if (_count + count > _data.Length)
            {
                int newSize = Math.Max(_data.Length * 2, _count + count);
                Array.Resize(ref _data, newSize);
            }
            Array.Copy(src, 0, _data, _count, count);
            _count += count;
        }

        public float[] ToArray()
        {
            if (_count == _data.Length) return _data;
            var result = new float[_count];
            Array.Copy(_data, result, _count);
            return result;
        }
    }
}
