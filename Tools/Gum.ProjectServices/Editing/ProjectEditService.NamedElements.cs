using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Gum.DataTypes;

namespace Gum.ProjectServices.Editing;

public partial class ProjectEditService
{
    // The elements themselves, so a later rename keeps them.
    private readonly HashSet<ElementSave> _namedElements = new HashSet<ElementSave>();

    // Called after the operation, when the elements it creates exist. In an operation without "element", and in
    // extractToComponent, "name" and "newName" are elements too.
    private void AddNamedElements(GumProjectSave project, string op, JsonElement operation)
    {
        string[] fields = op == "extractToComponent" || !operation.TryGetProperty("element", out _)
            ? new[] { "element", "name", "newName" }
            : new[] { "element", "toElement" };
        foreach (string field in fields)
        {
            if (operation.TryGetProperty(field, out JsonElement name) && ProjectElementFinder.Find(project, name.GetString()!) is { } element)
            {
                _namedElements.Add(element);
            }
        }
    }
}
