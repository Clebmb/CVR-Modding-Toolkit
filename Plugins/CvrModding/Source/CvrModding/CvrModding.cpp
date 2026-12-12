#include "CvrModding.h"

#include "SCvrModdingPanel.h"

#include "Framework/Docking/TabManager.h"
#include "Styling/AppStyle.h"
#include "ToolMenus.h"
#include "Widgets/Docking/SDockTab.h"

#define LOCTEXT_NAMESPACE "FCvrModdingModule"

const FName FCvrModdingModule::PanelTabName(TEXT("CvrModdingPanel"));

IMPLEMENT_MODULE(FCvrModdingModule, CvrModding)

void FCvrModdingModule::StartupModule()
{
	FGlobalTabmanager::Get()
		->RegisterNomadTabSpawner(PanelTabName, FOnSpawnTab::CreateRaw(this, &FCvrModdingModule::SpawnPanelTab))
		.SetDisplayName(LOCTEXT("TabTitle", "CVR Modding"))
		.SetTooltipText(LOCTEXT("TabTip", "Layouts, rooms, actors and mod folders for CastleVania Remembrance"))
		.SetMenuType(ETabSpawnerMenuType::Hidden);

	UToolMenus::RegisterStartupCallback(FSimpleMulticastDelegate::FDelegate::CreateRaw(this, &FCvrModdingModule::RegisterMenus));
}

void FCvrModdingModule::ShutdownModule()
{
	UToolMenus::UnRegisterStartupCallback(this);
	FGlobalTabmanager::Get()->UnregisterNomadTabSpawner(PanelTabName);
}

TSharedRef<SDockTab> FCvrModdingModule::SpawnPanelTab(const FSpawnTabArgs& Args)
{
	return SNew(SDockTab)
		.TabRole(ETabRole::NomadTab)
		[
			SNew(SCvrModdingPanel)
		];
}

void FCvrModdingModule::RegisterMenus()
{
	// One entry in the Window menu. The panel is a nomad tab, so it can be docked
	// anywhere and the editor remembers where it was.
	const FToolMenuOwnerScoped OwnerScoped(TEXT("CvrModding"));

	UToolMenu* Menu = UToolMenus::Get()->ExtendMenu(TEXT("LevelEditor.MainMenu.Window"));

	if (Menu == nullptr)
	{
		return;
	}

	FToolMenuSection& Section = Menu->FindOrAddSection(TEXT("WindowLayout"));

	Section.AddMenuEntry(
		TEXT("CvrModding.OpenPanel"),
		LOCTEXT("MenuLabel", "CVR Modding"),
		LOCTEXT("MenuTip", "Open the CVR Modding panel"),
		FSlateIcon(FAppStyle::GetAppStyleSetName(), "Icons.Adjust"),
		FUIAction(FExecuteAction::CreateLambda([]()
		{
			FGlobalTabmanager::Get()->TryInvokeTab(FCvrModdingModule::PanelTabName);
		})));
}

#undef LOCTEXT_NAMESPACE
