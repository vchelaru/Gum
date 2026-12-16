using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Gum.Forms.Controls;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Every shipped component and behavior lists the states of a category in
/// <see cref="FrameworkElement.CanonicalStateOrder"/>, so the same states read in the same order
/// across controls and themes.
/// </summary>
public class StateOrderTemplateTests
{
    [Fact]
    public void ShippedTemplates_ShouldListCategoryStatesInCanonicalOrder()
    {
        string templatesDir = Path.Combine(RepoPaths.Root, "Tools", "Gum.ProjectServices", "Templates");
        List<string> canonical = FrameworkElement.CanonicalStateOrder.ToList();
        string[] extensions = { ".gucx", ".gusx", ".behx" };

        List<string> outOfOrder = new();
        foreach (string file in Directory.EnumerateFiles(templatesDir, "*.*", SearchOption.AllDirectories)
            .Where(file => extensions.Contains(Path.GetExtension(file))))
        {
            foreach (XElement category in XDocument.Load(file).Root!.Elements("Category"))
            {
                List<string> known = category.Elements("State")
                    .Select(state => (string?)state.Element("Name") ?? "")
                    .Where(canonical.Contains)
                    .ToList();
                List<string> sorted = known.OrderBy(name => canonical.IndexOf(name)).ToList();
                if (!known.SequenceEqual(sorted))
                {
                    outOfOrder.Add($"{Path.GetRelativePath(templatesDir, file)} {category.Element("Name")?.Value}: {string.Join(", ", known)}");
                }
            }
        }

        outOfOrder.ShouldBeEmpty();
    }
}
