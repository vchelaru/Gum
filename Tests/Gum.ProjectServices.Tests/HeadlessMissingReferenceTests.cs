using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Tests.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #7119: GUM0027 and GUM0028 must not appear for what the Gum tool itself saves.
/// </summary>
public class HeadlessMissingReferenceTests : BaseTestClass
{
    private ComponentSave AddComponentWithLeftoverVariable()
    {
        ComponentSave component = new ComponentSave { Name = "IconButton", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        state.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = "hi", SetsValue = true });
        component.States.Add(state);
        Project.Components.Add(component);
        return component;
    }

    [Fact]
    public void GetErrorsFor_VariableOfMissingInstance_ShouldNotReportGum0027ByDefault()
    {
        ComponentSave component = AddComponentWithLeftoverVariable();
        HeadlessErrorChecker sut = new HeadlessErrorChecker(new DefaultTypeResolver());

        sut.GetErrorsFor(component, Project).ShouldNotContain(e => e.Code == "GUM0027");
        sut.GetAllErrors(Project).ShouldNotContain(e => e.Code == "GUM0027");
    }

    [Fact]
    public void GetErrorsFor_VariableOfMissingInstance_ShouldReportGum0027WarningWhenRequested()
    {
        ComponentSave component = AddComponentWithLeftoverVariable();
        HeadlessErrorChecker sut = new HeadlessErrorChecker(new DefaultTypeResolver()) { ReportsLeftoverInstanceVariables = true };

        ErrorResult error = sut.GetErrorsFor(component, Project).Single(e => e.Code == "GUM0027");

        error.Severity.ShouldBe(ErrorSeverity.Warning);
    }

    // #8765: "Bar.FillArea.Visible" where Bar exists but its type has no FillArea.
    private ScreenSave AddScreenWithNestedVariable(string nestedVariableName)
    {
        ComponentSave barType = new ComponentSave { Name = "MyBar", BaseType = "Container" };
        barType.States.Add(new StateSave { Name = "Default", ParentContainer = barType });
        barType.Instances.Add(new InstanceSave { Name = "Extra", BaseType = "Text" });
        Project.Components.Add(barType);

        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        screen.Instances.Add(new InstanceSave { Name = "Bar", BaseType = "MyBar" });
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        state.Variables.Add(new VariableSave { Name = nestedVariableName, Type = "bool", Value = false, SetsValue = true });
        screen.States.Add(state);
        Project.Screens.Add(screen);
        return screen;
    }

    [Fact]
    public void GetErrorsFor_VariableOfMissingNestedInstance_ShouldReportGum0027WarningWhenRequested()
    {
        ScreenSave screen = AddScreenWithNestedVariable("Bar.FillArea.Visible");
        HeadlessErrorChecker sut = new HeadlessErrorChecker(new DefaultTypeResolver()) { ReportsLeftoverInstanceVariables = true };

        ErrorResult error = sut.GetErrorsFor(screen, Project).Single(e => e.Code == "GUM0027");

        error.Severity.ShouldBe(ErrorSeverity.Warning);
        error.Message.ShouldBe("\"MyScreen\" sets \"Bar.FillArea.Visible\" in state \"Default\", but \"Bar\"'s type (\"MyBar\") has no instance named \"FillArea\". The value is ignored.");
        error.Details.ShouldBeOfType<StateVariableDetails>().VariableName.ShouldBe("Bar.FillArea.Visible");
    }

    [Fact]
    public void GetErrorsFor_VariableOfExistingNestedInstance_ShouldNotReportGum0027()
    {
        ScreenSave screen = AddScreenWithNestedVariable("Bar.Extra.Visible");
        HeadlessErrorChecker sut = new HeadlessErrorChecker(new DefaultTypeResolver()) { ReportsLeftoverInstanceVariables = true };

        sut.GetErrorsFor(screen, Project).ShouldNotContain(e => e.Code == "GUM0027");
    }

    [Fact]
    public void GetErrorsFor_VariableOfMissingNestedInstance_ShouldNotReportGum0027ByDefault()
    {
        ScreenSave screen = AddScreenWithNestedVariable("Bar.FillArea.Visible");
        HeadlessErrorChecker sut = new HeadlessErrorChecker(new DefaultTypeResolver());

        sut.GetErrorsFor(screen, Project).ShouldNotContain(e => e.Code == "GUM0027");
    }

    // The Icon step is found through Middle's base. SliceId is a variable Sprite does not declare.
    [Theory]
    [InlineData("", null)]
    [InlineData("Image", "but \"Entry.Item1.Icon\"'s type (\"IconType\") has no instance named \"Image\"")]
    [InlineData("Icon", "but \"Entry.Item1\"'s type (\"Middle\") has no instance named \"Icon\"")]
    public void GetErrorsFor_VariablesFourInstancesDeep_ShouldReportTheDeepestMissingStepOnce(string missingInstance, string? expectedInMessage)
    {
        ComponentSave iconType = EditingTestProject.AddComponent(Project, "IconType");
        EditingTestProject.AddInstance(iconType, missingInstance == "Image" ? "Picture" : "Image", "Sprite");
        ComponentSave middleBase = EditingTestProject.AddComponent(Project, "MiddleBase");
        if (missingInstance != "Icon")
        {
            EditingTestProject.AddInstance(middleBase, "Icon", "IconType");
        }
        EditingTestProject.AddComponent(Project, "Middle", "MiddleBase");
        EditingTestProject.AddInstance(EditingTestProject.AddComponent(Project, "Outer"), "Item1", "Middle");
        ScreenSave screen = EditingTestProject.AddScreen(Project, "MyScreen");
        EditingTestProject.AddInstance(screen, "Entry", "Outer");
        screen.DefaultState!.SetValue("Entry.Item1.Icon.Image.SourceFile", "a.png", "string");
        screen.DefaultState!.SetValue("Entry.Item1.Icon.Image.SliceId", 182, "int");
        HeadlessErrorChecker sut = new HeadlessErrorChecker(new DefaultTypeResolver()) { ReportsLeftoverInstanceVariables = true };

        IReadOnlyList<ErrorResult> errors = sut.GetErrorsFor(screen, Project);

        errors.Select(error => error.Code).ShouldBe(expectedInMessage == null ? Array.Empty<string>() : new[] { "GUM0027" },
            string.Join(" | ", errors.Select(error => error.Message)));
        if (expectedInMessage != null)
        {
            errors[0].Message.ShouldContain(expectedInMessage);
        }
    }

    // The type of an exposed variable is the type of what it exposes. After the category it exposes is renamed, the
    // tool leaves the old name on the instance's variable.
    [Fact]
    public void GetErrorsFor_ExposedStateVariableWithRenamedCategoryType_ShouldNotReportGum0028()
    {
        ComponentSave icon = new ComponentSave { Name = "Icon", BaseType = "Container" };
        icon.States.Add(new StateSave { Name = "Default", ParentContainer = icon });
        icon.Categories.Add(new StateSaveCategory { Name = "Shape" });

        ComponentSave button = new ComponentSave { Name = "Button", BaseType = "Container" };
        button.Instances.Add(new InstanceSave { Name = "Glyph", BaseType = "Icon" });
        StateSave buttonState = new StateSave { Name = "Default", ParentContainer = button };
        buttonState.Variables.Add(new VariableSave
        {
            Name = "Glyph.ShapeState", Type = "Shape", Value = null, SetsValue = true, ExposedAsName = "GlyphKind"
        });
        button.States.Add(buttonState);

        ScreenSave title = new ScreenSave { Name = "Title" };
        title.Instances.Add(new InstanceSave { Name = "OkButton", BaseType = "Button" });
        StateSave titleState = new StateSave { Name = "Default", ParentContainer = title };
        titleState.Variables.Add(new VariableSave { Name = "OkButton.GlyphKind", Type = "Kind", Value = "Square", SetsValue = true });
        title.States.Add(titleState);

        Project.Components.Add(icon);
        Project.Components.Add(button);
        Project.Screens.Add(title);

        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(title, Project)
            .ShouldNotContain(e => e.Code == "GUM0028");
    }

    private ScreenSave BuildScreenWithUnknownTypedInstanceVariable(string? exposedOnButton, string? exposedOnOther)
    {
        ComponentSave button = new ComponentSave { Name = "Button", BaseType = "Container" };
        StateSave buttonState = new StateSave { Name = "Default", ParentContainer = button };
        if (exposedOnButton != null)
        {
            buttonState.Variables.Add(new VariableSave { Name = "Container.Text", Type = "string", Value = "", SetsValue = true, ExposedAsName = exposedOnButton });
        }
        button.States.Add(buttonState);

        ComponentSave other = new ComponentSave { Name = "Other", BaseType = "Container" };
        StateSave otherState = new StateSave { Name = "Default", ParentContainer = other };
        if (exposedOnOther != null)
        {
            otherState.Variables.Add(new VariableSave { Name = "Container.Text", Type = "string", Value = "", SetsValue = true, ExposedAsName = exposedOnOther });
        }
        other.States.Add(otherState);

        ScreenSave title = new ScreenSave { Name = "Title" };
        title.Instances.Add(new InstanceSave { Name = "OkButton", BaseType = "Button" });
        StateSave titleState = new StateSave { Name = "Default", ParentContainer = title };
        titleState.Variables.Add(new VariableSave { Name = "OkButton.GlyphKind", Type = "Blorp", Value = "x", SetsValue = true });
        title.States.Add(titleState);

        Project.Components.Add(button);
        Project.Components.Add(other);
        Project.Screens.Add(title);
        return title;
    }

    [Fact]
    public void GetErrorsFor_NonExposedVariableWithUnknownType_ShouldReportGum0028()
    {
        ScreenSave title = BuildScreenWithUnknownTypedInstanceVariable(exposedOnButton: null, exposedOnOther: null);

        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(title, Project)
            .ShouldContain(e => e.Code == "GUM0028");
    }

    [Fact]
    public void GetErrorsFor_NameExposedOnADifferentComponent_ShouldReportGum0028()
    {
        ScreenSave title = BuildScreenWithUnknownTypedInstanceVariable(exposedOnButton: null, exposedOnOther: "GlyphKind");

        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(title, Project)
            .ShouldContain(e => e.Code == "GUM0028");
    }

    [Fact]
    public void GetErrorsFor_NameExposedOnTheInstancesType_ShouldNotReportGum0028()
    {
        ScreenSave title = BuildScreenWithUnknownTypedInstanceVariable(exposedOnButton: "GlyphKind", exposedOnOther: null);

        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(title, Project)
            .ShouldNotContain(e => e.Code == "GUM0028");
    }
}
