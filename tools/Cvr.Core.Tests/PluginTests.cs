using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace Cvr.Core.Tests;

/// <summary>
/// The Unreal plugin is source in this repo and is not built on this machine, so
/// these tests check what a text check can prove: the descriptor is valid, the
/// files are there, the module names match, and the plugin asks the toolkit for
/// every rule instead of keeping a second copy of one.
/// </summary>
public sealed class PluginTests
{
    private static readonly string Root = FindRepoRoot();

    private static string FindRepoRoot()
    {
        string? folder = AppContext.BaseDirectory;

        while (folder is not null)
        {
            if (File.Exists(Path.Combine(folder, "Plugins", "CvrModding", "CvrModding.uplugin")))
            {
                return folder;
            }

            folder = Path.GetDirectoryName(folder);
        }

        throw new DirectoryNotFoundException("no repo root with Plugins/CvrModding above the test binary");
    }

    private static string Plugin(string relative) => Path.Combine(Root, "Plugins", "CvrModding", relative);

    private static string Source(string name) => Plugin(Path.Combine("Source", "CvrModding", name));

    [Fact]
    public void The_descriptor_names_one_editor_module_for_engine_5_4()
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Plugin("CvrModding.uplugin")));
        JsonElement root = document.RootElement;

        Assert.Equal(3, root.GetProperty("FileVersion").GetInt32());
        Assert.StartsWith("5.4", root.GetProperty("EngineVersion").GetString(), StringComparison.Ordinal);
        Assert.False(root.GetProperty("CanContainContent").GetBoolean());

        JsonElement modules = root.GetProperty("Modules");

        Assert.Equal(1, modules.GetArrayLength());

        JsonElement module = modules[0];

        Assert.Equal("CvrModding", module.GetProperty("Name").GetString());
        Assert.Equal("Editor", module.GetProperty("Type").GetString());
        Assert.Equal("PostEngineInit", module.GetProperty("LoadingPhase").GetString());
    }

    [Fact]
    public void Every_source_file_the_descriptor_needs_is_there()
    {
        string[] files =
        [
            Plugin(Path.Combine("Source", "CvrModding", "CvrModding.Build.cs")),
            Source("CvrModding.h"),
            Source("CvrModding.cpp"),
            Source("CvrModdingBridge.h"),
            Source("CvrModdingBridge.cpp"),
            Source("CvrModdingLibrary.h"),
            Source("CvrModdingLibrary.cpp"),
            Source("SCvrModdingPanel.h"),
            Source("SCvrModdingPanel.cpp"),
        ];

        foreach (string file in files)
        {
            Assert.True(File.Exists(file), $"missing {file}");
            Assert.True(new FileInfo(file).Length > 100, $"too small to be real: {file}");
        }
    }

    [Fact]
    public void The_build_rules_link_the_editor_modules_the_code_uses()
    {
        string build = File.ReadAllText(Plugin(Path.Combine("Source", "CvrModding", "CvrModding.Build.cs")));

        foreach (string module in new[] { "Core", "CoreUObject", "Engine", "UnrealEd", "Slate", "SlateCore", "ToolMenus", "Json", "JsonUtilities", "Projects" })
        {
            Assert.Contains($"\"{module}\"", build, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_library_offers_every_function_the_plugin_promises()
    {
        string header = File.ReadAllText(Source("CvrModdingLibrary.h"));

        foreach (string name in new[]
        {
            "ListLayouts",
            "ListRooms",
            "OpenRoom",
            "ListActors",
            "MoveActor",
            "SaveRoomPackage",
            "MountMod",
            "UnmountMod",
        })
        {
            Assert.Contains(name, header, StringComparison.Ordinal);
        }

        // Every one of them is callable from a Blueprint.
        int callable = header.Split("BlueprintCallable").Length - 1;

        Assert.True(callable >= 10, $"only {callable} BlueprintCallable functions in the header");
    }

    [Fact]
    public void The_plugin_asks_the_toolkit_for_layouts_rooms_and_packages()
    {
        string library = File.ReadAllText(Source("CvrModdingLibrary.cpp"));

        foreach (string verb in new[] { "layouts", "rooms", "room-path" })
        {
            Assert.Contains($"TEXT(\"{verb}\")", library, StringComparison.Ordinal);
        }

        // The room-to-package rule is not written in C++: the plugin asks for it.
        Assert.DoesNotContain("Transition.umap", library, StringComparison.Ordinal);
        Assert.DoesNotContain("FPaths::Combine", library, StringComparison.Ordinal);
    }

    [Fact]
    public void The_module_registers_one_menu_entry_and_one_tab()
    {
        string module = File.ReadAllText(Source("CvrModding.cpp"));

        Assert.Contains("CvrModdingPanel", module, StringComparison.Ordinal);
        Assert.Contains("LevelEditor.MainMenu.Window", module, StringComparison.Ordinal);
        Assert.Contains("CVR Modding", module, StringComparison.Ordinal);
        Assert.Contains("IMPLEMENT_MODULE", module, StringComparison.Ordinal);
    }

    [Fact]
    public void The_docs_say_the_plugin_is_not_compiled()
    {
        string plugin = File.ReadAllText(Path.Combine(Root, "docs", "PLUGIN.md"));

        Assert.Contains("not compiled", plugin, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(Path.Combine(Root, "docs", "LOADER.md")));
    }

    /// <summary>
    /// The toolkit answers the three editor verbs, which is what the plugin reads.
    /// Skipped when the command line is not built.
    /// </summary>
    [Fact]
    public void The_toolkit_answers_the_editor_verbs_for_a_game_folder()
    {
        string exe = Path.Combine(Root, "tools", "Cvr.Cli", "bin", "Debug", "net8.0", "cvr.exe");

        if (!File.Exists(exe))
        {
            return;
        }

        string root = Path.Combine(Path.GetTempPath(), "cvr-editor-cli", Guid.NewGuid().ToString("n"));
        string answer = Path.Combine(root, "answer.json");

        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Maps"));
            Directory.CreateDirectory(Path.Combine(root, "Content", "Level", "DAC"));
            Directory.CreateDirectory(Path.Combine(root, "Config"));
            File.Copy(TestData.Fixture("MAP_000.cvr"), Path.Combine(root, "Maps", "MAP_000.cvr"));
            File.WriteAllText(Path.Combine(root, "Config", "DefaultGame.ini"), "ProjectVersion=0.5.1.0\n");

            Run(exe, $"editor layouts --game \"{root}\" --out \"{answer}\"");

            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(answer)))
            {
                Assert.True(document.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal(1, document.RootElement.GetProperty("layouts").GetArrayLength());
                Assert.Equal(118, document.RootElement.GetProperty("layouts")[0].GetProperty("rooms").GetInt32());
            }

            Run(exe, $"editor rooms \"{Path.Combine(root, "Maps", "MAP_000.cvr")}\" --out \"{answer}\"");

            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(answer)))
            {
                JsonElement layout = document.RootElement.GetProperty("layout");

                Assert.Equal(118, layout.GetProperty("count").GetInt32());
                Assert.Equal(118, layout.GetProperty("rooms").GetArrayLength());
            }

            Run(exe, $"editor room-path --game \"{root}\" --room Transition_2 --out \"{answer}\"");

            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(answer)))
            {
                Assert.EndsWith(Path.Combine("Transition", "Transition.umap"), document.RootElement.GetProperty("package").GetString(), StringComparison.OrdinalIgnoreCase);
            }

            // A room name that is not one is refused with a code and a line.
            Run(exe, $"editor room-path --game \"{root}\" --room nope --out \"{answer}\"", 1);

            using (JsonDocument document = JsonDocument.Parse(File.ReadAllText(answer)))
            {
                Assert.False(document.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal("bad_request", document.RootElement.GetProperty("error").GetProperty("code").GetString());
            }
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // The system cleans the temp folder later.
            }
        }
    }

    private static void Run(string exe, string arguments, int expected = 0)
    {
        var start = new ProcessStartInfo(exe, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        using Process process = Process.Start(start) ?? throw new InvalidOperationException($"could not start {exe}");

        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();

        process.WaitForExit(60_000);

        Assert.True(expected == process.ExitCode, $"{arguments} exited {process.ExitCode}, wanted {expected}: {output} {error}");
    }
}
