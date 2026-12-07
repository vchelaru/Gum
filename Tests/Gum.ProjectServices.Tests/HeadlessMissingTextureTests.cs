using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8957: GUM0050, a visible Sprite or NineSlice with no texture, reported only when the caller opts in.
/// </summary>
public class HeadlessMissingTextureTests : BaseTestClass
{
    private ScreenSave AddScreenWithInstance(string instanceBaseType, params VariableSave[] variables)
    {
        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        screen.Instances.Add(new InstanceSave { Name = "Icon", BaseType = instanceBaseType });
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        state.Variables.AddRange(variables);
        screen.States.Add(state);
        Project.Screens.Add(screen);
        return screen;
    }

    private static VariableSave Variable(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static HeadlessErrorChecker CreateOptedInChecker() =>
        new HeadlessErrorChecker(new DefaultTypeResolver()) { ReportsMissingTextures = true };

    [Theory]
    [InlineData("Sprite")]
    [InlineData("NineSlice")]
    public void GetErrorsFor_VisibleInstanceWithNoTexture_ShouldReportGum0050WarningWhenRequested(string baseType)
    {
        ScreenSave screen = AddScreenWithInstance(baseType);

        ErrorResult error = CreateOptedInChecker().GetErrorsFor(screen, Project).Single(e => e.Code == "GUM0050");

        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.ElementName.ShouldBe("MyScreen");
        MissingTextureDetails details = error.Details.ShouldBeOfType<MissingTextureDetails>();
        details.InstanceName.ShouldBe("Icon");
        details.StandardType.ShouldBe(baseType);
    }

    [Fact]
    public void GetErrorsFor_VisibleSpriteWithNoTexture_ShouldNotReportGum0050ByDefault()
    {
        ScreenSave screen = AddScreenWithInstance("Sprite");
        HeadlessErrorChecker sut = new HeadlessErrorChecker(new DefaultTypeResolver());

        sut.GetErrorsFor(screen, Project).ShouldNotContain(e => e.Code == "GUM0050");
        sut.GetAllErrors(Project).ShouldNotContain(e => e.Code == "GUM0050");
    }

    [Fact]
    public void GetErrorsFor_HiddenSprite_ShouldNotReportGum0050()
    {
        ScreenSave screen = AddScreenWithInstance("Sprite", Variable("Icon.Visible", "bool", false));

        CreateOptedInChecker().GetErrorsFor(screen, Project).ShouldNotContain(e => e.Code == "GUM0050");
    }

    [Fact]
    public void GetErrorsFor_TexturedSprite_ShouldNotReportGum0050()
    {
        ScreenSave screen = AddScreenWithInstance("Sprite", Variable("Icon.SourceFile", "string", "icon.png"));

        CreateOptedInChecker().GetErrorsFor(screen, Project).ShouldNotContain(e => e.Code == "GUM0050");
    }

    [Fact]
    public void GetErrorsFor_SpriteWithRenderTargetTextureSource_ShouldNotReportGum0050()
    {
        ScreenSave screen = AddScreenWithInstance("Sprite", Variable("Icon.RenderTargetTextureSource", "string", "Panel"));

        CreateOptedInChecker().GetErrorsFor(screen, Project).ShouldNotContain(e => e.Code == "GUM0050");
    }

    [Fact]
    public void GetErrorsFor_InstanceOfComponentWithTexture_ShouldNotReportGum0050()
    {
        ComponentSave texturedSprite = new ComponentSave { Name = "TexturedSprite", BaseType = "Sprite" };
        StateSave componentState = new StateSave { Name = "Default", ParentContainer = texturedSprite };
        componentState.Variables.Add(Variable("SourceFile", "string", "icon.png"));
        texturedSprite.States.Add(componentState);
        Project.Components.Add(texturedSprite);
        ScreenSave screen = AddScreenWithInstance("TexturedSprite");

        HeadlessErrorChecker sut = CreateOptedInChecker();

        sut.GetErrorsFor(screen, Project).ShouldNotContain(e => e.Code == "GUM0050");
        sut.GetErrorsFor(texturedSprite, Project).ShouldNotContain(e => e.Code == "GUM0050");
    }

    [Fact]
    public void GetErrorsFor_InstanceOfComponentWithNoTexture_ShouldReportGum0050()
    {
        ComponentSave emptySprite = new ComponentSave { Name = "EmptySprite", BaseType = "Sprite" };
        emptySprite.States.Add(new StateSave { Name = "Default", ParentContainer = emptySprite });
        Project.Components.Add(emptySprite);
        ScreenSave screen = AddScreenWithInstance("EmptySprite");

        HeadlessErrorChecker sut = CreateOptedInChecker();

        sut.GetErrorsFor(screen, Project).Single(e => e.Code == "GUM0050")
            .Details.ShouldBeOfType<MissingTextureDetails>().StandardType.ShouldBe("Sprite");
        // The component itself is a visible Sprite with no texture too.
        sut.GetErrorsFor(emptySprite, Project).Single(e => e.Code == "GUM0050")
            .Details.ShouldBeOfType<MissingTextureDetails>().InstanceName.ShouldBeNull();
    }

    [Fact]
    public void GetAllErrors_InstanceDefinedByBase_ShouldReportGum0050OnlyOnTheBase()
    {
        ComponentSave baseComponent = new ComponentSave { Name = "BaseCard", BaseType = "Container" };
        baseComponent.States.Add(new StateSave { Name = "Default", ParentContainer = baseComponent });
        baseComponent.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Sprite" });
        Project.Components.Add(baseComponent);

        ComponentSave derived = new ComponentSave { Name = "DerivedCard", BaseType = "BaseCard" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        derived.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Sprite", DefinedByBase = true });
        Project.Components.Add(derived);

        CreateOptedInChecker().GetAllErrors(Project).Where(e => e.Code == "GUM0050")
            .Select(e => e.ElementName).ShouldBe(new[] { "BaseCard" });
    }

    [Fact]
    public void GetAllErrors_StandardSprite_ShouldNotReportGum0050()
    {
        CreateOptedInChecker().GetAllErrors(Project).ShouldNotContain(e => e.Code == "GUM0050");
    }
}
