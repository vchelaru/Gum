using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #9510: every units variable in a shipped template or sample is stored with the type its standard element declares.
/// </summary>
public class ShippedUnitTypeTests : BaseTestClass
{
    [Theory]
    [InlineData("Tools/Gum.ProjectServices/Templates")]
    [InlineData("Samples")]
    public void StoredUnitTypes_ShouldBeTheDeclaredOnes(string folder)
    {
        StandardElementsManager.Self.RegisterExtendedDefaultStates();
        string root = Path.Combine(CategoryStateConsistencyTemplateTests.FindRepoRoot(), folder);
        List<string> projects = Directory.EnumerateFiles(root, "*.gum?", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".gumx" or ".gumj")
            .Where(path => !path.Split(Path.DirectorySeparatorChar, '/').Any(part => part is "bin" or "obj"))
            .ToList();
        projects.ShouldNotBeEmpty();

        List<string> mismatches = new List<string>();
        int checkedCount = 0;
        foreach (string path in projects)
        {
            // Not ProjectLoader: it converts the types in memory, which would hide what the file has.
            GumProjectSave project = GumProjectSave.Load(path);
            ObjectFinder.Self.GumProjectSave = project;
            foreach (ElementSave element in project.AllElements)
            {
                foreach (VariableSave variable in element.AllStates.SelectMany(state => state.Variables)
                    .Where(variable => variable.Type?.EndsWith("UnitType") == true))
                {
                    checkedCount++;
                    string declared = UnitVariableTypes.GetDeclaredType(variable.Type, variable.Name, element)!;
                    if (declared.Split('.').Last() != variable.Type.Split('.').Last())
                    {
                        mismatches.Add($"{Path.GetRelativePath(root, path)}: {element.Name} {variable.Name} is {variable.Type}, declared {declared}");
                    }
                }
            }
        }

        checkedCount.ShouldBeGreaterThan(100);
        mismatches.ShouldBeEmpty();
    }
}
