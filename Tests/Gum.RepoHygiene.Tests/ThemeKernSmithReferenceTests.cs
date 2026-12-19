using System.Xml.Linq;
using Shouldly;

namespace Gum.RepoHygiene.Tests;

/// <summary>
/// A KernSmith package sets itself up through its buildTransitive targets (#9366). A theme uses KernSmith for itself, so it
/// references KernSmith with buildtransitive private: a game that references only the theme does not get KernSmith turned on.
/// </summary>
public class ThemeKernSmithReferenceTests
{
    [Fact]
    public void EveryThemesKernSmithReference_KeepsBuildTransitivePrivate()
    {
        string themes = Path.Combine(RepoPaths.RepoRoot, "Themes");
        List<string> checkedReferences = new List<string>();

        foreach (string csproj in Directory.GetFiles(themes, "*.csproj", SearchOption.AllDirectories))
        {
            foreach (XElement reference in XDocument.Load(csproj).Descendants("ProjectReference")
                .Where(element => ((string?)element.Attribute("Include") ?? "").Contains("KernSmith")))
            {
                string privateAssets = ((string?)reference.Attribute("PrivateAssets") ?? "").ToLowerInvariant();
                privateAssets.Split(';').ShouldContain("buildtransitive", Path.GetFileName(csproj));
                checkedReferences.Add(csproj);
            }
        }

        checkedReferences.ShouldNotBeEmpty();
    }
}
