using System.Security.Cryptography;

namespace Cvr.Core.Editing;

/// <summary>The copy that was kept, and the hash of the bytes it holds.</summary>
public sealed record BackupRecord(string Path, string Sha256);

/// <summary>
/// Keeps the file that is about to be overwritten, at <c>&lt;path&gt;.bak</c>, and
/// reports the hash of what was there. Nothing is copied when no file exists yet.
/// </summary>
public static class FileBackup
{
    public static BackupRecord? Create(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path)) return null;

        string backup = path + ".bak";

        File.Copy(path, backup, overwrite: true);

        return new BackupRecord(backup, HashFile(backup));
    }

    public static string HashFile(string path) => HashBytes(File.ReadAllBytes(path));

    public static string HashBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
