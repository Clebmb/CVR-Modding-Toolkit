using Cvr.Core.Art;
using SkiaSharp;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The art of the source project: a texture there keeps the artist's PNG inside its package,
/// and these tests read that PNG, refuse a texture without one, and replace one in a copy.
/// The project comes from <c>CVR_GAME</c>, and the tests fail when it is not there.
/// </summary>
public sealed class TextureArtTests
{
    private static string Game =>
        Environment.GetEnvironmentVariable("CVR_GAME") ?? @"C:\Users\User\Documents\CVR";

    private const string Arrow = "Character/Enemy/BoneArcher/Texture/TEX_BoneArcher_Arrow.uasset";
    private const string Sheet = "Level/DAC/Tileset/Texture/TEX_Tileset_DAC.uasset";

    /// <summary>A small real PNG, so the reader is tested on the format it reads.</summary>
    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Magenta);
        }

        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }

    [Fact]
    public void The_source_project_lists_its_textures_and_says_which_keep_a_png()
    {
        IReadOnlyList<SourceTexture> textures = TextureArt.Scan(Game);

        Assert.True(textures.Count >= 700, $"only {textures.Count} textures were listed");
        Assert.True(textures.Count(texture => texture.HasPng) >= 20, "fewer than 20 textures kept a PNG");
        Assert.All(textures, texture => Assert.True(texture.Bytes > 0, $"{texture.RelativePath} has no size"));
        Assert.All(textures.Where(texture => texture.HasPng),
            texture => Assert.True(texture.Width > 0 && texture.Height > 0, $"{texture.RelativePath} has no size"));
        Assert.All(textures.Where(texture => !texture.HasPng),
            texture => Assert.True(texture.Width == 0 && texture.Height == 0, $"{texture.RelativePath} guessed a size"));
    }

    [Fact]
    public void A_texture_that_keeps_a_png_is_cut_at_its_size()
    {
        PngImage image = TextureArt.Read(Game, Arrow);

        Assert.Equal(32, image.Width);
        Assert.Equal(6, image.Height);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, image.Bytes.Take(4));
        Assert.True(image.Bytes.Length < 4096, $"{image.Bytes.Length} bytes for a 32 × 6 strip");
    }

    [Fact]
    public void A_texture_without_a_png_says_so_and_names_the_reason()
    {
        var error = Assert.Throws<InvalidDataException>(() => TextureArt.Read(Game, Sheet));

        Assert.Contains("keeps no PNG the editor saved", error.Message);
        Assert.Contains("Oodle Texture", error.Message);
    }

    [Fact]
    public void A_same_size_png_is_written_over_the_one_in_a_copy_and_read_back()
    {
        string folder = Path.Combine(Path.GetTempPath(), "cvr-art-" + Guid.NewGuid().ToString("N"));
        string output = Path.Combine(folder, "TEX_BoneArcher_Arrow.uasset");
        byte[] png = Png(32, 6);

        TextureReplaceResult result = TextureArt.Replace(Game, Arrow, png, output);

        Assert.True(result.Proven, result.Summary());
        Assert.Equal(32, result.Width);
        Assert.Equal(6, result.Height);
        Assert.True(File.Exists(output));
        Assert.Equal(result.BytesAfter, (int)new FileInfo(output).Length);
        Assert.Equal(png, PngSource.Find(File.ReadAllBytes(output))!.Bytes);

        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void A_png_of_another_size_is_refused_and_writes_nothing()
    {
        string folder = Path.Combine(Path.GetTempPath(), "cvr-art-" + Guid.NewGuid().ToString("N"));
        string output = Path.Combine(folder, "TEX_BoneArcher_Arrow.uasset");

        var error = Assert.Throws<InvalidDataException>(() => TextureArt.Replace(Game, Arrow, Png(16, 6), output));

        Assert.Contains("32 × 6", error.Message);
        Assert.Contains("16 × 6", error.Message);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void A_path_outside_content_is_refused()
    {
        Assert.Throws<ArgumentException>(() => TextureArt.Read(Game, "../../Saved/SaveGames/Data0.sav"));
    }

    [Fact]
    public void A_png_with_bytes_between_the_signature_and_its_first_chunk_is_still_found()
    {
        byte[] png = Png(8, 4);
        byte[] padded = [.. png.AsSpan(0, 8), 0x00, 0x01, 0x2A, .. png.AsSpan(8)];

        PngImage? image = PngSource.Find(padded);

        Assert.NotNull(image);
        Assert.Equal(8, image!.Width);
        Assert.Equal(4, image.Height);
        Assert.Equal(png, image.Bytes);
    }
}
