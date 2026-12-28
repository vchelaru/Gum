using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Shouldly;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

public class SaveClassCloneTests
{
    private static T Fill<T>(T element) where T : ElementSave
    {
        element.Name = "Folder/Source";
        element.BaseType = "Container";
        element.FileName = "C:/Project/Source.gucx";
        element.IsSourceFileMissing = true;
        element.States.Add(CreateState("Default", element));
        StateSaveCategory category = new StateSaveCategory { Name = "Mode", ColorName = "Indigo" };
        category.States.Add(CreateState("On", element));
        element.Categories.Add(category);
        element.Instances.Add(new InstanceSave
        {
            Name = "Child",
            BaseType = "Sprite",
            DefinedByBase = true,
            Locked = true,
            IsSlot = true,
            ParentContainer = element
        });
        element.Events.Add(new EventSave { Name = "Child.Click", Enabled = true, ExposedAsName = "ChildClick" });
        element.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior", ProjectName = "Other" });
        element.VariablesHiddenFromInstances.Add("Height");
        element.AnimationFiles.Add("Components/SourceAnimations.ganx");
        return element;
    }

    private static StateSave CreateState(string name, ElementSave parent)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = parent };
        state.Variables.Add(new VariableSave { Name = "Child.X", Type = "float", Value = 5f, SetsValue = true });
        VariableListSave<string> references = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        references.Value.Add("Y = X");
        state.VariableLists.Add(references);
        return state;
    }

    private static string ToXml<T>(T save)
    {
        FileManager.XmlSerialize(save, out string xml);
        return xml;
    }

    // Also changes every part of the clone, so the caller can check the original stayed as it was.
    private static void ShouldBeDetached(ElementSave clone)
    {
        clone.FileName.ShouldBeNull();
        clone.IsSourceFileMissing.ShouldBeFalse();
        clone.States[0].ParentContainer.ShouldBeNull();
        clone.Categories[0].States[0].ParentContainer.ShouldBeNull();
        clone.Instances[0].ParentContainer.ShouldBeNull();

        clone.States[0].Variables[0].Value = 9f;
        clone.States[0].VariableLists[0].ValueAsIList.Clear();
        clone.Categories[0].States.Clear();
        clone.Instances[0].Name = "Renamed";
        clone.Events[0].Name = "Renamed";
        clone.Behaviors[0].BehaviorName = "Renamed";
        clone.VariablesHiddenFromInstances.Clear();
        clone.AnimationFiles.Clear();
    }

    [Fact]
    public void ComponentSaveClone_KeepsEverythingInTheFileAndSharesNothing()
    {
        ComponentSave original = Fill(new ComponentSave());
        string xml = ToXml(original);

        ComponentSave clone = original.Clone();

        ToXml(clone).ShouldBe(xml);
        ShouldBeDetached(clone);
        ToXml(original).ShouldBe(xml);
    }

    [Fact]
    public void InstanceSaveClone_KeepsEveryValueAndTheParent()
    {
        ComponentSave parent = Fill(new ComponentSave());

        InstanceSave clone = parent.Instances[0].Clone();

        ToXml(clone).ShouldBe(ToXml(parent.Instances[0]));
        clone.ParentContainer.ShouldBeSameAs(parent);
    }

    [Fact]
    public void ScreenSaveClone_KeepsEverythingInTheFileAndSharesNothing()
    {
        ScreenSave original = Fill(new ScreenSave());
        string xml = ToXml(original);

        ScreenSave clone = original.Clone();

        ToXml(clone).ShouldBe(xml);
        ShouldBeDetached(clone);
        ToXml(original).ShouldBe(xml);
    }
}
