using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Cvr.Mcp;

/// <summary>The two prompts the roadmap names: plan a change, and audit a layout.</summary>
[McpServerPromptType]
public static class CvrPrompts
{
    [McpServerPrompt(Name = "plan_layout_change", Title = "Plan a layout change")]
    [Description("Work out the steps for a change to the castle layout before touching a file.")]
    public static string PlanLayoutChange(
        [Description("What the person wants to change, in their own words.")] string goal)
    {
        return $"""
            Plan a change to a Castlevania Remembrance layout. The person wants: {goal}

            Work in this order:
            1. Call layout_info on the layout to see the rooms, the areas and where they sit.
            2. Call layout_validate to see the problems that are already there, so you do not add to them.
            3. Call areas to get the area codes and their colours.
            4. Call layout_export, then edit the JSON project with the room tools: layout_move, layout_add,
               layout_duplicate, layout_remove and layout_save. Every one needs an --out path; write a new file,
               never edit the one you started from.
            5. Call layout_validate on the new project and read every finding. A door that opens into no room
               (DOOR_NO_ROOM) and two rooms on one cell (ROOM_OVERLAP) are errors: fix them before going on.
            6. Call layout_import with force false. If it refuses, fix the errors rather than forcing it.
            7. Call layout_diff on the project before and after, and show the person the list of rooms that changed.

            Rules: never write into the game folder unless the person names the file. Say which file each step wrote.
            """;
    }

    [McpServerPrompt(Name = "audit_layout", Title = "Audit a layout")]
    [Description("Read one layout and report what is wrong with it, and what is only odd.")]
    public static string AuditLayout(
        [Description("Path to a .cvr layout or a .json project. Leave empty to audit the last layout used.")] string path = "")
    {
        string target = string.IsNullOrWhiteSpace(path) ? "the layout in cvr://layout" : path;

        return $"""
            Audit {target} for Castlevania Remembrance.

            1. Call layout_info and layout_validate on it, and read cvr://format for the rules.
            2. If the game folder is known, call index_build once and then layout_validate with the game folder,
               so a room with no package shows up.
            3. Sort the findings: errors first (the game would break or lose a room), then warnings.
            4. For each error, name the room, the cell and the one thing that would fix it. For example, a
               DOOR_NO_ROOM error is fixed by moving the room so its door faces a room, not by deleting the door.
            5. Say plainly what is fine. Do not change any file: this audit is read only.
            """;
    }
}
