#pragma once

#include "CoreMinimal.h"
#include "Kismet/BlueprintFunctionLibrary.h"
#include "CvrModdingLibrary.generated.h"

class AActor;
class UWorld;

/** One layout in the game folder's Maps folder. */
USTRUCT(BlueprintType)
struct FCvrLayoutInfo
{
	GENERATED_BODY()

	/** File name, such as MAP_000.cvr. */
	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FString Name;

	/** Full path of the file. */
	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FString Path;

	/** Rooms in the file. */
	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	int32 Rooms = 0;

	/** Rooms with the save flag. */
	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	int32 SaveRooms = 0;

	/** Size of the file in bytes. */
	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	int64 Bytes = 0;

	/** Why this file could not be read, or empty when it was read. */
	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FString Problem;
};

/** One room of a layout, with the package the editor opens for it. */
USTRUCT(BlueprintType)
struct FCvrRoomInfo
{
	GENERATED_BODY()

	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FString Name;

	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FString Area;

	/** Cell on the castle map. */
	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	int32 X = 0;

	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	int32 Z = 0;

	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	bool bSave = false;

	/** The .umap this room lives in. Every transition room shares Transition.umap. */
	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FString Package;
};

/** One actor of a room, as the editor holds it now. */
USTRUCT(BlueprintType)
struct FCvrActorInfo
{
	GENERATED_BODY()

	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FString Name;

	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FString Class;

	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FVector Location = FVector::ZeroVector;

	UPROPERTY(BlueprintReadOnly, Category = "CVR Modding")
	FRotator Rotation = FRotator::ZeroRotator;
};

/**
 * The seven things this plugin does, each one small. A Blueprint can call every
 * one of them, and the panel calls the same functions.
 *
 * Layouts, room names and package paths are answered by the cvr toolkit, so no
 * rule is copied into C++. Everything that needs the editor - opening a package,
 * moving an actor in a transaction, saving, mounting a folder - happens here.
 */
UCLASS()
class UCvrModdingLibrary : public UBlueprintFunctionLibrary
{
	GENERATED_BODY()

public:
	/** The game folder these functions work on. Empty until someone sets it. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static FString GetGameFolder();

	/** Point the functions at a game folder. It is kept in the editor's project settings. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static void SetGameFolder(const FString& Folder);

	/** Every layout in the game folder, in name order. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static bool ListLayouts(TArray<FCvrLayoutInfo>& OutLayouts, FString& OutError);

	/** Every room of one layout, with the package that holds it. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static bool ListRooms(const FString& LayoutPath, TArray<FCvrRoomInfo>& OutRooms, FString& OutError);

	/** Open the package of a room in the editor, as the level editor opens it. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static bool OpenRoom(const FString& RoomName, FString& OutPackagePath, FString& OutError);

	/** Every actor of a room map, with its class, its name, its place and its rotation. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static bool ListActors(const FString& RoomName, TArray<FCvrActorInfo>& OutActors, FString& OutError);

	/** Move one actor in the room map. One undo step, so Ctrl+Z puts it back. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static bool MoveActor(const FString& RoomName, const FString& ActorName, FVector NewLocation, FString& OutError);

	/** Save the package of a room and say whether the file's bytes changed. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static bool SaveRoomPackage(const FString& RoomName, bool& bBytesChanged, FString& OutPath, FString& OutBeforeHash, FString& OutAfterHash, FString& OutError);

	/** Mount a mod folder at a content path, so its assets can be opened. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static bool MountMod(const FString& ModFolder, const FString& MountPoint, FString& OutError);

	/** Take a mounted folder away again. */
	UFUNCTION(BlueprintCallable, Category = "CVR Modding")
	static bool UnmountMod(const FString& MountPoint, FString& OutError);

private:
	/** Load the world of a room and find one actor in it by its label or its name. */
	static bool FindActor(const FString& RoomName, const FString& ActorName, UWorld*& OutWorld, AActor*& OutActor, FString& OutError);

	/** The package file of a room, from the toolkit's own rule. */
	static bool PackageFileOf(const FString& RoomName, FString& OutFile, FString& OutError);

	/** A short hash of a file's bytes: FNV-1a, 64 bits, as 16 hex digits. */
	static FString HashOfFile(const FString& Path);

	/** Load the world of a room map, keeping its package alive for this call. */
	static UWorld* LoadRoomWorld(const FString& RoomName, FString& OutError);
};
