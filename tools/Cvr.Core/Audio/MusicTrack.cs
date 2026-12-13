namespace Cvr.Core.Audio;

using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

/// <summary>A music package that cannot be read, or cannot be replaced. The message is shown as it is.</summary>
public sealed class MusicTrackException : Exception
{
    public MusicTrackException(string message) : base(message) { }
}

/// <summary>
/// What one music package holds: the WAV header inside it, the bytes it declares, the
/// bytes it stores, and whether this build can replace the audio. The answer for this
/// game is no, and this record carries the numbers that show why.
/// </summary>
public sealed record MusicTrack(
    string Name,
    string Path,
    long Bytes,
    long RiffOffset,
    int SampleRate,
    int Channels,
    int Bits,
    double Duration,
    double TotalSamples,
    long DeclaredPcmBytes,
    long StoredBytes,
    double Entropy,
    double ZeroShare,
    bool HasOgg,
    bool CanReplace,
    string Why);

/// <summary>
/// The audio inside a music package, read and measured. Phase 48 of the roadmap: a
/// replacement needs the game's own encoder, and this build has none, so every call to
/// <see cref="Replace"/> refuses with the sentence that says so rather than writing.
/// </summary>
public static class MusicTracks
{
    /// <summary>The chunk ids of a WAV header, as they sit inside the package.</summary>
    private static readonly byte[] Riff = System.Text.Encoding.ASCII.GetBytes("RIFF");
    private static readonly byte[] Wave = System.Text.Encoding.ASCII.GetBytes("WAVE");
    private static readonly byte[] Ogg = System.Text.Encoding.ASCII.GetBytes("OggS");

    /// <summary>The facts of one track, and its answer on a replacement.</summary>
    public static MusicTrack Read(string gameFolder, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        string content = Path.Combine(gameFolder, "Content");

        if (!Directory.Exists(content))
        {
            throw new MusicTrackException($"the game has no Content folder at '{content}', so no track was read.");
        }

        string? path = Directory
            .EnumerateFiles(Path.Combine(content, "Sound"), name + ".uasset", SearchOption.AllDirectories)
            .FirstOrDefault();

        if (path is null)
        {
            throw new MusicTrackException($"there is no track named '{name}' under Content/Sound, so nothing was read.");
        }

        byte[] bytes = File.ReadAllBytes(path);
        ReadOnlySpan<byte> body = bytes;
        int at = body.IndexOf(Riff);

        if (at < 0)
        {
            throw new MusicTrackException($"'{name}.uasset' holds no RIFF header, so this build cannot tell what its audio is.");
        }

        // The WAV header of this game: RIFF, size, WAVE, fmt, size, format, channels,
        // rate, bytes per second, block align, bits, then the data chunk and its size.
        long declared = body[(at + 36)..].StartsWith(System.Text.Encoding.ASCII.GetBytes("data"))
            ? BitConverter.ToInt32(body[(at + 40)..(at + 44)])
            : 0;

        int channels = BitConverter.ToInt16(body[(at + 22)..(at + 24)]);
        int rate = BitConverter.ToInt32(body[(at + 24)..(at + 28)]);
        int bits = BitConverter.ToInt16(body[(at + 34)..(at + 36)]);
        long payloadStart = at + 44;
        long stored = bytes.Length - payloadStart;

        (double entropy, double zeros) = Measure(body[(int)payloadStart..]);
        bool ogg = body.IndexOf(Ogg) >= 0;
        (double duration, double samples) = Row(path);

        string why = ogg
            ? $"'{name}.uasset' holds an Ogg stream."
            : $"'{name}.uasset' holds compressed audio: the WAV header inside it declares {declared} bytes of {bits}-bit, {channels}-channel PCM at {rate} Hz, and the package stores {stored} bytes at {entropy:0.00} bits per byte with {zeros:0.00}% zeros. This build cannot decode or encode that audio, and a new track of another length would move the sizes and offsets around it. So no byte is replaced.";

        return new MusicTrack(
            name,
            path,
            bytes.Length,
            at,
            rate,
            channels,
            bits,
            duration,
            samples,
            declared,
            stored,
            entropy,
            zeros,
            ogg,
            CanReplace: false,
            why);
    }

    /// <summary>Every replacement is refused: the audio cannot be encoded by this build.</summary>
    public static MusicTrack Replace(string gameFolder, string name, string source)
    {
        MusicTrack track = Read(gameFolder, name);

        if (!File.Exists(source))
        {
            throw new MusicTrackException($"there is no file at '{source}', so nothing was replaced.");
        }

        throw new MusicTrackException(track.Why);
    }

    /// <summary>The duration and the sample count of the row, when they can be read.</summary>
    private static (double Duration, double Samples) Row(string path)
    {
        try
        {
            var package = new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None);

            foreach (NormalExport export in package.Exports.OfType<NormalExport>())
            {
                double duration = 0;
                double samples = 0;

                foreach (PropertyData property in export.Data ?? new List<PropertyData>())
                {
                    string field = property.Name.ToString();

                    if (property is FloatPropertyData number && field.StartsWith("Duration", StringComparison.Ordinal)) duration = number.Value;
                    else if (property is FloatPropertyData count && field.StartsWith("TotalSamples", StringComparison.Ordinal)) samples = count.Value;
                    else if (property is IntPropertyData whole && field.StartsWith("TotalSamples", StringComparison.Ordinal)) samples = whole.Value;
                }

                if (duration > 0 || samples > 0) return (duration, samples);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return (0, 0);
        }

        return (0, 0);
    }

    /// <summary>How evenly the stored bytes fall over 256 values, and how many are zero.</summary>
    private static (double Entropy, double ZeroShare) Measure(ReadOnlySpan<byte> payload)
    {
        if (payload.Length == 0) return (0, 0);

        var counts = new int[256];
        int zeros = 0;

        foreach (byte value in payload)
        {
            counts[value]++;
            if (value == 0) zeros++;
        }

        double entropy = 0;

        foreach (int count in counts)
        {
            if (count == 0) continue;

            double share = (double)count / payload.Length;
            entropy -= share * Math.Log2(share);
        }

        return (entropy, zeros * 100.0 / payload.Length);
    }
}
