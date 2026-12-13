using Cvr.Core.Art;

namespace Cvr.Server;

/// <summary>
/// The game's PaperFlipbooks: their frames and run lengths, and whether the pixels
/// behind a frame can be read. This is phase 51 of the roadmap: the frames are read,
/// the pixels are not, and the view draws no box in their place.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>The names of every flipbook, and one flipbook when a name is given.</summary>
    public object FlipbookList(string? name)
    {
        string game = RequireGame();

        try
        {
            IReadOnlyList<string> names = Flipbooks.Names(game);

            if (string.IsNullOrWhiteSpace(name))
            {
                return new
                {
                    game,
                    names,
                    book = (object?)null,
                    note = names.Count == 0 ? "This game holds no FB_* package, so there is no flipbook to show." : "Pick a flipbook to see its frames.",
                };
            }

            return new { game, names, book = Flipbooks.Read(game, name), note = string.Empty };
        }
        catch (FlipbookException error)
        {
            throw new SessionException("flipbook_unreadable", error.Message);
        }
    }
}
