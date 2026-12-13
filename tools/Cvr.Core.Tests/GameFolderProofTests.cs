using System.Security.Cryptography;
using Cvr.Core.Deploy;
using Cvr.Core.Mods;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The one-file proof on the installed game: a new file is put in its pak folder, backed
/// up, removed, and put back from the backup. The five packages beside it must have the
/// same bytes afterwards, and the new file is removed again at the end, so the folder is
/// exactly as it was found. It runs only when <c>CVR_PROOF_GAMES=1</c> is set.
/// </summary>
public sealed class GameFolderProofTests : IDisposable
{
    private const string Relative = "CVR/Content/Paks/~~toolkit-backup-test.txt";

    private readonly string _backup = Path.Combine(Path.GetTempPath(), "cvr-games-proof-" + Guid.NewGuid().ToString("n"));

    private static string Games => Environment.GetEnvironmentVariable("CVR_GAMES") ?? @"C:\Games\CVR";

    private static bool Asked => Environment.GetEnvironmentVariable("CVR_PROOF_GAMES") is "1";

    [Fact]
    public void One_file_goes_in_comes_out_and_the_package_folder_is_unchanged()
    {
        if (!Asked || !Directory.Exists(Path.Combine(Games, "CVR", "Content", "Paks"))) return;

        string paks = Path.Combine(Games, "CVR", "Content", "Paks");
        Dictionary<string, string> before = Prints(paks);
        byte[] mine = "a toolkit backup test file"u8.ToArray();
        string target = Path.Combine(Games, Relative.Replace('/', Path.DirectorySeparatorChar));

        // One new file in the folder, and nothing else.
        File.WriteAllBytes(target, mine);

        try
        {
            BackupResult saved = GameBackup.Save(Games, _backup, new[] { Relative });
            Assert.Equal(1, saved.Files);
            Assert.Equal(mine.Length, saved.Bytes);

            File.Delete(target);
            Assert.False(File.Exists(target));

            RestoreResult restored = GameBackup.Restore(Games, _backup);

            Assert.Equal(1, restored.Restored);
            Assert.Equal(0, restored.Missing);
            Assert.True(File.Exists(target));
            Assert.Equal(mine, File.ReadAllBytes(target));
            Assert.Equal(ModPack.Hash(mine), ModPack.Hash(File.ReadAllBytes(target)));

            // The new file goes away, and the five packages beside it hold the same
            // bytes as before.
            File.Delete(target);
            Dictionary<string, string> after = Prints(paks);
            Assert.Equal(before.Keys.OrderBy(name => name, StringComparer.Ordinal), after.Keys.OrderBy(name => name, StringComparer.Ordinal));

            foreach (var pair in before) Assert.Equal(pair.Value, after[pair.Key]);
        }
        finally
        {
            // The folder is left as it was found.
            if (File.Exists(target)) File.Delete(target);
        }

        Dictionary<string, string> end = Prints(paks);
        Assert.Equal(before, end);
        Assert.False(File.Exists(target));
    }

    public void Dispose()
    {
        if (Directory.Exists(_backup)) Directory.Delete(_backup, true);
    }

    /// <summary>The name, size and hash of every file in a folder.</summary>
    private static Dictionary<string, string> Prints(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(folder, path).Replace('\\', '/'),
                path => $"{new FileInfo(path).Length}:{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant()}");
}
