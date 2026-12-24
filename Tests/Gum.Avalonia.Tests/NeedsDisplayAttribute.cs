using Xunit.v3;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Marks a test, or every test of a class, that skips where there is no display. CI runs the marked tests under
/// Xvfb (<c>Category=Display</c> in build-and-test.yaml). <see cref="TestEnvironment"/> fails a test that asks
/// for a display without this mark, since it would then skip in every CI job.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class NeedsDisplayAttribute : Attribute, ITraitAttribute
{
    public const string Category = "Display";

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        new[] { new KeyValuePair<string, string>("Category", Category) };
}
