using Cvr.Core.Library;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The three shelves: packs, textures and art, and scripts. Every test works in a
/// temp folder, so the machine's own content is never touched.
/// </summary>
public sealed class LibraryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cvr-library-" + Guid.NewGuid().ToString("n"));

    public LibraryTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A temp folder left behind is not worth failing a test for.
        }
    }

    [Theory]
    [InlineData("packs", LibraryKind.Packs)]
    [InlineData("art", LibraryKind.Textures)]
    [InlineData("scripts", LibraryKind.Scripts)]
    public void A_shelf_name_is_read_back(string word, LibraryKind kind)
    {
        Assert.Equal(kind, ContentLibrary.Parse(word));
    }

    [Fact]
    public void A_word_that_is_not_a_shelf_is_refused_with_the_three_that_are()
    {
        LibraryException error = Assert.Throws<LibraryException>(() => ContentLibrary.Parse("spells"));

        Assert.Contains("packs, textures and scripts", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_shelf_lists_nothing_and_says_where_it_is()
    {
        LibraryList list = ContentLibrary.List(_root, LibraryKind.Textures);

        Assert.Empty(list.Items);
        Assert.Equal(0, list.Bytes);
        Assert.EndsWith("textures", list.Root, StringComparison.Ordinal);
    }

    [Fact]
    public void A_texture_added_is_listed_with_its_size_and_png_shape()
    {
        string source = Path.Combine(_root, "tile.png");
        File.WriteAllBytes(source, Png(64, 32));

        LibraryAddResult added = ContentLibrary.Add(_root, LibraryKind.Textures, source);
        LibraryList list = ContentLibrary.List(_root, LibraryKind.Textures);

        LibraryItem item = Assert.Single(list.Items);
        Assert.Equal("tile.png", item.Name);
        Assert.Equal(48, item.Bytes);
        Assert.Equal(1, item.Files);
        Assert.Equal("64×32 png", item.Note);
        Assert.Contains("1 file(s)", added.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_of_another_shelf_is_refused_and_nothing_is_copied()
    {
        string source = Path.Combine(_root, "notes.txt");
        File.WriteAllText(source, "hello");

        LibraryException error = Assert.Throws<LibraryException>(() => ContentLibrary.Add(_root, LibraryKind.Textures, source));

        Assert.Contains("is not a textures item", error.Message, StringComparison.Ordinal);
        Assert.Empty(ContentLibrary.List(_root, LibraryKind.Textures).Items);
    }

    [Fact]
    public void A_name_already_on_the_shelf_is_refused()
    {
        string source = Path.Combine(_root, "tile.png");
        File.WriteAllBytes(source, Png(8, 8));

        ContentLibrary.Add(_root, LibraryKind.Textures, source);

        LibraryException error = Assert.Throws<LibraryException>(() => ContentLibrary.Add(_root, LibraryKind.Textures, source));

        Assert.Contains("already holds 'tile.png'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_without_mod_json_is_not_a_content_pack()
    {
        string folder = Path.Combine(_root, "not-a-pack");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "readme.md"), "no manifest");

        LibraryException error = Assert.Throws<LibraryException>(() => ContentLibrary.Add(_root, LibraryKind.Packs, folder));

        Assert.Contains("has no mod.json", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_content_pack_lists_its_files_and_opens_its_manifest()
    {
        string folder = Pack("my-pack", "Cozy Room", "1.2.0");
        File.WriteAllText(Path.Combine(folder, "Maps", "COZY.cvr"), new string('x', 300));

        ContentLibrary.Add(_root, LibraryKind.Packs, folder);

        LibraryItem item = Assert.Single(ContentLibrary.List(_root, LibraryKind.Packs).Items);
        Assert.Equal(2, item.Files);
        Assert.Contains("pack Cozy Room 1.2.0", item.Note, StringComparison.Ordinal);

        LibraryItemReport report = ContentLibrary.Inspect(_root, LibraryKind.Packs, "my-pack");

        Assert.Equal(2, report.Files.Count);
        Assert.Equal("mod.json", report.TextName);
        Assert.Contains("\"name\": \"Cozy Room\"", report.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_script_added_is_listed_and_opens_by_name()
    {
        string source = Path.Combine(_root, "spawn.cs");
        File.WriteAllText(source, "// a hook mod\n");

        ContentLibrary.Add(_root, LibraryKind.Scripts, source);
        LibraryItemReport report = ContentLibrary.Inspect(_root, LibraryKind.Scripts, "spawn.cs");

        Assert.Equal("spawn.cs", report.Item.Name);
        Assert.Single(report.Files);
        Assert.Null(report.Text);
    }

    [Fact]
    public void A_remove_takes_the_item_off_the_shelf_and_keeps_a_copy()
    {
        string source = Path.Combine(_root, "tile.png");
        File.WriteAllBytes(source, Png(8, 8));
        ContentLibrary.Add(_root, LibraryKind.Textures, source);

        LibraryRemoveResult removed = ContentLibrary.Remove(_root, LibraryKind.Textures, "tile.png");

        Assert.Empty(ContentLibrary.List(_root, LibraryKind.Textures).Items);
        Assert.True(File.Exists(removed.KeptAt));
        Assert.Contains(".removed", removed.KeptAt, StringComparison.Ordinal);
    }

    [Fact]
    public void An_item_that_is_not_on_the_shelf_says_so()
    {
        LibraryException error = Assert.Throws<LibraryException>(() => ContentLibrary.Inspect(_root, LibraryKind.Scripts, "nothing.cs"));

        Assert.Contains("holds no 'nothing.cs'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A folder that is a content pack: a mod.json and a Maps folder.</summary>
    private string Pack(string name, string title, string version)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(folder, "Maps"));
        File.WriteAllText(
            Path.Combine(folder, "mod.json"),
            $$"""
            {
              "name": "{{title}}",
              "version": "{{version}}",
              "author": "tests",
              "description": "a test pack",
              "loadOrder": 0,
              "files": []
            }
            """);

        return folder;
    }

    /// <summary>A png header, for a size that can be read without an image library.</summary>
    private static byte[] Png(int width, int height)
    {
        var bytes = new List<byte> { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82 };
        bytes.AddRange(BitConverter.GetBytes(width).Reverse());
        bytes.AddRange(BitConverter.GetBytes(height).Reverse());
        bytes.AddRange(new byte[24]);

        return bytes.ToArray();
    }
}
