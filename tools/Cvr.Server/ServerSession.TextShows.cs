using Cvr.Core.Text;

namespace Cvr.Server;

/// <summary>
/// Where one text shows: the widget packages that name its key, and the rich-text
/// tables. This is phase 54 of the roadmap; nothing here writes.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The key, its text, the widgets that name it and the rich-text tables.</summary>
    public object WhereTextShows(string? key)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(key))
        {
            throw new SessionException("text_show_missing", "a key is needed, for example MenuText_Save.", 400);
        }

        try
        {
            return TextShows.Look(game, key);
        }
        catch (TextShowException error)
        {
            throw new SessionException("text_show_unreadable", error.Message);
        }
    }
}
