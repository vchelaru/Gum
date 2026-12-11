using Xunit;

// Each test class starts its own Chrome. Two of them loading the sample at once both stall before the
// game starts (GumBrowserFixture's ready wait times out), so the classes run one after another.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
