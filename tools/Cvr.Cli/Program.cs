using System.Reflection;
using System.Text.Json;
using Cvr.Core.Formats;
using Cvr.Core.Model;

namespace Cvr.Cli;

internal static class Program
{
    private const string ToolName = "cvr";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static int Main(string[] args)
    {
        if (args.Length == 0) return Usage(2);

        return args[0] switch
        {
            "--version" or "-v" => Version(),
            "--help" or "-h" or "help" => Usage(0),
            "layout" => LayoutCommand(args[1..]),
            _ => Unknown(args[0]),
        };
    }

    private static int Version()
    {
        var attribute = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        string text = attribute?.InformationalVersion ?? "0.0.0";
        int build = text.IndexOf('+', StringComparison.Ordinal);
        Console.WriteLine($"{ToolName} {(build < 0 ? text : text[..build])}");
        return 0;
    }

    private static int LayoutCommand(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine($"{ToolName}: layout needs a subcommand: info");
            return Usage(2);
        }

        if (!string.Equals(args[0], "info", StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"{ToolName}: unknown layout subcommand '{args[0]}'. Use: layout info <file.cvr>");
            return 2;
        }

        bool json = args.Contains("--json", StringComparer.Ordinal);
        string[] operands = args[1..].Where(argument => !string.Equals(argument, "--json", StringComparison.Ordinal)).ToArray();

        if (operands.Length != 1)
        {
            Console.Error.WriteLine($"{ToolName}: layout info takes exactly one file.");
            return Usage(2);
        }

        string path = operands[0];

        try
        {
            Layout layout = CvrLayoutReader.Read(path);
            if (json) PrintJson(layout);
            else PrintText(layout);
            return 0;
        }
        catch (LayoutFormatException error)
        {
            Console.Error.WriteLine($"{ToolName}: {error.Message}");
            return 1;
        }
        catch (FileNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such file: {path}");
            return 1;
        }
        catch (DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"{ToolName}: no such folder: {path}");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ToolName}: cannot read {path}: access denied");
            return 1;
        }
    }

    private static void PrintText(Layout layout)
    {
        Console.WriteLine($"file       : {Path.GetFullPath(layout.SourcePath)}");
        Console.WriteLine($"bytes      : {layout.ByteLength}");
        Console.WriteLine($"rooms      : {layout.RoomCount}");
        Console.WriteLine($"save rooms : {layout.SaveRoomCount}");
        Console.WriteLine($"areas      : {string.Join(", ", layout.Areas.Select(area => $"{area.Area} {area.Rooms}"))}");
        Console.WriteLine($"first room : {Place(layout.FirstRoom)}");
        Console.WriteLine($"last room  : {Place(layout.LastRoom)}");
        Console.WriteLine();
        Console.WriteLine("  offset  name                 x    z  save");
        foreach (Room room in layout.Rooms)
        {
            Console.WriteLine($"  {room.OffsetInFile,6}  {room.Name,-18} {room.X,4} {room.Z,4}  {(room.SaveRoom ? "save" : "-")}");
        }
    }

    private static void PrintJson(Layout layout)
    {
        var payload = new
        {
            file = Path.GetFullPath(layout.SourcePath),
            bytes = layout.ByteLength,
            rooms = layout.RoomCount,
            saveRooms = layout.SaveRoomCount,
            areas = layout.Areas.ToDictionary(area => area.Area, area => area.Rooms),
            firstRoom = Describe(layout.FirstRoom),
            lastRoom = Describe(layout.LastRoom),
            roomList = layout.Rooms.Select(room => new
            {
                name = room.Name,
                area = room.Area,
                x = room.X,
                z = room.Z,
                save = room.SaveRoom,
                offset = room.OffsetInFile,
            }),
        };

        Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
    }

    private static string Place(Room? room) => room is null ? "none" : $"{room.Name} at ({room.X}, {room.Z}){(room.SaveRoom ? ", save room" : string.Empty)}";

    private static object? Describe(Room? room) => room is null
        ? null
        : new { name = room.Name, x = room.X, z = room.Z, save = room.SaveRoom, offset = room.OffsetInFile };

    private static int Unknown(string command)
    {
        Console.Error.WriteLine($"{ToolName}: unknown command '{command}'.");
        return Usage(2);
    }

    private static int Usage(int exitCode)
    {
        TextWriter writer = exitCode == 0 ? Console.Out : Console.Error;
        writer.WriteLine($$"""
            {{ToolName}} - CVR Modding Toolkit

            Usage:
              {{ToolName}} --version
              {{ToolName}} layout info <file.cvr> [--json]

            Commands:
              layout info   read a run layout file and print its rooms

            Options:
              --json        print the layout as JSON
            """);
        return exitCode;
    }
}
