using Cvr.Core.Art;
using SkiaSharp;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The tests that read the real game share one collection: a package reader keeps
/// its file open, so two of them cannot read the same room at once.
/// </summary>
[CollectionDefinition("Game copy", DisableParallelization = true)]
public sealed class GameCopyCollection
{
}

[Collection("Game copy")]
public sealed class RoomArtTests
{
    /// <summary>A small real PNG, so the extractor is tested on the format it reads.</summary>
    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.CornflowerBlue);
        }

        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    [Fact]
    public void A_png_inside_package_bytes_is_found_with_its_size()
    {
        byte[] png = Png(8, 4);
        byte[] package = new byte[png.Length + 512];
        Random.Shared.NextBytes(package);
        png.CopyTo(package, 197);

        PngImage? image = PngSource.Find(package);

        Assert.NotNull(image);
        Assert.Equal(8, image!.Width);
        Assert.Equal(4, image.Height);
        Assert.Equal(png, image.Bytes);
    }

    [Fact]
    public void Bytes_without_a_png_are_reported_absent_not_guessed()
    {
        byte[] package = new byte[4096];
        Random.Shared.NextBytes(package);

        Assert.Null(PngSource.Find(package));
    }

    [Fact]
    public void A_layer_says_it_is_ready_only_with_an_image()
    {
        var ready = new RoomArtLayer("BG1", "/Game/Level/DAC/DAC_000_BG1", "x.uasset", "ready", string.Empty, 688, 368, 2048, "AAAA");
        var missing = new RoomArtLayer("FG", "/Game/Level/DAC/DAC_000_FG", "x.uasset", "no-image", "the sheet is cooked", 0, 0, 0, null);

        Assert.True(ready.Ready);
        Assert.False(missing.Ready);
        Assert.Contains("688 × 368", ready.Describe(), StringComparison.Ordinal);
        Assert.Contains("cannot show — the sheet is cooked", missing.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The real proof needs a game copy. Set CVR_GAME to a game folder to run it;
    /// the numbers below are from game 0.5.1 on 12 December 2026.
    /// </summary>
    [Fact]
    public void Dac_000_lists_its_three_layers_and_sixteen_actors()
    {
        string? game = Environment.GetEnvironmentVariable("CVR_GAME");

        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(game))
        {
            return;
        }

        RoomArtReport report = RoomArt.Read("DAC_000", game);

        Assert.Equal("DAC_000", report.Room);
        Assert.Equal(new[] { "BG1", "BG2", "FG" }, report.Layers.Select(layer => layer.Name).ToArray());
        Assert.Equal(16, report.Actors.Count);
        Assert.True(report.Milliseconds >= 0);

        // The room's tile maps give the world the actors are placed in.
        RoomArtLayer background = report.Layers[0];

        Assert.Equal(2752, background.WorldWidth);
        Assert.Equal(1472, background.WorldHeight);

        // A layer either has an image or says why it has none. Nothing is guessed.
        foreach (RoomArtLayer layer in report.Layers)
        {
            if (layer.Ready)
            {
                Assert.NotNull(layer.Image);
                Assert.True(layer.Width > 0 && layer.Height > 0 && layer.Bytes > 0);
            }
            else
            {
                Assert.False(string.IsNullOrWhiteSpace(layer.Reason));
                Assert.Null(layer.Image);
            }
        }
    }

    [Fact]
    public void A_sprite_is_ready_only_with_an_image()
    {
        var ready = new ActorSprite("BP_FallingSpike_C", "/Game/Object/DamageTrap/FallingSpike/Texture/TEX_ChainLink", 6, 130, "AAAA", string.Empty);
        var none = new ActorSprite("BP_CandleLarge_DAC_C", string.Empty, 0, 0, null, "its textures are cooked");

        Assert.True(ready.Ready);
        Assert.False(none.Ready);
        Assert.Null(none.Image);
    }

    /// <summary>
    /// One class in DAC_018 keeps a real PNG, and no class in DAC_000 does. The
    /// numbers are from game 0.5.1 on 12 December 2026.
    /// </summary>
    [Fact]
    public void Dac_018_has_one_real_actor_image_and_dac_000_has_none()
    {
        string? game = Environment.GetEnvironmentVariable("CVR_GAME");

        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(game))
        {
            return;
        }

        RoomArtReport spikes = RoomArt.Read("DAC_018", game);
        ActorSprite spike = spikes.Sprites.Single(sprite => sprite.Class == "BP_FallingSpike_C");

        Assert.True(spike.Ready);
        Assert.Equal(6, spike.Width);
        Assert.Equal(130, spike.Height);
        Assert.EndsWith("TEX_ChainLink", spike.Texture, StringComparison.Ordinal);
        Assert.True(spikes.HasSprites);

        // The other classes say why they have no image.
        Assert.All(spikes.Sprites.Where(sprite => !sprite.Ready), sprite => Assert.False(string.IsNullOrWhiteSpace(sprite.Reason)));

        RoomArtReport chapel = RoomArt.Read("DAC_000", game);

        Assert.False(chapel.HasSprites);
        Assert.Equal(9, chapel.Sprites.Count);
        Assert.All(chapel.Sprites, sprite => Assert.Null(sprite.Image));
    }
}
