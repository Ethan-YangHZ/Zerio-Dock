// Headless UI tests share Avalonia input, dispatcher and timing services.
// Running separate fixture collections concurrently can interfere with pointer capture.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization=true)]
