#pragma once

#include "CoreMinimal.h"
#include "Modules/ModuleManager.h"

class FTabManager;
class SDockTab;

/**
 * The editor module. It adds an entry to the Window menu, called "CVR Modding",
 * which opens one panel. The panel calls the same functions a Blueprint calls, so
 * everything in the panel can be checked from a Blueprint too.
 */
class FCvrModdingModule : public IModuleInterface
{
public:
	virtual void StartupModule() override;
	virtual void ShutdownModule() override;

	/** The one tab this module owns. */
	static const FName PanelTabName;

private:
	/** Makes the tab. */
	TSharedRef<SDockTab> SpawnPanelTab(const FSpawnTabArgs& Args);

	/** Adds the Window menu entry. */
	void RegisterMenus();

	/** Reads the editor module, so the panel only exists in the editor. */
	FDelegateHandle MenuHandle;
};
