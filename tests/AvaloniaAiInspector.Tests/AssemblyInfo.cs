using Xunit;

// The whole suite shares one headless Avalonia session (one UI thread, process-wide statics).
// Parallel test collections intermittently race Avalonia's static initializers
// (TypeInitializationException: "An item with the same key has already been added:
// Avalonia.Input.InputElement" - property registration from two threads) and let one test
// observe another's popups through the class-level IsOpen subscription. Serialize collections;
// the suite is small enough that the wall-clock cost is negligible.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
