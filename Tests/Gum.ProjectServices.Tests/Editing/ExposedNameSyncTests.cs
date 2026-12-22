using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class ExposedNameSyncTests : BaseTestClass
{
    private readonly ExposedNameSync _sync = new ExposedNameSync();

    [Fact]
    public void Sync_UsesTheNearestDefaultStateThatNamesTheVariable_AndChangesNothingElse()
    {
        ComponentSave button = AddButton(exposedAsName: "Wide");
        ComponentSave fancy = AddDerived("Fancy", "Button");
        // An entry without an exposed name does not hide the base's.
        fancy.DefaultState!.Variables.Add(new VariableSave { Name = "Label.Width", Type = "float", Value = 1f, SetsValue = true });
        VariableSave copy = AddCopy(fancy, "Label.Width", "LabelWidth");
        VariableSave unnamed = AddCopy(fancy, "Label.Width", null);

        IReadOnlyList<ExposedNameChange> changes = _sync.Sync(button);

        ExposedNameChange change = changes.ShouldHaveSingleItem();
        change.Element.ShouldBe(fancy);
        change.Variable.ShouldBe(copy);
        change.OldName.ShouldBe("LabelWidth");
        copy.ExposedAsName.ShouldBe("Wide");
        copy.Value.ShouldBe(5f);
        copy.SetsValue.ShouldBeTrue();
        unnamed.ExposedAsName.ShouldBeNull();
        _sync.Sync(button).ShouldBeEmpty();
    }

    [Fact]
    public void Sync_LeavesElementsNotDerivedFromTheEditedOne()
    {
        ComponentSave button = AddButton(exposedAsName: null);
        ComponentSave unrelated = AddDerived("Unrelated", "Container");
        VariableSave copy = AddCopy(unrelated, "Label.Width", "LabelWidth");

        _sync.Sync(button).ShouldBeEmpty();

        copy.ExposedAsName.ShouldBe("LabelWidth");
    }

    [Fact]
    public void Sync_WhenTheProjectLacksTheBase_LeavesTheCopies()
    {
        ComponentSave orphan = AddDerived("Orphan", "NotInTheProject");
        VariableSave copy = AddCopy(orphan, "Label.Width", "LabelWidth");

        _sync.Sync(orphan).ShouldBeEmpty();

        copy.ExposedAsName.ShouldBe("LabelWidth");
    }

    private ComponentSave AddButton(string? exposedAsName)
    {
        ComponentSave button = EditingTestProject.AddComponent(Project, "Button");
        EditingTestProject.AddInstance(button, "Label", "Text");
        button.DefaultState!.Variables.Add(new VariableSave { Name = "Label.Width", Type = "float", ExposedAsName = exposedAsName });
        return button;
    }

    private ComponentSave AddDerived(string name, string baseType)
    {
        ComponentSave component = EditingTestProject.AddComponent(Project, name);
        component.BaseType = baseType;
        return component;
    }

    private static VariableSave AddCopy(ComponentSave component, string name, string? exposedAsName)
    {
        VariableSave copy = new VariableSave { Name = name, Type = "float", Value = 5f, SetsValue = true, ExposedAsName = exposedAsName };
        StateSave state = new StateSave { Name = "State" + component.Categories.Count, ParentContainer = component };
        state.Variables.Add(copy);
        StateSaveCategory category = new StateSaveCategory { Name = "Category" + component.Categories.Count };
        category.States.Add(state);
        component.Categories.Add(category);
        return copy;
    }
}
