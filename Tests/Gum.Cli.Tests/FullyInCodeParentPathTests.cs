using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using Gum.ProjectServices;
using System.Collections.Generic;
using System.IO;

namespace Gum.Cli.Tests;

// #8697: a Parent written as a dotted path into nested components ("A.B.C.Slot") parents the instance
// where a by-name build puts it, at any depth.
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeParentPathTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeParentPathTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // #8697
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_InstanceParentedTwoLevelsIntoANestedComponent_IsParentedLikeByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            AddComponent(project, "Gaps/DeepInner", "Container", ("Slot", "Container"));
            AddComponent(project, "Gaps/DeepMiddle", "Container", ("Inner", "Gaps/DeepInner"));
            ComponentSave outer = AddComponent(project, "Gaps/DeepOuter", "Container", ("Middle", "Gaps/DeepMiddle"));
            outer.Instances.Add(new InstanceSave { Name = "Item", BaseType = "Container", ParentContainer = outer });
            SetValue(outer, "Item.Parent", "string", "Middle.Inner.Slot");
        }, element => element.Name == "Gaps/DeepOuter");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // Depth 1 to 3, in a component and a screen, through a Forms control's visual, and through children a derived
    // component inherits. A Parent set in a category state is #8711.
    [Fact]
    public void FullyInCode_ParentPathsOfAnyDepth_MatchByName()
    {
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, project =>
        {
            AddComponent(project, "Paths/Inner", "Container", ("Slot", "Container"));
            AddComponent(project, "Paths/Middle", "Container", ("Inner", "Paths/Inner"));
            AddComponent(project, "Paths/Outer", "Container", ("Middle", "Paths/Middle"));
            // Inner and its Slot come from the base Paths/Middle.
            AddComponent(project, "Paths/DerivedMiddle", "Paths/Middle", ("Extra", "Container"));

            ComponentSave holder = AddComponent(project, "Paths/Holder", "Container", ("Inner", "Paths/Inner"));
            holder.Instances.Add(new InstanceSave { Name = "Middle", BaseType = "Paths/Middle", ParentContainer = holder });
            holder.Instances.Add(new InstanceSave { Name = "Outer", BaseType = "Paths/Outer", ParentContainer = holder });
            holder.Instances.Add(new InstanceSave { Name = "Derived", BaseType = "Paths/DerivedMiddle", ParentContainer = holder });
            holder.Instances.Add(new InstanceSave { Name = "Combo", BaseType = "Controls/ComboBox", ParentContainer = holder });
            foreach ((string item, string parent) in new[]
            {
                ("Depth1", "Inner.Slot"),
                ("Depth2", "Middle.Inner.Slot"),
                ("Depth3", "Outer.Middle.Inner.Slot"),
                ("ThroughDerived", "Derived.Inner.Slot"),
                ("ThroughForms", "Combo.ListBoxInstance.InnerPanelInstance"),
            })
            {
                holder.Instances.Add(new InstanceSave { Name = item, BaseType = "Container", ParentContainer = holder });
                SetValue(holder, item + ".Parent", "string", parent);
            }

            ScreenSave screen = AddScreen(project, "Screens/PathsScreen", null, ("Outer", "Paths/Outer"));
            screen.Instances.Add(new InstanceSave { Name = "Item", BaseType = "Container", ParentContainer = screen });
            SetValue(screen, "Item.Parent", "string", "Outer.Middle.Inner.Slot");
        }, element => element.Name == "Paths/Holder" || element.Name == "Screens/PathsScreen");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8765: a path with a missing segment is GUM0034, and codegen skips the element.
    [Fact]
    public void FullyInCode_ParentPathWithMissingSegment_ReportsGum0034AndSkipsTheElement()
    {
        string gumxPath = Path.Combine(TempDirectory, "MyProject.gumx");
        new FormsTemplateCreator().Create(gumxPath);
        AddDerivedComponents(gumxPath, project =>
        {
            AddComponent(project, "Paths/Inner", "Container", ("Slot", "Container"));
            AddComponent(project, "Paths/Middle", "Container", ("Inner", "Paths/Inner"));
            ComponentSave holder = AddComponent(project, "Paths/BrokenHolder", "Container", ("Middle", "Paths/Middle"));
            holder.Instances.Add(new InstanceSave { Name = "MissingSegment", BaseType = "Container", ParentContainer = holder });
            SetValue(holder, "MissingSegment.Parent", "string", "Middle.Nope.Slot");
        });
        File.WriteAllText(Path.Combine(TempDirectory, "MyGame.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        CliTestHelper.Run("check", gumxPath, "--json").StandardOutput.ShouldContain("GUM0034");

        CliTestHelper.Run("codegen-init", gumxPath).ExitCode.ShouldBe(0);
        CliTestHelper codegen = CliTestHelper.Run("codegen", gumxPath);
        codegen.StandardError.ShouldContain("Paths/BrokenHolder: \"MissingSegment\" has a parent set to \"Middle.Nope.Slot\"");
        codegen.StandardError.ShouldContain("skipped due to errors");
        Directory.GetFiles(TempDirectory, "BrokenHolder.Generated.cs", SearchOption.AllDirectories).ShouldBeEmpty();
        Directory.GetFiles(TempDirectory, "Middle.Generated.cs", SearchOption.AllDirectories).ShouldNotBeEmpty();
    }
}
