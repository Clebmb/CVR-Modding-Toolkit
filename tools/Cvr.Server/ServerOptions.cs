using Cvr.Core.Content;

namespace Cvr.Server;

/// <summary>What the server needs to start.</summary>
/// <param name="Registry">The 14 area codes and their colours.</param>
/// <param name="Pool">The base map, which fills in room sizes and doors.</param>
/// <param name="GameFolder">A game folder to connect at start, or null.</param>
/// <param name="UiFolder">Folder with the page: <c>index.html</c> and its files.</param>
/// <param name="Port">Port on 127.0.0.1. 0 picks a free one, which tests use.</param>
/// <param name="CacheFolder">Where the content index cache goes, or null for the user's cache folder.</param>
public sealed record ServerOptions(
    AreaRegistry Registry,
    RoomPool Pool,
    string? GameFolder,
    string UiFolder,
    int Port = 1747,
    string? CacheFolder = null);
