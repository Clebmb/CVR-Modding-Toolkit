using Cvr.Core.Library;
using Cvr.Core.Mods;

namespace Cvr.Server;

/// <summary>
/// The person's own shelves, and the undo of an install. It answers over the same
/// core the command line calls, so the page and the terminal cannot disagree.
/// </summary>
public sealed partial class ServerSession
{
    /// <summary>Every item on one shelf: packs, textures or scripts.</summary>
    public object Library(string? kind)
    {
        LibraryKind shelf = Shelf(kind);
        LibraryList list = On(() => ContentLibrary.List(ContentLibrary.RootOf(_state), shelf));

        return new
        {
            kind = ContentLibrary.Word(shelf),
            root = list.Root,
            count = list.Items.Count,
            files = list.Files,
            bytes = list.Bytes,
            items = list.Items,
            summary = $"{ContentLibrary.Word(shelf)} holds {list.Items.Count} item(s): {list.Files} file(s), {list.Bytes} bytes.",
        };
    }

    /// <summary>Open one item on a shelf.</summary>
    public object LibraryItem(string? kind, string? name)
    {
        LibraryKind shelf = Shelf(kind);
        LibraryItemReport report = On(() => ContentLibrary.Inspect(ContentLibrary.RootOf(_state), shelf, name ?? string.Empty));

        return new
        {
            kind = ContentLibrary.Word(shelf),
            item = report.Item,
            files = report.Files,
            text = report.Text,
            textName = report.TextName,
        };
    }

    /// <summary>Copy a file or a folder onto a shelf.</summary>
    public object LibraryAdd(string? kind, string? path)
    {
        LibraryKind shelf = Shelf(kind);

        if (string.IsNullOrWhiteSpace(path))
        {
            throw new SessionException("library_path_missing", "a file or folder path is needed.", 400);
        }

        LibraryAddResult result = On(() => ContentLibrary.Add(ContentLibrary.RootOf(_state), shelf, path));

        return new
        {
            kind = ContentLibrary.Word(shelf),
            item = result.Item,
            from = result.From,
            summary = result.Summary,
            listing = Library(ContentLibrary.Word(shelf)),
        };
    }

    /// <summary>Take one item off a shelf, keeping a copy in <c>.removed</c>.</summary>
    public object LibraryRemove(string? kind, string? name)
    {
        LibraryKind shelf = Shelf(kind);

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new SessionException("library_name_missing", "name the thing to remove.", 400);
        }

        LibraryRemoveResult result = On(() => ContentLibrary.Remove(ContentLibrary.RootOf(_state), shelf, name));

        return new
        {
            kind = ContentLibrary.Word(shelf),
            name = result.Name,
            keptAt = result.KeptAt,
            summary = result.Summary,
            listing = Library(ContentLibrary.Word(shelf)),
        };
    }

    /// <summary>Undo one install in one step, with the file count and bytes before and after.</summary>
    public object UndoMod(string? name)
    {
        string game = RequireGame();

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new SessionException("mod_name_missing", "name the mod to undo.", 400);
        }

        ModUndoReport report = ModInstall.Undo(game, name);

        return new
        {
            game = report.GameFolder,
            name = report.Name,
            restored = report.FilesRestored,
            removed = report.FilesRemoved,
            filesBefore = report.FilesBefore,
            bytesBefore = report.BytesBefore,
            filesAfter = report.FilesAfter,
            bytesAfter = report.BytesAfter,
            changes = report.Changes,
            summary = report.Summary(),
            mods = Mods(),
        };
    }

    /// <summary>Where the shelves live on this machine.</summary>
    public string ContentRoot => ContentLibrary.RootOf(_state);

    private static LibraryKind Shelf(string? kind) => ContentLibrary.Parse(kind);

    /// <summary>Run one shelf call and turn its plain reason into an answer the page can show.</summary>
    private static T On<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (LibraryException error)
        {
            throw new SessionException("library_bad", error.Message, 400);
        }
    }
}
