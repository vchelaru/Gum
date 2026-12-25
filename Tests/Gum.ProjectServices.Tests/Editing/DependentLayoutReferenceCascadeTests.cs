using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.ProjectServices.Editing;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// #9863: which elements an edit lays out to settle their lines that read a layout result: only those that have such a line and
/// can see the edited element.
/// </summary>
public class DependentLayoutReferenceCascadeTests : BaseTestClass
{
    private readonly ComponentSave _card;

    public DependentLayoutReferenceCascadeTests()
    {
        GumExpressionService.Initialize();
        _card = EditingTestProject.AddComponent(Project, "Card");
        EditingTestProject.AddInstance(_card, "A", "Container");
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        base.Dispose();
    }

    [Fact]
    public void AnEdit_LaysOutOnlyTheReadersWithALineThatReadsTheLayout()
    {
        AddUser("ReadsLayout", "Card", "X = Used.AbsoluteRight");
        AddUser("ReadsAVariable", "Card", "X = Used.Width");
        AddUser("ReadsNothing", "Card", null);
        AddUser("AroundAReader", "ReadsLayout", "X = Used.AbsoluteWidth");
        AddUser("Unrelated", "Container", "X = Used.AbsoluteRight");

        EditCard().ShouldBe(new[] { "ReadsLayout", "AroundAReader" });
        new VariableReferenceCascade().HasLayoutReader(_card).ShouldBeTrue();
    }

    [Fact]
    public void AnEdit_LaysOutNothing_WhenOnlyTheEditedElementAndUnrelatedOnesReadTheLayout()
    {
        AddLine(_card, "A", "X = AbsoluteWidth");
        AddUser("ReadsAVariable", "Card", "X = Used.Width");
        AddUser("Unrelated", "Container", "X = Used.AbsoluteRight");

        EditCard().ShouldBeEmpty();
        new VariableReferenceCascade().HasLayoutReader(_card).ShouldBeFalse();
    }

    // Used is an instance of type, and F has the line.
    private void AddUser(string name, string type, string? line)
    {
        ComponentSave user = EditingTestProject.AddComponent(Project, name);
        EditingTestProject.AddInstance(user, "Used", type);
        EditingTestProject.AddInstance(user, "F", "Container");
        if (line != null)
        {
            AddLine(user, "F", line);
        }
    }

    private static void AddLine(ElementSave element, string instance, string line) =>
        element.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = instance + ".VariableReferences",
            Type = "string",
            Value = new List<string> { line }
        });

    // Returns the elements that were laid out.
    private List<string> EditCard()
    {
        StateSave state = _card.DefaultState!;
        Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(state);
        state.SetValue("Width", 62f, "float");
        List<string> laidOut = new List<string>();
        new VariableReferenceCascade().ReactToEdit(_card, state, before, new[] { new EditedMember(null, "Width", "Width") }, _ => null,
            layOut: element =>
            {
                laidOut.Add(element.Name);
                return null;
            });
        return laidOut;
    }
}
