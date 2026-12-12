#include "CvrModdingLibrary.h"

#include "CvrModdingBridge.h"

#include "Editor.h"
#include "Engine/World.h"
#include "EngineUtils.h"
#include "FileHelpers.h"
#include "GameFramework/Actor.h"
#include "HAL/PlatformFileManager.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/FileHelper.h"
#include "Misc/PackageName.h"
#include "Misc/Paths.h"
#include "ScopedTransaction.h"
#include "Subsystems/AssetEditorSubsystem.h"
#include "UObject/Package.h"

#define LOCTEXT_NAMESPACE "CvrModding"

namespace
{
	/** The section of the project settings this plugin keeps its folder in. */
	const TCHAR* SettingsSection = TEXT("CvrModding");

	/** The key of the game folder inside that section. */
	const TCHAR* GameFolderKey = TEXT("GameFolder");

	/** A quoted argument, so a path with a space still arrives as one word. */
	FString Quoted(const FString& Value)
	{
		return FString::Printf(TEXT("\"%s\""), *Value);
	}

	/** Read one string field, or an empty string when the field is missing. */
	FString StringField(const TSharedPtr<FJsonObject>& Object, const TCHAR* Field)
	{
		FString Value;

		if (Object.IsValid())
		{
			Object->TryGetStringField(Field, Value);
		}

		return Value;
	}

	/** Read one number field, or zero when the field is missing. */
	double NumberField(const TSharedPtr<FJsonObject>& Object, const TCHAR* Field)
	{
		double Value = 0;

		if (Object.IsValid())
		{
			Object->TryGetNumberField(Field, Value);
		}

		return Value;
	}
}

FString UCvrModdingLibrary::GetGameFolder()
{
	FString Folder;

	if (GConfig != nullptr)
	{
		GConfig->GetString(SettingsSection, GameFolderKey, Folder, GEditorPerProjectIni);
	}

	if (Folder.IsEmpty())
	{
		Folder = FPlatformMisc::GetEnvironmentVariable(TEXT("CVR_GAME"));
	}

	if (Folder.IsEmpty())
	{
		// The project itself: the folder with CVR.uproject and Content/Level.
		Folder = FPaths::ConvertRelativePathToFull(FPaths::ProjectDir());
	}

	Folder.RemoveFromEnd(TEXT("/"));
	Folder.RemoveFromEnd(TEXT("\\"));

	return Folder;
}

void UCvrModdingLibrary::SetGameFolder(const FString& Folder)
{
	FString Clean = Folder.TrimStartAndEnd();

	Clean.RemoveFromEnd(TEXT("/"));
	Clean.RemoveFromEnd(TEXT("\\"));

	if (GConfig != nullptr)
	{
		GConfig->SetString(SettingsSection, GameFolderKey, *Clean, GEditorPerProjectIni);
		GConfig->Flush(false, GEditorPerProjectIni);
	}
}

bool UCvrModdingLibrary::ListLayouts(TArray<FCvrLayoutInfo>& OutLayouts, FString& OutError)
{
	OutLayouts.Reset();
	OutError.Reset();

	const FCvrBridgeResult Result = FCvrModdingBridge::Run(TEXT("layouts"), FString::Printf(TEXT("--game %s"), *Quoted(GetGameFolder())));

	if (!Result.bOk)
	{
		OutError = Result.Error;
		return false;
	}

	const TArray<TSharedPtr<FJsonValue>>* Layouts = nullptr;

	if (!Result.Json->TryGetArrayField(TEXT("layouts"), Layouts) || Layouts == nullptr)
	{
		OutError = TEXT("the toolkit answered without a layout list");
		return false;
	}

	for (const TSharedPtr<FJsonValue>& Value : *Layouts)
	{
		const TSharedPtr<FJsonObject> Object = Value.IsValid() ? Value->AsObject() : nullptr;

		if (!Object.IsValid())
		{
			continue;
		}

		FCvrLayoutInfo Info;
		Info.Name = StringField(Object, TEXT("name"));
		Info.Path = StringField(Object, TEXT("path"));
		Info.Rooms = static_cast<int32>(NumberField(Object, TEXT("rooms")));
		Info.SaveRooms = static_cast<int32>(NumberField(Object, TEXT("saveRooms")));
		Info.Bytes = static_cast<int64>(NumberField(Object, TEXT("bytes")));
		Info.Problem = StringField(Object, TEXT("problem"));

		OutLayouts.Add(Info);
	}

	return true;
}

