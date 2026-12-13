using System.Text.Json;
using ModelContextProtocol;

namespace Cvr.Mcp;

/// <summary>
/// The one gate every writing tool passes through. It writes only inside the edit
/// folder, only when the caller says <c>confirm true</c>, and it records each write
/// in a log beside that folder, so a person can read what an agent changed and when.
/// </summary>
internal static class WriteGuard
{
    /// <summary>The name of the log, inside the edit folder.</summary>
    public const string LogName = ".cvr-audit.jsonl";

    /// <summary>
    /// The folder a write may land in: <c>CVR_EDIT_ROOT</c> when it is set, and the
    /// folder the server was started in otherwise.
    /// </summary>
    public static string EditRoot
    {
        get
        {
            string? set = Environment.GetEnvironmentVariable("CVR_EDIT_ROOT");

            return System.IO.Path.GetFullPath(string.IsNullOrWhiteSpace(set) ? Directory.GetCurrentDirectory() : set);
        }
    }

    /// <summary>The full path a write would land on.</summary>
    public static string Target(string path, string tool)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new McpException($"{tool} needs a path to write, and none was given.");
        }

        try
        {
            return System.IO.Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new McpException($"'{path}' is not a path this build can read: {error.Message}");
        }
    }

    /// <summary>
    /// Check one write before it happens. A write without <paramref name="confirm"/> is
    /// refused, and so is a write outside the edit folder; both refusals name the file and
    /// the folder, so the caller can act on the answer.
    /// </summary>
    public static string Check(string path, bool confirm, string tool)
    {
        string target = Target(path, tool);

        if (!confirm)
        {
            throw new McpException(
                $"{tool} writes '{target}' only with confirm true, and nothing was written. Call it again with confirm true when the change is the one you want.");
        }

        string root = EditRoot;

        if (!Inside(root, target))
        {
            throw new McpException(
                $"'{target}' is outside the edit folder '{root}', so nothing was written. Set CVR_EDIT_ROOT to the folder you want an agent to edit, and write there.");
        }

        return target;
    }

    /// <summary>Append one line to the log beside the edit folder, with the file, its size and its hash.</summary>
    public static void Record(string tool, string path, long bytes, string sha256)
    {
        string line = JsonSerializer.Serialize(new
        {
            at = DateTimeOffset.UtcNow.ToString("O"),
            tool,
            path = System.IO.Path.GetFullPath(path),
            bytes,
            sha256,
        });

        string log = System.IO.Path.Combine(EditRoot, LogName);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(log) ?? EditRoot);

        File.AppendAllText(log, line + Environment.NewLine);
    }

    /// <summary>True when a path is the folder or sits under it.</summary>
    public static bool Inside(string folder, string path)
    {
        string root = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(folder));
        string target = System.IO.Path.GetFullPath(path);

        return target.Equals(root, StringComparison.OrdinalIgnoreCase)
            || target.StartsWith(root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
