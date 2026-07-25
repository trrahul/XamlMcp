using Xunit;

// The suite shares one WinUI dispatcher thread (WinUiDispatcherFixture.Shared) and drives live
// sample processes; parallel collections would contend for both. Serialize collections.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
