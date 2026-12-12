#include "SCvrModdingPanel.h"

#include "CvrModdingBridge.h"
#include "CvrModdingLibrary.h"

#include "Widgets/Input/SButton.h"
#include "Widgets/Input/SEditableTextBox.h"
#include "Widgets/Input/SMultiLineEditableTextBox.h"
#include "Widgets/Layout/SBox.h"
#include "Widgets/SBoxPanel.h"
#include "Widgets/Text/STextBlock.h"

#define LOCTEXT_NAMESPACE "SCvrModdingPanel"

void SCvrModdingPanel::Construct(const FArguments& InArgs)
{
	const FString Folder = UCvrModdingLibrary::GetGameFolder();

	Log = FText::FromString(FString::Printf(
		TEXT("CVR Modding\n\ntoolkit: %s\nfolder:  %s\n\nLayouts, rooms and package paths come from the cvr toolkit. Everything else happens in the editor."),
		*FCvrModdingBridge::CoreExe(), *Folder));

	ChildSlot
	[
		SNew(SVerticalBox)

		+ SVerticalBox::Slot().AutoHeight().Padding(8)
		[
			SNew(STextBlock).Text(LOCTEXT("FolderLabel", "Game folder (the Unreal project, with Content/Level)"))
		]

		+ SVerticalBox::Slot().AutoHeight().Padding(8, 0)
		[
			SNew(SHorizontalBox)

			+ SHorizontalBox::Slot().FillWidth(1)
			[
				SNew(SEditableTextBox)
				.Text(FText::FromString(Folder))
				.OnTextCommitted_Lambda([this](const FText& Text, ETextCommit::Type) { UCvrModdingLibrary::SetGameFolder(Text.ToString()); })
				.Expose(GameFolderBox)
			]

			+ SHorizontalBox::Slot().AutoWidth().Padding(8, 0, 0, 0)
			[
				SNew(SButton).Text(LOCTEXT("Use", "Use this folder")).OnClicked(this, &SCvrModdingPanel::UseFolder)
			]
		]

		+ SVerticalBox::Slot().AutoHeight().Padding(8)
		[
			SNew(STextBlock).Text(LOCTEXT("LayoutLabel", "Layout file, room name and actor name"))
		]

		+ SVerticalBox::Slot().AutoHeight().Padding(8, 0)
		[
			SNew(SHorizontalBox)

			+ SHorizontalBox::Slot().FillWidth(2).Padding(0, 0, 4, 0)
			[
				SNew(SEditableTextBox)
				.HintText(LOCTEXT("LayoutHint", "C:/Users/You/Documents/CVR/Maps/MAP_000.cvr"))
				.Expose(LayoutBox)
			]

			+ SHorizontalBox::Slot().FillWidth(1).Padding(4, 0)
			[
				SNew(SEditableTextBox)
				.HintText(LOCTEXT("RoomHint", "DAC_000"))
				.Expose(RoomBox)
			]

			+ SHorizontalBox::Slot().FillWidth(1).Padding(4, 0, 0, 0)
			[
				SNew(SEditableTextBox)
				.HintText(LOCTEXT("ActorHint", "BP_CandleSmall_DAC_C_1"))
				.Expose(ActorBox)
			]
		]

		+ SVerticalBox::Slot().AutoHeight().Padding(8, 8, 8, 0)
		[
			SNew(SHorizontalBox)

			+ SHorizontalBox::Slot().AutoWidth().Padding(0, 0, 6, 0)
			[
				SNew(SButton).Text(LOCTEXT("Layouts", "List layouts")).OnClicked(this, &SCvrModdingPanel::ListLayouts)
			]

			+ SHorizontalBox::Slot().AutoWidth().Padding(0, 0, 6, 0)
			[
				SNew(SButton).Text(LOCTEXT("Rooms", "List rooms")).OnClicked(this, &SCvrModdingPanel::ListRooms)
			]

			+ SHorizontalBox::Slot().AutoWidth().Padding(0, 0, 6, 0)
			[
				SNew(SButton).Text(LOCTEXT("Open", "Open room")).OnClicked(this, &SCvrModdingPanel::OpenRoom)
			]

			+ SHorizontalBox::Slot().AutoWidth().Padding(0, 0, 6, 0)
			[
				SNew(SButton).Text(LOCTEXT("Actors", "List actors")).OnClicked(this, &SCvrModdingPanel::ListActors)
			]

			+ SHorizontalBox::Slot().AutoWidth().Padding(0, 0, 6, 0)
			[
				SNew(SButton).Text(LOCTEXT("Move", "Move actor +100 Z")).OnClicked(this, &SCvrModdingPanel::MoveActor)
			]

			+ SHorizontalBox::Slot().AutoWidth().Padding(0, 0, 6, 0)
			[
				SNew(SButton).Text(LOCTEXT("Save", "Save package")).OnClicked(this, &SCvrModdingPanel::SavePackage)
			]

			+ SHorizontalBox::Slot().AutoWidth().Padding(0, 0, 6, 0)
			[
				SNew(SButton).Text(LOCTEXT("Mount", "Mount mod")).OnClicked(this, &SCvrModdingPanel::MountMod)
			]

			+ SHorizontalBox::Slot().AutoWidth()
			[
				SNew(SButton).Text(LOCTEXT("Unmount", "Unmount")).OnClicked(this, &SCvrModdingPanel::UnmountMod)
			]
		]

		+ SVerticalBox::Slot().AutoHeight().Padding(8, 8, 8, 0)
		[
			SNew(SEditableTextBox)
			.HintText(LOCTEXT("ModHint", "C:/work/my-mod/Content (the folder to mount at /CvrMod/)"))
			.Expose(ModBox)
		]

		+ SVerticalBox::Slot().FillHeight(1).Padding(8)
		[
			SNew(SMultiLineEditableTextBox)
			.Text(this, &SCvrModdingPanel::GetLog)
			.IsReadOnly(true)
			.AutoWrapText(true)
		]
	];
}

