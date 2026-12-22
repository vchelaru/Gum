using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Pins <see cref="GumProjectRepairLogic"/> after its extraction from <c>ProjectManager</c> (#3863,
/// part of the ADR-0005 headless-relocation effort) — a behavior-preserving move of the four
/// load-time normalization passes that only ever operated on an explicit <see cref="GumProjectSave"/>
/// parameter, so they carried no WPF/WinForms dependency in the first place.
/// </summary>
public class GumProjectRepairLogicTests
{
    private readonly GumProjectRepairLogic _repairLogic = new();

    [Fact]
    public void FixRecursiveAssignments_ForcesRecursiveInstanceToContainer()
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        InstanceSave instance = new InstanceSave { Name = "SelfReferencing", BaseType = "MyComponent" };
        component.Instances.Add(instance);
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);

        bool didChange = _repairLogic.FixRecursiveAssignments(gumProjectSave);

        didChange.ShouldBeTrue();
        instance.BaseType.ShouldBe("Container");
    }

    [Fact]
    public void FixRecursiveAssignments_ReturnsFalse_WhenNoInstanceIsRecursive()
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        InstanceSave instance = new InstanceSave { Name = "Child", BaseType = "SomeOtherComponent" };
        component.Instances.Add(instance);
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);

        bool didChange = _repairLogic.FixRecursiveAssignments(gumProjectSave);

        didChange.ShouldBeFalse();
        instance.BaseType.ShouldBe("SomeOtherComponent");
    }

    [Fact]
    public void FixSlashesInNames_ReplacesBackslashesWithForwardSlashes_InComponentAndInstanceNames()
    {
        ComponentSave component = new ComponentSave { Name = "Folder\\MyComponent" };
        InstanceSave instance = new InstanceSave { Name = "Child", BaseType = "Folder\\Base" };
        component.Instances.Add(instance);
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);

        bool didChange = _repairLogic.FixSlashesInNames(gumProjectSave);

        didChange.ShouldBeTrue();
        component.Name.ShouldBe("Folder/MyComponent");
        instance.BaseType.ShouldBe("Folder/Base");
    }

    [Fact]
    public void FixSlashesInNames_ReturnsFalse_WhenNoNameContainsABackslash()
    {
        ComponentSave component = new ComponentSave { Name = "Folder/MyComponent" };
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);

        bool didChange = _repairLogic.FixSlashesInNames(gumProjectSave);

        didChange.ShouldBeFalse();
    }

    [Fact]
    public void RemoveDuplicateVariables_KeepsEntriesWithDifferentValues()
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        StateSave state = new StateSave();
        component.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "X", Value = 1f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "X", Value = 2f, SetsValue = true });
        // Only the earlier entry is exposed: the one in use takes the name over, as the runtime exposes it.
        state.Variables.Add(new VariableSave { Name = "Label.Text", Value = "Hi", SetsValue = true, ExposedAsName = "LabelText" });
        state.Variables.Add(new VariableSave { Name = "Label.Text", Value = "Bye", SetsValue = true });
        state.VariableLists.Add(new VariableListSave<string> { Name = "Names", Value = new List<string> { "A" } });
        state.VariableLists.Add(new VariableListSave<string> { Name = "Names", Value = new List<string> { "B" } });
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);

        state.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences", Value = new List<string> { "X = Y" } });
        state.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences", Value = new List<string> { "Width = Height" } });

        _repairLogic.RemoveDuplicateVariables(gumProjectSave).ShouldBeTrue();

        state.Variables.Select(variable => variable.Value).ShouldBe(new object?[] { 2f, "Bye" });
        state.Variables[0].ConflictingEntries.ShouldHaveSingleItem().Value.ShouldBe(1f);
        state.Variables[1].ConflictingEntries.ShouldHaveSingleItem().Value.ShouldBe("Hi");
        state.Variables[1].ExposedAsName.ShouldBe("LabelText");
        state.VariableLists[0].ValueAsIList[0].ShouldBe("B");
        state.VariableLists[0].ConflictingEntries.ShouldHaveSingleItem().ValueAsIList[0].ShouldBe("A");
        // The rows of both lists apply, so they are combined.
        state.VariableLists[1].ValueAsIList.Cast<string>().ShouldBe(new[] { "X = Y", "Width = Height" });
        state.VariableLists[1].ConflictingEntries.ShouldBeEmpty();
        _repairLogic.RemoveDuplicateVariables(gumProjectSave).ShouldBeFalse();
    }

    [Fact]
    public void RemoveDuplicateVariables_CollapsesEntriesThatLoseNothing_InElementsAndBehaviors()
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        StateSave state = new StateSave();
        component.States.Add(state);
        VariableSave normalized = new VariableSave { Name = "X", Value = 20f, SetsValue = true, Category = "Position" };
        state.Variables.Add(new VariableSave { Name = "X", Value = 20, SetsValue = true });
        state.Variables.Add(normalized);
        VariableSave width = new VariableSave { Name = "Width", Value = 5f, SetsValue = true };
        state.Variables.Add(width);
        state.Variables.Add(new VariableSave { Name = "Width", Value = null, SetsValue = false });
        // One pair collapses while the differing entry stays.
        foreach (float value in new[] { 1f, 2f, 1f })
        {
            state.Variables.Add(new VariableSave { Name = "Y", Value = value, SetsValue = true });
        }
        BehaviorSave behavior = new BehaviorSave { Name = "MyBehavior" };
        StateSave behaviorState = new StateSave { Name = "On" };
        behavior.Categories.Add(new StateSaveCategory { Name = "Look", States = { behaviorState } });
        behaviorState.VariableLists.Add(new VariableListSave<string> { Name = "Names", Value = new List<string> { "A" } });
        behaviorState.VariableLists.Add(new VariableListSave<string> { Name = "Names", Value = new List<string> { "A" } });
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);
        gumProjectSave.Behaviors.Add(behavior);

        _repairLogic.RemoveDuplicateVariables(gumProjectSave).ShouldBeTrue();

        state.Variables.Where(variable => variable.Name == "X").ShouldHaveSingleItem().ShouldBe(normalized);
        normalized.ConflictingEntries.ShouldBeEmpty();
        state.Variables.Where(variable => variable.Name == "Width").ShouldHaveSingleItem().ShouldBe(width);
        width.ConflictingEntries.ShouldBeEmpty();
        VariableSave y = state.Variables.Where(variable => variable.Name == "Y").ShouldHaveSingleItem();
        y.Value.ShouldBe(1f);
        y.ConflictingEntries.ShouldHaveSingleItem().Value.ShouldBe(2f);
        behaviorState.VariableLists.ShouldHaveSingleItem();
    }

    [Fact]
    public void RemoveDuplicateVariables_ReturnsFalse_WhenNoVariableNameIsDuplicated()
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        StateSave state = new StateSave();
        component.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "X", Value = 1f });
        state.Variables.Add(new VariableSave { Name = "Y", Value = 2f });
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);

        bool didChange = _repairLogic.RemoveDuplicateVariables(gumProjectSave);

        didChange.ShouldBeFalse();
    }

    [Fact]
    public void RemoveSpacesInVariables_StripsSpacesFromKnownLegacyVariableNames()
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        StateSave state = new StateSave();
        component.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "MyInstance.Base Type", Value = "Container" });
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);

        bool didChange = _repairLogic.RemoveSpacesInVariables(gumProjectSave);

        didChange.ShouldBeTrue();
        state.Variables[0].Name.ShouldBe("MyInstance.BaseType");
    }

    [Fact]
    public void RemoveSpacesInVariables_ReturnsFalse_WhenNoVariableEndsWithALegacySpacedName()
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        StateSave state = new StateSave();
        component.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "MyInstance.Visible", Value = true });
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);

        bool didChange = _repairLogic.RemoveSpacesInVariables(gumProjectSave);

        didChange.ShouldBeFalse();
    }

    [Fact]
    public void MakeFontFilePathsRelative_ShouldRewriteToRelative_WhenAbsolutePathIsAnExistingFileInsideProject()
    {
        // #5665: a project saved with an absolute Font path still resolves on the machine that
        // wrote it, so the rewrite is unambiguous.
        using TempFolder project = new TempFolder();
        string fontFile = project.CreateFile("Fonts/Sins 7.ttf");
        (GumProjectSave gumProjectSave, VariableSave variable) = CreateProjectWithFont(fontFile);

        bool didChange = _repairLogic.MakeFontFilePathsRelative(gumProjectSave, project.Path);

        didChange.ShouldBeTrue();
        variable.Value.ShouldBe("Fonts/Sins 7.ttf");
    }

    [Fact]
    public void MakeFontFilePathsRelative_ShouldLeavePathAlone_WhenAbsolutePathDoesNotExistOnThisMachine()
    {
        // The reporter's case: a path from another machine has no file here, so where it moved to
        // is a guess and must not be rewritten unprompted.
        using TempFolder project = new TempFolder();
        string missingFile = "C:/Users/Foo/Developer/Tiger/Content/Fonts/Sins 7.ttf";
        (GumProjectSave gumProjectSave, VariableSave variable) = CreateProjectWithFont(missingFile);

        bool didChange = _repairLogic.MakeFontFilePathsRelative(gumProjectSave, project.Path);

        didChange.ShouldBeFalse();
        variable.Value.ShouldBe(missingFile);
    }

    [Fact]
    public void MakeFontFilePathsRelative_ShouldLeavePathAlone_WhenExistingFileIsOutsideProject()
    {
        using TempFolder project = new TempFolder();
        using TempFolder elsewhere = new TempFolder();
        string fontFile = elsewhere.CreateFile("Sins 7.ttf");
        (GumProjectSave gumProjectSave, VariableSave variable) = CreateProjectWithFont(fontFile);

        bool didChange = _repairLogic.MakeFontFilePathsRelative(gumProjectSave, project.Path);

        didChange.ShouldBeFalse();
        variable.Value.ShouldBe(fontFile);
    }

    private static (GumProjectSave project, VariableSave variable) CreateProjectWithFont(string fontPath)
    {
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        VariableSave variable = new VariableSave { Name = "TextInstance.Font", Value = fontPath };
        state.Variables.Add(variable);
        GumProjectSave gumProjectSave = new GumProjectSave();
        gumProjectSave.Components.Add(component);
        return (gumProjectSave, variable);
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("gum-repair-").FullName;

        /// <summary>Creates an empty file and returns its absolute path, spelled with forward slashes.</summary>
        public string CreateFile(string relativePath)
        {
            string fullPath = System.IO.Path.Combine(Path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
            File.WriteAllBytes(fullPath, []);
            return fullPath.Replace('\\', '/');
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
