using UnrealBuildTool;

// The cookie-cutter build file for an editor-only plugin module. It needs the
// editor modules because it opens packages, moves actors in a transaction and
// adds a toolbar entry, which no runtime build has.
public class CvrModding : ModuleRules
{
	public CvrModding(ReadOnlyTargetRules Target) : base(Target)
	{
		PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;

		PublicDependencyModuleNames.AddRange(new string[]
		{
			"Core",
			"CoreUObject",
			"Engine",
			"Projects",
		});

		PrivateDependencyModuleNames.AddRange(new string[]
		{
			"Slate",
			"SlateCore",
			"InputCore",
			"UnrealEd",
			"EditorFramework",
			"EditorStyle",
			"ToolMenus",
			"ToolWidgets",
			"AssetTools",
			"Json",
			"JsonUtilities",
		});
	}
}