void SCvrModdingPanel::Say(const FString& Line)
{
	Log = FText::FromString(Log.ToString() + TEXT("\n") + Line);
}

FReply SCvrModdingPanel::UseFolder()
{
	const FString Folder = GameFolderBox.IsValid() ? GameFolderBox->GetText().ToString() : FString();
	UCvrModdingLibrary::SetGameFolder(Folder);
	Say(FString::Printf(TEXT("folder: %s"), *UCvrModdingLibrary::GetGameFolder()));
	return FReply::Handled();
}

FReply SCvrModdingPanel::ListLayouts()
{
	TArray<FCvrLayoutInfo> Layouts;
	FString Error;

	if (!UCvrModdingLibrary::ListLayouts(Layouts, Error))
	{
		Say(FString::Printf(TEXT("List layouts failed: %s"), *Error));
		return FReply::Handled();
	}

	Say(FString::Printf(TEXT("%d layout(s) in %s"), Layouts.Num(), *UCvrModdingLibrary::GetGameFolder()));

	for (const FCvrLayoutInfo& Layout : Layouts)
	{
		Say(Layout.Problem.IsEmpty()
			? FString::Printf(TEXT("  %s: %d rooms, %d save, %lld bytes"), *Layout.Name, Layout.Rooms, Layout.SaveRooms, Layout.Bytes)
			: FString::Printf(TEXT("  %s: cannot read — %s"), *Layout.Name, *Layout.Problem));
	}

	return FReply::Handled();
}

FReply SCvrModdingPanel::ListRooms()
{
	TArray<FCvrRoomInfo> Rooms;
	FString Error;

	if (!UCvrModdingLibrary::ListRooms(LayoutBox.IsValid() ? LayoutBox->GetText().ToString() : FString(), Rooms, Error))
	{
		Say(FString::Printf(TEXT("List rooms failed: %s"), *Error));
		return FReply::Handled();
	}

	Say(FString::Printf(TEXT("%d room(s)"), Rooms.Num()));

	for (int32 Index = 0; Index < FMath::Min(Rooms.Num(), 12); ++Index)
	{
		const FCvrRoomInfo& Room = Rooms[Index];
		Say(FString::Printf(TEXT("  %s at %d,%d%s — %s%s"), *Room.Name, Room.X, Room.Z, Room.bSave ? TEXT(" save") : TEXT(""), *Room.Package, TEXT("")));
	}

	if (Rooms.Num() > 12)
	{
		Say(FString::Printf(TEXT("  … %d more"), Rooms.Num() - 12));
	}

	return FReply::Handled();
}

