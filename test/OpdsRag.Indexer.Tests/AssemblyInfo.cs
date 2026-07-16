// Disable xUnit's default parallel execution of test COLLECTIONS in this assembly.
//
// Several config tests here mutate PROCESS-GLOBAL environment variables
// (INDEXER_RESCAN_INTERVAL_MIN, INDEXER_CAP_*, INDEXER_OPDS_*, …) via
// Environment.SetEnvironmentVariable. xUnit runs distinct test classes in
// parallel by default, so tests that share those env vars would race — one
// class's garbage value bleeding into another mid-run, producing intermittent
// failures.
//
// Serialising the collections removes the env-var bleed (each test observes only
// the state it sets). Tests WITHIN a class already run sequentially. This is a
// test-isolation fix only — no production code is affected.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