bool UCvrModdingLibrary::ListRooms(const FString& LayoutPath, TArray<FCvrRoomInfo>& OutRooms, FString& OutError)
{
	OutRooms.Reset();
	OutError.Reset();

	if (LayoutPath.IsEmpty())
	{
		OutError = TEXT("name a layout file first");
		return false;
	}

	const FCvrBridgeResult Result = FCvrModdingBridge::Run(TEXT("rooms"), Quoted(LayoutPath));

	if (!Result.bOk)
	{
		OutError = Result.Error;
		return false;
	}

	const TSharedPtr<FJsonObject>* Layout = nullptr;

	if (!Result.Json->TryGetObjectField(TEXT("layout"), Layout) || Layout == nullptr || !Layout->IsValid())
	{
		OutError = TEXT("the toolkit answered without a layout");
		return false;
	}

	const TArray<TSharedPtr<FJsonValue>>* Rooms = nullptr;

	if (!(*Layout)->TryGetArrayField(TEXT("rooms"), Rooms) || Rooms == nullptr)
	{
		OutError = TEXT("the toolkit answered without a room list");
		return false;
	}

	for (const TSharedPtr<FJsonValue>& Value : *Rooms)
	{
		const TSharedPtr<FJsonObject> Object = Value.IsValid() ? Value->AsObject() : nullptr;

		if (!Object.IsValid())
		{
			continue;
		}

		FCvrRoomInfo Info;
		Info.Name = StringField(Object, TEXT("name"));
		Info.Area = StringField(Object, TEXT("area"));
		Info.X = static_cast<int32>(NumberField(Object, TEXT("x")));
		Info.Z = static_cast<int32>(NumberField(Object, TEXT("z")));

		bool bSave = false;
		Object->TryGetBoolField(TEXT("save"), bSave);
		Info.bSave = bSave;

		Info.Package = StringField(Object, TEXT("package"));

		OutRooms.Add(Info);
	}

	return true;
}

bool UCvrModdingLibrary::PackageFileOf(const FString& RoomName, FString& OutFile, FString& OutError)
{
	OutFile.Reset();
	OutError.Reset();

	if (RoomName.IsEmpty())
	{
		OutError = TEXT("name a room first, like DAC_000");
		return false;
	}

	const FCvrBridgeResult Result = FCvrModdingBridge::Run(
		TEXT("room-path"),
		FString::Printf(TEXT("--game %s --room %s"), *Quoted(GetGameFolder()), *Quoted(RoomName)));

	if (!Result.bOk)
	{
		OutError = Result.Error;
		return false;
	}

	OutFile = StringField(Result.Json, TEXT("package"));

	if (OutFile.IsEmpty())
	{
		OutError = TEXT("the toolkit gave no package path for this room");
		return false;
	}

	return true;
}

UWorld* UCvrModdingLibrary::LoadRoomWorld(const FString& RoomName, FString& OutError)
{
	FString File;

	if (!PackageFileOf(RoomName, File, OutError))
	{
		return nullptr;
	}

	if (!FPaths::FileExists(File))
	{
		OutError = FString::Printf(TEXT("no package at %s"), *File);
		return nullptr;
	}

	const FString PackageName = FPackageName::FilenameToLongPackageName(File);

	if (PackageName.IsEmpty() || PackageName.StartsWith(TEXT("/")) == false)
	{
		OutError = FString::Printf(
			TEXT("%s is not inside this Unreal project's Content folder. Point the plugin at the project (the source folder with CVR.uproject), not the cooked build."),
			*File);
		return nullptr;
	}

	UPackage* Package = LoadPackage(nullptr, *PackageName, LOAD_None);

	if (Package == nullptr)
	{
		OutError = FString::Printf(TEXT("the editor could not load %s"), *PackageName);
		return nullptr;
	}

	UWorld* World = UWorld::FindWorldInPackage(Package);

	if (World == nullptr)
	{
		OutError = FString::Printf(TEXT("%s holds no world"), *PackageName);
		return nullptr;
	}

	return World;
}