FReply SCvrModdingPanel::OpenRoom()
{
	FString Package;
	FString Error;

	if (!UCvrModdingLibrary::OpenRoom(RoomBox.IsValid() ? RoomBox->GetText().ToString() : FString(), Package, Error))
	{
		Say(FString::Printf(TEXT("Open room failed: %s"), *Error));
		return FReply::Handled();
	}

	Say(FString::Printf(TEXT("opened %s"), *Package));
	return FReply::Handled();
}

FReply SCvrModdingPanel::ListActors()
{
	TArray<FCvrActorInfo> Actors;
	FString Error;

	if (!UCvrModdingLibrary::ListActors(RoomBox.IsValid() ? RoomBox->GetText().ToString() : FString(), Actors, Error))
	{
		Say(FString::Printf(TEXT("List actors failed: %s"), *Error));
		return FReply::Handled();
	}

	Say(FString::Printf(TEXT("%d actor(s)"), Actors.Num()));

	for (int32 Index = 0; Index < FMath::Min(Actors.Num(), 12); ++Index)
	{
		const FCvrActorInfo& Actor = Actors[Index];
		Say(FString::Printf(TEXT("  %s %s at %s"), *Actor.Class, *Actor.Name, *Actor.Location.ToCompactString()));
	}

	return FReply::Handled();
}

FReply SCvrModdingPanel::MoveActor()
{
	const FString Room = RoomBox.IsValid() ? RoomBox->GetText().ToString() : FString();
	const FString Name = ActorBox.IsValid() ? ActorBox->GetText().ToString() : FString();

	TArray<FCvrActorInfo> Actors;
	FString Error;

	if (!UCvrModdingLibrary::ListActors(Room, Actors, Error))
	{
		Say(FString::Printf(TEXT("Move actor failed: %s"), *Error));
		return FReply::Handled();
	}

	const FCvrActorInfo* Found = Actors.FindByPredicate([&Name](const FCvrActorInfo& Actor) { return Actor.Name == Name; });

	if (Found == nullptr)
	{
		Say(FString::Printf(TEXT("Move actor failed: no actor called %s"), *Name));
		return FReply::Handled();
	}

	const FVector Target = Found->Location + FVector(0, 0, 100);

	if (!UCvrModdingLibrary::MoveActor(Room, Name, Target, Error))
	{
		Say(FString::Printf(TEXT("Move actor failed: %s"), *Error));
		return FReply::Handled();
	}

	Say(FString::Printf(TEXT("moved %s from %s to %s in one transaction"), *Name, *Found->Location.ToCompactString(), *Target.ToCompactString()));
	return FReply::Handled();
}

FReply SCvrModdingPanel::SavePackage()
{
	bool bChanged = false;
	FString Path;
	FString Before;
	FString After;
	FString Error;

	if (!UCvrModdingLibrary::SaveRoomPackage(RoomBox.IsValid() ? RoomBox->GetText().ToString() : FString(), bChanged, Path, Before, After, Error))
	{
		Say(FString::Printf(TEXT("Save package failed: %s"), *Error));
		return FReply::Handled();
	}

	Say(FString::Printf(TEXT("saved %s\n  before %s\n  after  %s\n  bytes changed: %s"),
		*Path, *Before, *After, bChanged ? TEXT("yes") : TEXT("no")));

	return FReply::Handled();
}

FReply SCvrModdingPanel::MountMod()
{
	const FString Folder = ModBox.IsValid() ? ModBox->GetText().ToString() : FString();
	FString Error;

	if (!UCvrModdingLibrary::MountMod(Folder, TEXT("/CvrMod/"), Error))
	{
		Say(FString::Printf(TEXT("Mount failed: %s"), *Error));
		return FReply::Handled();
	}

	Say(FString::Printf(TEXT("mounted %s at /CvrMod/"), *Folder));
	return FReply::Handled();
}

FReply SCvrModdingPanel::UnmountMod()
{
	FString Error;

	if (!UCvrModdingLibrary::UnmountMod(TEXT("/CvrMod/"), Error))
	{
		Say(FString::Printf(TEXT("Unmount failed: %s"), *Error));
		return FReply::Handled();
	}

	Say(TEXT("unmounted /CvrMod/"));
	return FReply::Handled();
}

#undef LOCTEXT_NAMESPACE
