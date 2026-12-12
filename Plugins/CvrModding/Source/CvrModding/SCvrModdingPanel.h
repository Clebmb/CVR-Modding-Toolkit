#pragma once

#include "CoreMinimal.h"
#include "Widgets/SCompoundWidget.h"

class SEditableTextBox;
class SMultiLineEditableTextBox;

/**
 * The panel the Window menu opens. Every button calls the same Blueprint function
 * that a graph would call, and the answer is printed below, so a person can see
 * what each one did.
 */
class SCvrModdingPanel : public SCompoundWidget
{
public:
	SLATE_BEGIN_ARGS(SCvrModdingPanel) {}
	SLATE_END_ARGS()

	void Construct(const FArguments& InArgs);

private:
	/** Print one line in the answer box. */
	void Say(const FString& Line);

	FText GetLog() const { return Log; }

	FText GetFolder() const;
	FReply UseFolder();

	FReply ListLayouts();
	FReply ListRooms();
	FReply OpenRoom();
	FReply ListActors();
	FReply MoveActor();
	FReply SavePackage();
	FReply MountMod();
	FReply UnmountMod();

	TSharedPtr<SEditableTextBox> GameFolderBox;
	TSharedPtr<SEditableTextBox> LayoutBox;
	TSharedPtr<SEditableTextBox> RoomBox;
	TSharedPtr<SEditableTextBox> ActorBox;
	TSharedPtr<SEditableTextBox> ModBox;

	FText Log;
};