bool UCvrModdingLibrary::OpenRoom(const FString& RoomName, FString& OutPackagePath, FString& OutError)
{
	OutPackagePath.Reset();
	OutError.Reset();

	// The plugin asks the toolkit for the package, then opens it the way the
	// content browser does, so the level editor, the outliner and undo all work.
	FString File;

	if (!PackageFileOf(RoomName, File, OutError))
	{
		return false;
	}

	if (!FPaths::FileExists(File))
	{
		OutError = FString::Printf(TEXT("no package at %s"), *File);
		return false;
	}

	const FString PackageName = FPackageName::FilenameToLongPackageName(File);

	if (PackageName.IsEmpty())
	{
		OutError = FString::Printf(
			TEXT("%s is not inside this Unreal project's Content folder. Point the plugin at the project (the source folder with CVR.uproject), not the cooked build."),
			*File);
		return false;
	}

	UAssetEditorSubsystem* Assets = GEditor != nullptr ? GEditor->GetEditorSubsystem<UAssetEditorSubsystem>() : nullptr;

	if (Assets == nullptr)
	{
		OutError = TEXT("the editor has no asset editor subsystem");
		return false;
	}

	if (!Assets->OpenEditorForAsset(PackageName))
	{
		OutError = FString::Printf(TEXT("the editor did not open %s"), *PackageName);
		return false;
	}

	OutPackagePath = File;
	return true;
}

bool UCvrModdingLibrary::ListActors(const FString& RoomName, TArray<FCvrActorInfo>& OutActors, FString& OutError)
{
	OutActors.Reset();
	OutError.Reset();

	UWorld* World = LoadRoomWorld(RoomName, OutError);

	if (World == nullptr)
	{
		return false;
	}

	for (TActorIterator<AActor> It(World); It; ++It)
	{
		AActor* Actor = *It;

		if (Actor == nullptr)
		{
			continue;
		}

		FCvrActorInfo Info;
		Info.Name = Actor->GetActorNameOrLabel();
		Info.Class = Actor->GetClass() != nullptr ? Actor->GetClass()->GetName() : TEXT("unknown");
		Info.Location = Actor->GetActorLocation();
		Info.Rotation = Actor->GetActorRotation();

		OutActors.Add(Info);
	}

	return true;
}

bool UCvrModdingLibrary::FindActor(const FString& RoomName, const FString& ActorName, UWorld*& OutWorld, AActor*& OutActor, FString& OutError)
{
	OutWorld = nullptr;
	OutActor = nullptr;

	if (ActorName.IsEmpty())
	{
		OutError = TEXT("name an actor first");
		return false;
	}

	OutWorld = LoadRoomWorld(RoomName, OutError);

	if (OutWorld == nullptr)
	{
		return false;
	}

	for (TActorIterator<AActor> It(OutWorld); It; ++It)
	{
		AActor* Actor = *It;

		if (Actor == nullptr)
		{
			continue;
		}

		// The label is what the outliner shows; the object name is what the map holds.
		if (Actor->GetActorNameOrLabel() == ActorName || Actor->GetName() == ActorName)
		{
			OutActor = Actor;
			return true;
		}
	}

	OutError = FString::Printf(TEXT("no actor called %s in %s"), *ActorName, *RoomName);
	return false;
}

