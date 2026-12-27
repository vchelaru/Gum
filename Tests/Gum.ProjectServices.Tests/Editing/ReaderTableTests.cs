using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// The cascade keeps the table of which element reads which between edits, until something the table is made from
/// changes (#9992).
/// </summary>
public class ReaderTableTests : BaseTestClass
{
    private readonly VariableReferenceCascade _cascade;
    private readonly ComponentSave _card;
    private readonly ComponentSave _theme;

    // Card.Box reads Theme's Width.
    public ReaderTableTests()
    {
        _cascade = new VariableReferenceCascade();
        _theme = EditingTestProject.AddComponent(Project, "Theme");
        _card = EditingTestProject.AddComponent(Project, "Card");
        EditingTestProject.AddInstance(_card, "Box", "Container");
        EditingTestProject.AddCategory(_card, "Size", "Big");
        AddRow(_card.DefaultState!, "Box", "Width = Components/Theme.Width");
    }

    public static TheoryData<string> Changes => new TheoryData<string>
    {
        "add a row", "add a row in a category state", "change a row", "remove a row",
        "rename an element", "change an element's base", "add an element", "remove an element", "reorder the elements",
        "add an instance", "rename an instance", "change an instance's type", "remove an instance"
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public void IsCurrent_IsFalse_AfterAChangeOfSomethingTheTableIsMadeFrom(string change)
    {
        ReaderTable table = new ReaderTable(Project);
        table.IsCurrent(Project).ShouldBeTrue();

        Apply(change);

        table.IsCurrent(Project).ShouldBeFalse();
    }

    [Fact]
    public void ReactToEdit_AfterAnEditThatAddsAReader_ReachesTheNewReader()
    {
        SetValue(_theme, "Width", 10f);
        ComponentSave label = EditingTestProject.AddComponent(Project, "Label");
        EditingTestProject.AddInstance(label, "Line", "Container");
        AddRow(label.DefaultState!, "Line", "Width = Components/Theme.Width");

        SetValue(_theme, "Width", 20f);

        label.DefaultState!.GetValue("Line.Width").ShouldBe(20f);
        _card.DefaultState!.GetValue("Box.Width").ShouldBe(20f);
    }

    [Fact]
    public void ReactToEdit_AfterAReaderIsRemoved_LeavesTheRemovedElementAlone()
    {
        SetValue(_theme, "Width", 10f);
        Project.Components.Remove(_card);

        SetValue(_theme, "Width", 20f);

        _card.DefaultState!.GetValue("Box.Width").ShouldBe(10f);
    }

    [Fact]
    public void ReactToEdit_WhenOnlyValuesChange_MakesTheTableOnce()
    {
        for (int i = 1; i <= 20; i++)
        {
            SetValue(_theme, "Width", i);
            SetValue(_card, "Box.X", i);
        }

        _card.DefaultState!.GetValue("Box.Width").ShouldBe(20f);
        _cascade.ReaderTablesMade.ShouldBe(1);
    }

    private void Apply(string change)
    {
        InstanceSave box = _card.Instances[0];
        switch (change)
        {
            case "add a row":
                AddRow(_theme.DefaultState!, null, "Height = Components/Card.Width");
                break;
            case "add a row in a category state":
                AddRow(_card.Categories[0].States[0], "Box", "X = Components/Theme.X");
                break;
            case "change a row":
                ((VariableListSave<string>)_card.DefaultState!.VariableLists[0]).Value[0] = "Width = Components/Other.Width";
                break;
            case "remove a row":
                ((VariableListSave<string>)_card.DefaultState!.VariableLists[0]).Value.Clear();
                break;
            case "rename an element":
                _theme.Name = "Look";
                break;
            case "change an element's base":
                _card.BaseType = "Theme";
                break;
            case "add an element":
                EditingTestProject.AddScreen(Project, "Menu");
                break;
            case "remove an element":
                Project.Components.Remove(_theme);
                break;
            case "reorder the elements":
                Project.Components.Reverse();
                break;
            case "add an instance":
                EditingTestProject.AddInstance(_card, "Second", "Theme");
                break;
            case "rename an instance":
                box.Name = "Frame";
                break;
            case "change an instance's type":
                box.BaseType = "Theme";
                break;
            case "remove an instance":
                _card.Instances.Remove(box);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change), change, null);
        }
    }

    private static void AddRow(StateSave state, string? instance, string row) => state.VariableLists.Add(new VariableListSave<string>
    {
        Name = instance == null ? "VariableReferences" : instance + ".VariableReferences",
        Type = "string",
        Value = new List<string> { row }
    });

    private void SetValue(ElementSave element, string name, float value)
    {
        StateSave state = element.DefaultState!;
        Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(state);
        state.SetValue(name, value, "float");
        InstanceSave? instance = VariableSave.GetSourceObject(name) is { } instanceName ? element.GetInstance(instanceName) : null;
        EditedMember edit = new EditedMember(instance, VariableSave.GetRootName(name), name);
        _cascade.ReactToEdit(element, state, before, new[] { edit }, _ => null);
    }
}
