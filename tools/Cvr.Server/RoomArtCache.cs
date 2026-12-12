using System.Diagnostics;
using Cvr.Core.Art;

namespace Cvr.Server;

/// <summary>One room in the cache: what was read, how long it took, and how much text it holds.</summary>
public sealed record RoomArtEntry(RoomArtReport Report, long Bytes, int Milliseconds, bool Cached);

/// <summary>
/// Art and actors are read once per room and kept. The page asks for the rooms it
/// draws, so a pan or a zoom does not read a package again. The size in bytes is
/// the base64 text the server holds, which is what the response carries.
/// </summary>
public sealed class RoomArtCache
{
    private readonly Dictionary<string, RoomArtEntry> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _rooms.Count;
            }
        }
    }

    public long Bytes
    {
        get
        {
            lock (_gate)
            {
                return _rooms.Values.Sum(entry => entry.Bytes);
            }
        }
    }

    /// <summary>
    /// The room from the cache, or read from the game folder on the first ask. One
    /// read runs at a time: the package reader keeps its file open, so two asks for
    /// the same room would lock each other out. A second ask waits and then finds
    /// the room in the cache.
    /// </summary>
    public RoomArtEntry Get(string room, string gameFolder)
    {
        lock (_gate)
        {
            if (_rooms.TryGetValue(room, out RoomArtEntry? known))
            {
                return known with { Cached = true };
            }

            var watch = Stopwatch.StartNew();
            RoomArtReport report = RoomArt.Read(room, gameFolder);
            watch.Stop();

            long bytes = report.Layers.Where(layer => layer.Image is not null).Sum(layer => (long)layer.Image!.Length)
                + report.Sprites.Where(sprite => sprite.Image is not null).Sum(sprite => (long)sprite.Image!.Length);
            var entry = new RoomArtEntry(report, bytes, (int)watch.ElapsedMilliseconds, false);

            _rooms[room] = entry;

            return entry;
        }
    }

    /// <summary>Forget one room, so the next ask reads it again.</summary>
    public void Remove(string room)
    {
        lock (_gate)
        {
            _rooms.Remove(room);
        }
    }

    /// <summary>Forget every room, for a new game folder.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _rooms.Clear();
        }
    }

    /// <summary>What the cache holds, for the page and for a measurement.</summary>
    public object State()
    {
        lock (_gate)
        {
            return new
            {
                entries = _rooms.Count,
                bytes = _rooms.Values.Sum(entry => entry.Bytes),
                rooms = _rooms.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            };
        }
    }
}
