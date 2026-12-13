using Cvr.Core.Audio;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The audio inside a music package: the real track, a cut copy, and the refusal that
/// says a replacement cannot be made.
/// </summary>
public sealed class MusicTrackTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-music-" + Guid.NewGuid().ToString("n"));

    private static string Game => Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    private static bool HasData => File.Exists(Path.Combine(Game, "Content", "Sound", "Music", "DOS_DarkChapel.uasset"));

    [Fact]
    public void The_track_declares_pcm_and_stores_compressed_audio()
    {
        if (!HasData) return;

        MusicTrack track = MusicTracks.Read(Game, "DOS_DarkChapel");

        Assert.Equal(13335456, track.Bytes);
        Assert.Equal(44100, track.SampleRate);
        Assert.Equal(2, track.Channels);
        Assert.Equal(18560000, track.DeclaredPcmBytes);
        Assert.True(track.StoredBytes < track.DeclaredPcmBytes);
        Assert.Equal(105.215416, track.Duration, 6);
        Assert.Equal(4640000, track.TotalSamples);

        // Not PCM: the bytes are spread evenly over all 256 values.
        Assert.True(track.Entropy > 7.9, $"entropy {track.Entropy}");
        Assert.True(track.ZeroShare < 1.0, $"zeros {track.ZeroShare}");
        Assert.False(track.HasOgg);
        Assert.False(track.CanReplace);
    }

    [Fact]
    public void The_refusal_names_the_two_sizes_and_the_reason()
    {
        if (!HasData) return;

        MusicTrack track = MusicTracks.Read(Game, "DOS_DarkChapel");

        Assert.Contains("holds compressed audio", track.Why, StringComparison.Ordinal);
        Assert.Contains("18560000 bytes", track.Why, StringComparison.Ordinal);
        Assert.Contains("cannot decode or encode that audio", track.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_replacement_is_refused_and_no_file_is_written()
    {
        if (!HasData) return;

        string source = Path.Combine(_root, "new.ogg");
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(source, new byte[] { 0x4f, 0x67, 0x67, 0x53 });

        MusicTrackException error = Assert.Throws<MusicTrackException>(() => MusicTracks.Replace(Game, "DOS_DarkChapel", source));

        Assert.Contains("no byte is replaced", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_replacement_with_no_file_is_refused_with_its_own_sentence()
    {
        if (!HasData) return;

        MusicTrackException error = Assert.Throws<MusicTrackException>(() => MusicTracks.Replace(Game, "DOS_DarkChapel", Path.Combine(_root, "missing.ogg")));

        Assert.Contains("there is no file at", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cut_copy_is_refused_because_it_holds_no_header()
    {
        if (!HasData) return;

        string game = Path.Combine(_root, "game");
        string folder = Path.Combine(game, "Content", "Sound", "Music");
        Directory.CreateDirectory(folder);

        byte[] original = File.ReadAllBytes(Path.Combine(Game, "Content", "Sound", "Music", "DOS_DarkChapel.uasset"));
        File.WriteAllBytes(Path.Combine(folder, "Cut.uasset"), original[..9000]);

        MusicTrackException error = Assert.Throws<MusicTrackException>(() => MusicTracks.Read(game, "Cut"));

        Assert.Contains("holds no RIFF header", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_track_that_is_not_there_is_refused_with_a_sentence()
    {
        if (!HasData) return;

        MusicTrackException error = Assert.Throws<MusicTrackException>(() => MusicTracks.Read(Game, "DOS_NoSuchTrack"));

        Assert.Contains("there is no track named 'DOS_NoSuchTrack'", error.Message, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
