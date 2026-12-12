#include "CvrModdingBridge.h"

#include "HAL/PlatformFileManager.h"
#include "HAL/PlatformProcess.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "Serialization/JsonReader.h"
#include "Serialization/JsonSerializer.h"

namespace
{
	/** A file name that no other call of this editor session uses. */
	FString NextAnswerFile()
	{
		static int64 Counter = 0;
		++Counter;

		const FString Folder = FPaths::Combine(FPaths::ProjectSavedDir(), TEXT("CvrModding"));

		IPlatformFile& Files = FPlatformFileManager::Get().GetPlatformFile();
		Files.CreateDirectoryTree(*Folder);

		return FPaths::Combine(Folder, FString::Printf(TEXT("answer-%lld.json"), Counter));
	}
}

FString FCvrModdingBridge::CoreExe()
{
	// 1. A person says where it is.
	const FString FromEnv = FPlatformMisc::GetEnvironmentVariable(TEXT("CVR_CORE_EXE"));

	if (!FromEnv.IsEmpty() && FPaths::FileExists(FromEnv))
	{
		return FPaths::ConvertRelativePathToFull(FromEnv);
	}

	// 2. The repo build, which is what a developer of the toolkit runs.
	const FString InRepo = FPaths::ConvertRelativePathToFull(
		FPaths::Combine(FPaths::ProjectDir(), TEXT("tools/Cvr.Cli/bin/Debug/net8.0/cvr.exe")));

	if (FPaths::FileExists(InRepo))
	{
		return InRepo;
	}

	// 3. Whatever "cvr" the shell finds.
	return TEXT("cvr");
}

bool FCvrModdingBridge::CoreExists()
{
	const FString Exe = CoreExe();

	if (FPaths::FileExists(Exe))
	{
		return true;
	}

	// A bare name is left to the system path; FPlatformProcess reports a failure if
	// it cannot start it, and that answer reaches the person.
	return !Exe.Contains(TEXT("/")) && !Exe.Contains(TEXT("\\"));
}

FCvrBridgeResult FCvrModdingBridge::Run(const FString& Verb, const FString& Args)
{
	FCvrBridgeResult Result;

	const FString Exe = CoreExe();
	const FString AnswerFile = NextAnswerFile();

	const FString Params = FString::Printf(TEXT("editor %s %s --out \"%s\""), *Verb, *Args, *AnswerFile);

	uint32 ProcessId = 0;
	FProcHandle Handle = FPlatformProcess::CreateProc(*Exe, *Params, /*bLaunchDetached*/ false, /*bLaunchHidden*/ true,
		/*bLaunchReallyHidden*/ true, &ProcessId, /*PriorityModifier*/ 0, /*OptionalWorkingDirectory*/ nullptr,
		/*PipeWriteChild*/ nullptr, /*PipeReadChild*/ nullptr);

	if (!Handle.IsValid())
	{
		Result.Error = FString::Printf(TEXT("the toolkit did not start: %s. Set CVR_CORE_EXE to cvr.exe."), *Exe);
		return Result;
	}

	FPlatformProcess::WaitForProc(Handle);
	FPlatformProcess::CloseProc(Handle);

	FString Text;

	if (!FFileHelper::LoadFileToString(Text, *AnswerFile))
	{
		Result.Error = FString::Printf(TEXT("the toolkit gave no answer. Run this by hand: \"%s\" %s"), *Exe, *Params);
		return Result;
	}

	TSharedPtr<FJsonObject> Document;

	const TSharedRef<TJsonReader<>> Reader = TJsonReaderFactory<>::Create(Text);

	if (!FJsonSerializer::Deserialize(Reader, Document) || !Document.IsValid())
	{
		Result.Error = FString::Printf(TEXT("the toolkit wrote something that is not JSON: %s"), *Text.Left(200));
		return Result;
	}

	Result.Json = Document;

	bool bOk = false;
	Document->TryGetBoolField(TEXT("ok"), bOk);

	if (!bOk)
	{
		const TSharedPtr<FJsonObject>* Error = nullptr;

		if (Document->TryGetObjectField(TEXT("error"), Error) && Error != nullptr && Error->IsValid())
		{
			FString Code;
			FString Message;

			(*Error)->TryGetStringField(TEXT("code"), Code);
			(*Error)->TryGetStringField(TEXT("message"), Message);

			Result.Error = Message.IsEmpty() ? Code : Message;
		}
		else
		{
			Result.Error = TEXT("the toolkit refused the request and gave no reason");
		}

		return Result;
	}

	Result.bOk = true;
	return Result;
}
