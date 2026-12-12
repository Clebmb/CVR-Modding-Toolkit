#pragma once

#include "CoreMinimal.h"
#include "Dom/JsonObject.h"

/**
 * What one call to the toolkit came back with.
 */
struct FCvrBridgeResult
{
	/** True when the toolkit said ok and the JSON could be read. */
	bool bOk = false;

	/** Why it failed, in one line a person can read. */
	FString Error;

	/** The whole document the toolkit wrote. */
	TSharedPtr<FJsonObject> Json;
};

/**
 * Calls the cvr toolkit and reads its JSON.
 *
 * Every rule about layouts, room names and package paths lives in the toolkit, so
 * this plugin never keeps a second copy of one. The toolkit is the same binary the
 * command line and the page use.
 *
 * The answer goes to a file, not through a pipe: the plugin passes --out to the
 * toolkit and reads the file when the process ends. A pipe would need the child
 * handles to be handed over the right way on every platform, and a file does not.
 */
class FCvrModdingBridge
{
public:
	/** The toolkit binary: CVR_CORE_EXE when set, then cvr on PATH, then the repo build. */
	static FString CoreExe();

	/** True when the toolkit binary is there. */
	static bool CoreExists();

	/**
	 * Run one editor verb and read what it wrote.
	 *
	 * @param Verb  layouts, rooms or room-path.
	 * @param Args  the rest of the command line, without --out.
	 */
	static FCvrBridgeResult Run(const FString& Verb, const FString& Args);
};
