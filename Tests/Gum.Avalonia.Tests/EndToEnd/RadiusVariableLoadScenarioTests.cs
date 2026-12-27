using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Opening a project turns an old Circle's Radius into its size, and keeps any other variable called Radius (#9946).
/// </summary>
[Trait("Category", "EndToEnd")]
public class RadiusVariableLoadScenarioTests
{
    [AvaloniaFact]
    public void OpeningAProject_ConvertsACirclesRadius_AndKeepsACornerRadiusExposedAsRadius()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumRadiusVariableLoad");
        ComponentSave card = fixture.AddComponent("Card");
        fixture.AddInstance(card, "Box", "Rectangle");
        card.DefaultState!.Variables.Add(
            new VariableSave { Name = "Box.CornerRadius", Type = "float", Value = 20f, SetsValue = true, ExposedAsName = "Radius" });
        ScreenSave screen = fixture.AddScreen("Menu");
        fixture.AddInstance(screen, "CardA", "Card");
        fixture.AddInstance(screen, "OldCircle", "Circle");
        StateSave state = screen.DefaultState!;
        state.SetValue("CardA.Width", 80f, "float");
        state.SetValue("CardA.Height", 40f, "float");
        state.SetValue("CardA.Radius", 7f, "float");
        state.SetValue("OldCircle.Radius", 10f, "float");

        fixture.SaveAndReload();

        StateSave loaded = fixture.Project.Screens.Single().DefaultState!;
        loaded.GetValue("CardA.Radius").ShouldBe(7f);
        loaded.GetValue("CardA.Width").ShouldBe(80f);
        loaded.GetValue("CardA.Height").ShouldBe(40f);
        loaded.GetValue("OldCircle.Radius").ShouldBeNull();
        loaded.GetValue("OldCircle.Width").ShouldBe(20f);
        loaded.GetValue("OldCircle.Height").ShouldBe(20f);
    }
}
