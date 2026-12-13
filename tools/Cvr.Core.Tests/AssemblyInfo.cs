using Xunit;

// UAssetAPI opens a package file for its own read. Two tests that read the game's
// own tables at the same time collide on the file lock, so the suite runs in
// sequence. It takes seconds, and a locked file must not look like a failed rule.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
