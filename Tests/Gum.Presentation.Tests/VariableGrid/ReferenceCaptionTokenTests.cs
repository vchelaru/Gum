using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.PropertyGridHelpers;
using Shouldly;

namespace Gum.Presentation.Tests.VariableGrid;

/// <summary>
/// A row set by a composite token line (<c>Color = {Brand:c}</c>) is captioned with the token the user wrote, not the
/// channel member the expansion reads (<c>{Brand:c}.Alpha</c>) (#8975).
/// </summary>
public class ReferenceCaptionTokenTests : BaseTestClass
{
    private readonly ComponentSave _label;

    public ReferenceCaptionTokenTests()
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        _label = new ComponentSave { Name = "Label", BaseType = "Text" };
        _label.States.Add(new StateSave { Name = "Default", ParentContainer = _label });
        project.Components.Add(_label);
        ObjectFinder.Self.GumProjectSave = project;
    }

    private Dictionary<string, string> SetBy(string line)
    {
        _label.DefaultState.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences", Type = "string", Value = new List<string> { line } });
        return ElementSaveDisplayer.GetVariablesSetThroughReferences(_label, _label.DefaultState, "VariableReferences");
    }

    [Fact]
    public void ColorToken_CaptionsEveryChannelWithTheToken()
    {
        Dictionary<string, string> setBy = SetBy("Color = {Brand:color.danger}");

        foreach (string channel in new[] { "Red", "Green", "Blue", "Alpha" })
        {
            setBy[channel].ShouldBe("{Brand:color.danger}");
        }
    }

    [Fact]
    public void TypographyToken_CaptionsEveryMemberWithTheToken()
    {
        Dictionary<string, string> setBy = SetBy("Typography = {Brand:type.body}");

        setBy["Font"].ShouldBe("{Brand:type.body}");
        setBy["FontSize"].ShouldBe("{Brand:type.body}");
        setBy["IsBold"].ShouldBe("{Brand:type.body}");
    }

    [Fact]
    public void ColorReference_KeepsTheChannelRightSide()
    {
        SetBy("Color = Other.Color")["Red"].ShouldBe("Other.Red");
    }
}
