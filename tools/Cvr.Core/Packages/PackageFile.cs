using UAssetAPI;
using UAssetAPI.UnrealTypes;

namespace Cvr.Core.Packages;

/// <summary>
/// Opens a cooked package. Windows can lock a file for a moment, by a virus scanner
/// or by another reader that is still letting go, so a read tries again a few times
/// before it fails. A read that still fails says the file stayed locked.
/// </summary>
public static class PackageFile
{
    /// <summary>Open a package for reading, with a short retry on a locked file.</summary>
    public static UAsset Open(string path) =>
        Retry(() => new UAsset(path, EngineVersion.VER_UE5_4, null, CustomSerializationFlags.None), path);

    /// <summary>Run one read, retrying while the operating system reports the file in use.</summary>
    public static T Retry<T>(Func<T> read, string path)
    {
        IOException? last = null;

        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                return read();
            }
            catch (FileNotFoundException)
            {
                // A file that is not there will not appear in a second.
                throw;
            }
            catch (DirectoryNotFoundException)
            {
                throw;
            }
            catch (IOException error)
            {
                last = error;
                Thread.Sleep(120);
            }
        }

        throw new IOException($"'{path}' stayed locked for about a second, so it could not be read: {last?.Message}", last);
    }
}
