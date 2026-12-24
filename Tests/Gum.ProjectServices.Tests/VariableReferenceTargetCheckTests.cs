using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// GUM0055: a VariableReferences line sets a variable its object does not have (#9715). Every name a game could
/// still apply stays quiet.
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
    public void Reports_WhenTheInstancesTypeLacksTheVariable(string instance, string line, string variable, string type)
    {
        ErrorResult error = Check(_game, instance, line).ShouldHaveSingleItem();

        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.ElementName.ShouldBe("Game");
        error.Message.ShouldBe($"\"Default\": the {instance}.VariableReferences line \"{line.Replace("\\", "")}\" sets \"{variable}\", which \"{type}\" does not have.");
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

    // The runtime applies these on any object, so the children of a former Container still stack and clip.
    [Theory]
    [InlineData("NineSlice", "ChildrenLayout = 1")]
    [InlineData("Sprite", "ClipsChildren = true")]
    [InlineData("Text", "ChildrenLayout = 1")]
    [InlineData("Rectangle", "ClipsChildren = true")]
    [InlineData("Circle", "Radius = R.Width")]
    [InlineData("Circle", "Red = 5")]
    [InlineData("Rectangle", "Alpha = 5")]
    [InlineData("Rectangle", "Color = R.Color")]
    [InlineData("Plain", "Width Units = 1")]
    [InlineData("Plain", "IsEnabled = false")]
    public void StaysQuiet_WhenAnyStandardTypeHasTheVariable(string type, string line)
    {
        AddStandard(type);
        AddInstance("T", type);

        Check(_game, "T", line).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Visible = false")]
    [InlineData("XUnits = 1")]
    [InlineData("ChildrenLayout = 1")]
    public void StaysQuiet_WhenAScreenOrAComponentWithoutABaseSetsAStandardVariable(string line)
    {
        ComponentSave baseless = AddComponent("Baseless", "");

        Check(_game, null, line).ShouldBeEmpty();
        Check(baseless, null, line).ShouldBeEmpty();
    }

    // Every variable of every standard type, on every standard type. The one unknown name proves the lines are checked.
    [Fact]
    public void StaysQuiet_ForEveryStandardVariableOnEveryStandardType()
    {
        Dictionary<string, StateSave> states = StandardElementsManager.Self.DefaultStates
            .Concat(ExtendedStandardElements.All.Select(type => new KeyValuePair<string, StateSave>(type.Name, type.GetState())))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        List<string> names = states.Values.SelectMany(state => state.Variables).Select(variable => variable.Name).Distinct().ToList();
        names.Count.ShouldBeGreaterThan(100);

        foreach (string type in states.Keys.Where(type => type is not ("Component" or "Screen")))
        {
            AddStandard(type);
            AddInstance("On" + type, type);
            VariableListSave<string> list = new VariableListSave<string> { Name = $"On{type}.VariableReferences", Type = "string" };
            list.Value.AddRange(names.Append("BoxHeight").Select(name => name + " = 1"));
            _game.DefaultState!.VariableLists.Add(list);
        }

        List<ErrorResult> errors = _sut.GetErrorsFor(_game, Project).Where(error => error.Code == "GUM0055").ToList();

        errors.Select(error => ((VariableReferenceLineDetails)error.Details!).Line).Distinct().ShouldBe(new[] { "BoxHeight = 1" });
        errors.Count.ShouldBe(states.Count - 2);
    }

    private void AddStandard(string type)
    {
        if (type != "Plain" && Project.StandardElements.All(standard => standard.Name != type))
        {
            StandardElementSave standard = new StandardElementSave { Name = type };
            standard.States.Add(new StateSave { Name = "Default", ParentContainer = standard });
            Project.StandardElements.Add(standard);
        }
    }

    // The saved values of a shader's parameters are not needed for a line to reach the shader.
    [Theory]
    [InlineData(null)]
    [InlineData("Default")]
    [InlineData("Category")]
    [InlineData("Component")]
    public void Checks_ShaderParameterNames_AgainstTheShaderFiles(string? shaderOn)
    {
        StateSaveCategory glow = new StateSaveCategory { Name = "Glow" };
        glow.States.Add(new StateSave { Name = "On", ParentContainer = _game });
        _game.Categories.Add(glow);
        StateSave? state = shaderOn switch
        {
            "Default" => _game.DefaultState,
            "Category" => glow.States[0],
            "Component" => Project.Components.Single(component => component.Name == "Plain").DefaultState,
            _ => null
        };
        state?.Variables.Add(new VariableSave
        {
            Name = shaderOn == "Component" ? "SourceShaderFile" : "P.SourceShaderFile", Type = "string", Value = "Shaders/Outline.fx", SetsValue = true
        });

        Check(_game, "P", "Outline_Thickness = 5f").Count.ShouldBe(shaderOn == null ? 1 : 0);
        Check(_game, "P", "Box_Height = 5f").Count.ShouldBe(shaderOn == null ? 2 : 1);
    }

    [Fact]
    public void StaysQuiet_WhenOnlyACategoryStateStoresTheShaderParameter()
    {
        StateSaveCategory glow = new StateSaveCategory { Name = "Glow" };
        glow.States.Add(new StateSave { Name = "On", ParentContainer = _game });
        glow.States[0].Variables.Add(new VariableSave { Name = "P.Outline_Thickness", Type = "float", Value = 5f, SetsValue = true, ShaderParameter = "Thickness" });
        _game.Categories.Add(glow);

        Check(_game, "P", "Outline_Thickness = 5f").ShouldBeEmpty();
    }

    // A game sets any property of the Forms control behind the object, including one no behavior lists. A deleted
    // category still reports.
    [Fact]
    public void OnAFormsControl_ReportsOnlyADeletedCategory()
    {
        Check(_game, "C", "Placeholder = \"Name\"").ShouldBeEmpty();
        Check(_game, "C", "GoneState = \"Wide\"").ShouldHaveSingleItem();
    }
}
