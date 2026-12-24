using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// GUM0055: a VariableReferences line sets a variable its object does not have (#9715). Everything an object can have
/// stays quiet.
/// </summary>
public class VariableReferenceTargetCheckTests : BaseTestClass
{
    private readonly HeadlessErrorChecker _sut = new HeadlessErrorChecker(new DefaultTypeResolver());
    private readonly ScreenSave _game;

    // Game holds C, a Card. Card derives from CardBase, which has every kind of variable a line can set.
    public VariableReferenceTargetCheckTests()
    {
        ObjectFinder.Self.GumProjectSave = Project;

        BehaviorSave slider = new BehaviorSave { Name = "SliderBehavior" };
        slider.FormsProperties.Add(new VariableSave { Name = "Minimum", Type = "double", Value = 0.0, SetsValue = true });
        Project.Behaviors.Add(slider);

        ComponentSave cardBase = AddComponent("CardBase", "Container");
        cardBase.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = cardBase });
        cardBase.DefaultState!.Variables.Add(new VariableSave { Name = "Box.Height", ExposedAsName = "BoxHeight", Type = "float" });
        cardBase.DefaultState.Variables.Add(new VariableSave { Name = "Speed", Type = "float", Value = 1f, SetsValue = true, IsCustomVariable = true });
        StateSaveCategory looks = new StateSaveCategory { Name = "Looks" };
        looks.States.Add(new StateSave { Name = "Wide", ParentContainer = cardBase });
        cardBase.Categories.Add(looks);
        cardBase.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "SliderBehavior" });

        AddComponent("Card", "CardBase");
        AddComponent("Plain", "Container");
        AddComponent("Orphan", "Gone");

        _game = new ScreenSave { Name = "Game" };
        _game.States.Add(new StateSave { Name = "Default", ParentContainer = _game });
        Project.Screens.Add(_game);
        AddInstance("C", "Card");
        AddInstance("P", "Plain");
        AddInstance("O", "Orphan");
        AddInstance("G", "Gone");
        AddInstance("R", "ColoredRectangle");
    }

    private ComponentSave AddComponent(string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);
        return component;
    }

    private void AddInstance(string name, string baseType) =>
        _game.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = _game });

    private List<ErrorResult> Check(ElementSave element, string? instance, string line)
    {
        VariableListSave<string> list = new VariableListSave<string>
        {
            Name = instance == null ? "VariableReferences" : instance + ".VariableReferences",
            Type = "string"
        };
        list.Value.Add(line);
        element.DefaultState!.VariableLists.Add(list);
        return _sut.GetErrorsFor(element, Project).Where(error => error.Code == "GUM0055").ToList();
    }

    [Theory]
    [InlineData("P", "BoxHeight = C.Width", "BoxHeight", "Plain")]
    [InlineData("P", "LooksState = \"Wide\"", "LooksState", "Plain")]
    [InlineData("P", "Color = R.Color", "Color", "Plain")]
    public void Reports_WhenTheInstancesTypeLacksTheVariable(string instance, string line, string variable, string type)
    {
        ErrorResult error = Check(_game, instance, line).ShouldHaveSingleItem();

        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.ElementName.ShouldBe("Game");
        error.Message.ShouldBe($"\"Default\": the {instance}.VariableReferences line \"{line.Replace("\\", "")}\" sets \"{variable}\", which \"{type}\" does not have, so it does nothing.");
        VariableReferenceLineDetails details = error.Details.ShouldBeOfType<VariableReferenceLineDetails>();
        (details.StateName, details.VariableListName, details.Line).ShouldBe(("Default", $"{instance}.VariableReferences", line));
    }

    [Theory]
    [InlineData("Looks")]
    [InlineData("LooksState")]
    [InlineData("string")]
    public void Reports_WhenALineStoredTheSelectorOfADeletedCategoryOnItsOwnElement(string storedType)
    {
        ComponentSave plain = Project.Components.Single(component => component.Name == "Plain");
        plain.DefaultState!.Variables.Add(new VariableSave { Name = "LooksState", Type = storedType, Value = "Wide", SetsValue = true });

        Check(plain, null, "LooksState = \"Wide\"").ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("C", "BoxHeight = P.Width")]
    [InlineData("C", "Speed = P.Width")]
    [InlineData("C", "LooksState = \"Wide\"")]
    [InlineData("C", "State = \"Default\"")]
    [InlineData("C", "Minimum = P.Width")]
    [InlineData("C", "Width = P.Width")]
    [InlineData("C", "Parent = \"P\"")]
    [InlineData("C", "Name = \"P\"")]
    [InlineData("R", "Color = R.Color")]
    [InlineData(null, "BoxHeight = Speed")]
    [InlineData(null, "Speed = Width")]
    [InlineData(null, "LooksState = \"Wide\"")]
    [InlineData(null, "Minimum = Width")]
    [InlineData(null, "Box.Height = Width")]
    public void StaysQuiet_WhenTheObjectHasTheVariable(string? instance, string line)
    {
        ElementSave element = instance == null ? Project.Components.Single(component => component.Name == "Card") : _game;

        Check(element, instance, line).ShouldBeEmpty();
    }

    // The missing type or base is reported on its own.
    [Theory]
    [InlineData("O")]
    [InlineData("G")]
    [InlineData("NoSuchInstance")]
    public void StaysQuiet_WhenTheObjectsTypeIsUnknown(string instance) =>
        Check(_game, instance, "BoxHeight = C.Width").ShouldBeEmpty();

    [Fact]
    public void StaysQuiet_WhenTheLineSetsASavedShaderParameter()
    {
        _game.DefaultState!.Variables.Add(new VariableSave { Name = "P.Outline_Thickness", Type = "float", SetsValue = false, ShaderParameter = "Thickness" });

        Check(_game, "P", "Outline_Thickness = C.Width").ShouldBeEmpty();
    }

    // An older Gum kept variables after a base type change, and the tool still accepts a line that sets one.
    [Fact]
    public void StaysQuiet_WhenTheTypeStillStoresTheVariable()
    {
        Project.Components.Single(component => component.Name == "Plain").DefaultState!.Variables
            .Add(new VariableSave { Name = "FontSize", Type = "int", Value = 33, SetsValue = true });

        Check(_game, "P", "FontSize = C.Width").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("//BoxHeight = C.Width")]
    [InlineData("BoxHeight == C.Width")]
    [InlineData("C.Width")]
    public void StaysQuiet_WhenTheLineAssignsNothing(string line) => Check(_game, "P", line).ShouldBeEmpty();
}
