using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #9510: a units variable stored with another unit type than its standard element declares loads with the declared
/// type and the same unit.
/// </summary>
public class UnitVariableTypesTests : BaseTestClass
{
    private const string General = nameof(GeneralUnitType);
    private const string Position = nameof(PositionUnitType);

    public static IEnumerable<object[]> EveryGeneralUnitOnEachAxis() =>
        from name in new[] { "XUnits", "YUnits" }
        from unit in Enum.GetValues<GeneralUnitType>()
        select new object[] { name, unit };

    [Theory]
    [MemberData(nameof(EveryGeneralUnitOnEachAxis))]
    public void Initialize_StoredGeneralUnit_BecomesTheSamePositionUnit_OrStays(string name, GeneralUnitType stored)
    {
        VariableSave variable = AddToHud("Panel." + name, General, (int)stored);

        Project.Initialize();

        UnitConverter.ConvertToGeneralUnit(variable.Value).ShouldBe(stored, "layout must read the same unit");
        bool hasCounterpart = Enum.GetValues<PositionUnitType>().Any(unit =>
            UnitConverter.ConvertToGeneralUnit(unit) == stored && (name == "YUnits" || unit != PositionUnitType.PixelsFromCenterYInverted));
        variable.Type.ShouldBe(hasCounterpart ? Position : General);
        variable.Value.ShouldBeOfType(hasCounterpart ? typeof(PositionUnitType) : typeof(GeneralUnitType));
    }

    [Theory]
    [InlineData("Panel.XUnits", GeneralUnitType.PixelsFromLarge, PositionUnitType.PixelsFromRight)]
    [InlineData("Panel.YUnits", GeneralUnitType.PixelsFromSmall, PositionUnitType.PixelsFromTop)]
    [InlineData("Panel.GradientX2Units", GeneralUnitType.PixelsFromMiddle, PositionUnitType.PixelsFromCenterX)]
    [InlineData("Panel.GradientY1Units", GeneralUnitType.Percentage, PositionUnitType.PercentageHeight)]
    public void Initialize_UsesTheVariablesOwnAxis(string name, GeneralUnitType stored, PositionUnitType expected)
    {
        VariableSave variable = AddToHud(name, General, (int)stored);

        Project.Initialize();

        variable.Value.ShouldBe(expected);
    }

    [Fact]
    public void Initialize_SizeUnitStoredWithAnotherUnitType_KeepsItsNumber()
    {
        // The runtimes set WidthUnits by number, whatever enum the value is.
        VariableSave variable = AddToHud("Panel.WidthUnits", Position, (int)DimensionUnitType.RelativeToParent);

        Project.Initialize();

        variable.Type.ShouldBe(nameof(DimensionUnitType));
        variable.Value.ShouldBe(DimensionUnitType.RelativeToParent);
    }

