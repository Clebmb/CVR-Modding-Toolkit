using Cvr.Core.Formats;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The game's own executable, read as a file: which DLLs it asks for, and by which names.
/// It asks no DLL for an Oodle name, which is what tells a linked-in Oodle from one shipped
/// beside it.
/// </summary>
public sealed class PeImportsGameFileTests
{
    private static string GameFolder => Environment.GetEnvironmentVariable("CVR_GAMES") ?? @"C:\Games\CVR";

    private static string ExePath => Path.Combine(GameFolder, "CVR", "Binaries", "Win64", "CVR-Win64-Shipping.exe");

    [Fact]
    public void The_game_exe_imports_no_oodle_library()
    {
        Assert.True(File.Exists(ExePath), $"there is no executable at '{ExePath}', so this test cannot read the game's own imports.");

        PeImportReport report = PeImports.Read(ExePath);

        Assert.True(report.Is64Bit);
        Assert.True(report.Imports.Count > 100, $"the test found only {report.Imports.Count} imports, which is too few to trust.");
        Assert.Contains("kernel32.dll", report.Libraries, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(report.Libraries, library => library.Contains("oo2core", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(report.Imports, import => import.Name.Contains("oodle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_file_that_is_not_an_executable_is_refused()
    {
        byte[] text = "this is not an executable"u8.ToArray();

        Assert.Throws<InvalidDataException>(() => PeImports.Read(text, "not-an-exe"));
    }
}