bool UCvrModdingLibrary::MoveActor(const FString& RoomName, const FString& ActorName, FVector NewLocation, FString& OutError)
{
	OutError.Reset();

	UWorld* World = nullptr;
	AActor* Actor = nullptr;

	if (!FindActor(RoomName, ActorName, World, Actor, OutError))
	{
		return false;
	}

	// One transaction, so one Ctrl+Z puts the actor back where it was.
	const FScopedTransaction Transaction(LOCTEXT("MoveActor", "CVR: move an actor"));

	Actor->Modify();
	Actor->SetActorLocation(NewLocation, /*bSweep*/ false, nullptr, ETeleportType::TeleportPhysics);
	World->MarkPackageDirty();

	return true;
}

FString UCvrModdingLibrary::HashOfFile(const FString& Path)
{
	TArray<uint8> Bytes;

	if (!FFileHelper::LoadFileToArray(Bytes, *Path))
	{
		return TEXT("unreadable");
	}

	// FNV-1a, 64 bits: short, stable and enough to say "the bytes changed".
	uint64 Hash = 1469598103934665603ull;

	for (const uint8 Byte : Bytes)
	{
		Hash ^= Byte;
		Hash *= 1099511628211ull;
	}

	return FString::Printf(TEXT("%016llx"), Hash);
}

bool UCvrModdingLibrary::SaveRoomPackage(const FString& RoomName, bool& bBytesChanged, FString& OutPath, FString& OutBeforeHash, FString& OutAfterHash, FString& OutError)
{
	bBytesChanged = false;
	OutPath.Reset();
	OutBeforeHash.Reset();
	OutAfterHash.Reset();
	OutError.Reset();

	FString File;

	if (!PackageFileOf(RoomName, File, OutError))
	{
		return false;
	}

	if (!FPaths::FileExists(File))
	{
		OutError = FString::Printf(TEXT("no package at %s"), *File);
		return false;
	}

	const FString PackageName = FPackageName::FilenameToLongPackageName(File);

	if (PackageName.IsEmpty())
	{
		OutError = FString::Printf(TEXT("%s is outside this project's Content folder"), *File);
		return false;
	}

	UPackage* Package = FindPackage(nullptr, *PackageName);

	if (Package == nullptr)
	{
		Package = LoadPackage(nullptr, *PackageName, LOAD_None);
	}

	if (Package == nullptr)
	{
		OutError = FString::Printf(TEXT("the editor could not load %s"), *PackageName);
		return false;
	}

	OutBeforeHash = HashOfFile(File);

	TArray<UPackage*> Packages;
	Packages.Add(Package);

	if (!UEditorLoadingAndSavingUtils::SavePackages(Packages, /*bOnlyDirty*/ false))
	{
		OutError = FString::Printf(TEXT("the editor did not save %s"), *PackageName);
		return false;
	}

	OutPath = File;
	OutAfterHash = HashOfFile(File);
	bBytesChanged = OutBeforeHash != OutAfterHash;

	return true;
}

bool UCvrModdingLibrary::MountMod(const FString& ModFolder, const FString& MountPoint, FString& OutError)
{
	OutError.Reset();

	if (ModFolder.IsEmpty() || MountPoint.IsEmpty())
	{
		OutError = TEXT("a mod folder and a mount point are both needed, like C:/work/mod and /CvrMod/");
		return false;
	}

	if (!MountPoint.EndsWith(TEXT("/")))
	{
		OutError = TEXT("a mount point ends with a slash, like /CvrMod/");
		return false;
	}

	const FString Root = FPaths::ConvertRelativePathToFull(ModFolder);

	if (!FPaths::DirectoryExists(Root))
	{
		OutError = FString::Printf(TEXT("no folder at %s"), *Root);
		return false;
	}

	FPackageName::RegisterMountPoint(MountPoint, Root);
	return true;
}

bool UCvrModdingLibrary::UnmountMod(const FString& MountPoint, FString& OutError)
{
	OutError.Reset();

	if (MountPoint.IsEmpty() || !MountPoint.EndsWith(TEXT("/")))
	{
		OutError = TEXT("a mount point ends with a slash, like /CvrMod/");
		return false;
	}

	FPackageName::UnRegisterMountPoint(MountPoint);
	return true;
}

#undef LOCTEXT_NAMESPACE
