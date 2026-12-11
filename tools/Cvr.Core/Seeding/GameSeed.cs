using System.Security.Cryptography;
using System.Text;

namespace Cvr.Core.Seeding;

/// <summary>
/// The seed rule from <c>BP_RandoManager</c>. Every random stream in that
/// blueprint is seeded from text, never from a number the player types:
/// <c>FL_Global.HashStringForMd5</c> runs the text through MD5 and takes the
/// first four digest bytes, most significant first, as a signed 32-bit number.
/// The two seed texts are the current layout file name, and that file name with
/// the name of the room being loaded appended to it.
/// </summary>
public static class GameSeed
{
    /// <summary>
    /// The seed for one stream: <c>BytesToInteger(Md5(Utf8(text)), 0, int.MaxValue)</c>.
    /// </summary>
    /// <remarks>
    /// <c>BytesToInteger</c> is <c>ULowEntryExtendedStandardLibrary::BytesToInteger</c>,
    /// which reads the array as a big-endian integer. The blueprint passes a
    /// length of <c>int.MaxValue</c>, so the call uses the digest's first four
    /// bytes and the remaining twelve are shifted out. The result can be negative.
    /// </remarks>
    public static int FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        byte[] digest = MD5.HashData(Encoding.UTF8.GetBytes(text));

        return (digest[0] << 24) | (digest[1] << 16) | (digest[2] << 8) | digest[3];
    }

    /// <summary>The seed text for one room load: the layout file name, then the room name, with no separator.</summary>
    public static string RoomText(string layoutFile, string roomName)
    {
        ArgumentNullException.ThrowIfNull(layoutFile);
        ArgumentNullException.ThrowIfNull(roomName);

        return layoutFile + roomName;
    }
}