    [Fact]
    public void Initialize_ExposedAndStandardOwnUnits_AreConvertedToo()
    {
        StandardElementSave rectangle = Project.StandardElements.Single(item => item.Name == "NineSlice");
        VariableSave own = Stored("YUnits", General, 1);
        rectangle.DefaultState!.Variables.Add(own);
        VariableSave exposed = AddToHud("Panel.YUnits", General, 1);
        exposed.ExposedAsName = "PanelUnits";
        ScreenSave screen = new ScreenSave { Name = "Main" };
        VariableSave throughExposed = Stored("HudInstance.PanelUnits", General, 1);
        StateSave state = new StateSave { Name = "Default" };
        state.Variables.Add(throughExposed);
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "HudInstance", BaseType = "Hud" });
        Project.Screens.Add(screen);

        Project.Initialize();

        foreach (VariableSave variable in new[] { own, exposed, throughExposed })
        {
            variable.Type.ShouldBe(Position, variable.Name);
            variable.Value.ShouldBe(PositionUnitType.PixelsFromBottom, variable.Name);
        }
    }

    [Fact]
    public void Initialize_CustomVariableDeclaredGeneral_TakesTheGeneralUnit()
    {
        AddToHud("MyUnits", General, 0).IsCustomVariable = true;
        ComponentSave derived = new ComponentSave { Name = "Derived", BaseType = "Hud" };
        VariableSave variable = Stored("MyUnits", Position, (int)PositionUnitType.PixelsFromBottom);
        derived.States.Add(new StateSave { Name = "Default" });
        derived.DefaultState!.Variables.Add(variable);
        Project.Components.Add(derived);

        Project.Initialize();

        variable.Type.ShouldBe(General);
        variable.Value.ShouldBe(GeneralUnitType.PixelsFromLarge);
    }

    [Fact]
    public void Initialize_CircularBaseTypeAndSelfExposure_DoNotRecurseForever()
    {
        VariableSave variable = AddToHud("Self.Loop", General, 1);
        variable.ExposedAsName = "Loop";
        ComponentSave hud = Project.Components.Single();
        hud.BaseType = "Hud";
        hud.Instances.Add(new InstanceSave { Name = "Self", BaseType = "Hud" });
        hud.DefaultState!.Variables.Add(Stored("OwnUnits", General, 1));

        Should.NotThrow(() => Project.Initialize());

        variable.Type.ShouldBe(General);
    }

    [Fact]
    public void Load_ConvertsWithoutCountingAsAChangeOrTouchingTheFile()
    {
        using TempFolder folder = new TempFolder();
        string projectPath = Path.Combine(folder.Path, "Game.gumx");
        new ProjectCreator().Create(projectPath);
        string componentPath = Path.Combine(folder.Path, "Components", "Hud.gucx");
        GumProjectSave saved = GumProjectSave.Load(projectPath);
        saved.Initialize();
        ComponentSave hud = CreateHud("Rectangle");
        saved.Components.Add(hud);
        saved.ComponentReferences.Add(new ElementReference { Name = "Hud", ElementType = ElementType.Component });
        hud.DefaultState!.Variables.Add(Stored("Panel.YUnits", Position, (int)PositionUnitType.PixelsFromBottom));
        saved.Initialize();
        saved.Save(projectPath, saveElements: true);
        string withGeneral = File.ReadAllText(componentPath).Replace(
            "Type=\"PositionUnitType\" Name=\"Panel.YUnits\"", "Type=\"GeneralUnitType\" Name=\"Panel.YUnits\"").Replace(
            ">5</Value>", ">1</Value>");
        withGeneral.ShouldContain("GeneralUnitType");
        File.WriteAllText(componentPath, withGeneral);

        GumProjectSave loaded = GumProjectSave.Load(projectPath);
        List<string> modifications = new List<string>();
        bool wasModified = loaded.Initialize(modifications: modifications);

        wasModified.ShouldBeFalse(string.Join(", ", modifications));
        loaded.Components.Single().DefaultState!.GetVariableSave("Panel.YUnits")!.Value.ShouldBe(PositionUnitType.PixelsFromBottom);
        File.ReadAllText(componentPath).ShouldBe(withGeneral);
    }

    // A behavior keeps the type it requires, so a component whose variable got its declared type must still satisfy it.
    [Theory]
    [InlineData("Panel.YUnits", General, General, false)]
    [InlineData("Panel.YUnits", Position, General, false)]
    [InlineData("Panel.WidthUnits", General, General, false)]
    [InlineData("Panel.YUnits", General, "Gum.Converters.GeneralUnitType", false)]
    [InlineData("Panel.YUnits", General, Position, false)]
    [InlineData("Panel.XUnits", Position, nameof(DimensionUnitType), true)]
    [InlineData("Panel.X", "float", General, true)]
    public void BehaviorRequiringAUnitType_ReportsOnlyAnotherKindOfVariable(
        string name, string storedType, string requiredType, bool isError)
    {
        VariableSave exposed = AddToHud(name, storedType, 1);
        exposed.ExposedAsName = "Exposed";
        RequireOnHud("Exposed", requiredType);

        Project.Initialize();

        HudErrorCodes().Contains("GUM0033").ShouldBe(isError);
    }

    [Fact]
    public void BehaviorRequiringPositionUnits_StillReportsACustomGeneralVariable()
    {
        AddToHud("MyUnits", General, 1).IsCustomVariable = true;
        RequireOnHud("MyUnits", Position);

        Project.Initialize();

        HudErrorCodes().ShouldContain("GUM0033");
    }

    [Fact]
    public void RenameExposedUnits_KeepsAStateValueWithNoCounterpart()
    {
        VariableSave exposed = AddToHud("Panel.XUnits", General, (int)GeneralUnitType.PixelsFromLarge);
        exposed.ExposedAsName = "PanelUnits";
        ComponentSave screenPart = new ComponentSave { Name = "Outer", BaseType = "Container" };
        screenPart.States.Add(new StateSave { Name = "Default" });
        screenPart.Instances.Add(new InstanceSave { Name = "HudInstance", BaseType = "Hud" });
        VariableSave onInstance = Stored("HudInstance.PanelUnits", General, (int)GeneralUnitType.PercentageOfFile);
        screenPart.DefaultState!.Variables.Add(onInstance);
        Project.Components.Add(screenPart);
        Project.Initialize();

        new RenameReferenceApplier().RenameVariableInElement(
            screenPart, "HudInstance.PanelUnits", "HudInstance.Units", exposed.Type, renameExposedName: false);

        onInstance.Name.ShouldBe("HudInstance.Units");
        onInstance.Value.ShouldBe(GeneralUnitType.PercentageOfFile);
        onInstance.Type.ShouldBe(General);
    }

    private void RequireOnHud(string variableName, string type)
    {
        BehaviorSave behavior = new BehaviorSave { Name = "HudBehavior" };
        behavior.RequiredVariables.Variables.Add(new VariableSave { Name = variableName, Type = type });
        Project.Behaviors.Add(behavior);
        Project.Components.Single().Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior.Name });
    }

    private List<string> HudErrorCodes() =>
        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(Project.Components.Single(), Project)
            .Select(error => error.Code ?? "").ToList();

    private VariableSave AddToHud(string name, string type, int value)
    {
        ComponentSave hud = CreateHud("NineSlice");
        if (name.Contains("Gradient"))
        {
            hud.Instances.Single().BaseType = "Rectangle";
            StandardElementSave rectangle = new StandardElementSave { Name = "Rectangle" };
            rectangle.States.Add(new StateSave { Name = "Default" });
            Project.StandardElements.Add(rectangle);
        }
        VariableSave variable = Stored(name, type, value);
        hud.DefaultState!.Variables.Add(variable);
        Project.Components.Add(hud);
        return variable;
    }

    private static ComponentSave CreateHud(string panelType)
    {
        ComponentSave hud = new ComponentSave { Name = "Hud", BaseType = "Container" };
        hud.States.Add(new StateSave { Name = "Default" });
        hud.Instances.Add(new InstanceSave { Name = "Panel", BaseType = panelType });
        return hud;
    }

    // As it is read from a file: the enum's number.
    private static VariableSave Stored(string name, string type, int value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("UnitVariableTypesTests").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
