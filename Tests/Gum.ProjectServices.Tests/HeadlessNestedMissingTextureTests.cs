using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #9459: GUM0050 for a Sprite inside a component instance, whose texture or visibility an outer element changes.
/// </summary>
public class HeadlessNestedMissingTextureTests : BaseTestClass
{
    private static VariableSave Variable(string name, object value, string? exposedAs = null) =>
        new VariableSave { Name = name, Type = value is bool ? "bool" : "string", Value = value, SetsValue = true, ExposedAsName = exposedAs };

    private static InstanceSave Instance(string name, string baseType, bool definedByBase = false) =>
        new InstanceSave { Name = name, BaseType = baseType, DefinedByBase = definedByBase };

    private static T Fill<T>(T element, InstanceSave[] instances, VariableSave[] variables) where T : ElementSave
    {
        element.Instances.AddRange(instances);
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        state.Variables.AddRange(variables);
        element.States.Add(state);
        return element;
    }

    private ComponentSave AddComponent(string name, InstanceSave[] instances, params VariableSave[] variables)
    {
        ComponentSave component = Fill(new ComponentSave { Name = name, BaseType = "Container" }, instances, variables);
        Project.Components.Add(component);
        return component;
    }

    private void AddScreen(InstanceSave[] instances, params VariableSave[] variables) =>
        Project.Screens.Add(Fill(new ScreenSave { Name = "Holder" }, instances, variables));

    private static void AddCategoryState(ElementSave element, string category, string stateName, params VariableSave[] variables)
    {
        StateSave state = new StateSave { Name = stateName };
        state.Variables.AddRange(variables);
        StateSaveCategory categorySave = new StateSaveCategory { Name = category };
        categorySave.States.Add(state);
        element.Categories.Add(categorySave);
    }

    /// <summary>IconType holds a Sprite named ItemIcon; RowType holds an IconType named Icon.</summary>
    private (ComponentSave IconType, ComponentSave RowType) AddIconAndRow(params VariableSave[] iconVariables) =>
        (AddComponent("IconType", new[] { Instance("ItemIcon", "Sprite") }, iconVariables),
         AddComponent("RowType", new[] { Instance("Icon", "IconType") }));

    /// <summary>
    /// Every GUM0050 in the project as "Element: Instance". Initialized first, as gumcli and a game do after loading:
    /// that sorts each state's variables by name, so the listing order in the file does not matter.
    /// </summary>
    private string[] GetReported()
    {
        ObjectFinder.Self.GumProjectSave = Project;
        Project.Initialize(tolerateMissingDefaultStates: true);
        return new HeadlessErrorChecker(new DefaultTypeResolver()) { ReportsMissingTextures = true }
            .GetAllErrors(Project).Where(e => e.Code == "GUM0050")
            .Select(e => e.ElementName + ": " + e.Details.ShouldBeOfType<MissingTextureDetails>().InstanceName)
            .ToArray();
    }

    [Fact]
    public void GetAllErrors_ScreenClearsNestedSourceFile_ShouldReportEachNestedSprite()
    {
        AddIconAndRow(Variable("ItemIcon.SourceFile", "icon.png"));
        AddScreen(new[] { Instance("Single1", "IconType"), Instance("Row1", "RowType"), Instance("Untouched", "RowType") },
            Variable("Single1.ItemIcon.SourceFile", ""),
            Variable("Row1.Icon.ItemIcon.SourceFile", ""));

        GetReported().ShouldBe(new[] { "Holder: Single1.ItemIcon", "Holder: Row1.Icon.ItemIcon" });
    }

    [Theory]
    [InlineData("")]
    [InlineData("other.png")]
    public void GetAllErrors_SourceFileSetThroughExposedVariable_ShouldReportOnlyWhenEmpty(string sourceFile)
    {
        (_, ComponentSave rowType) = AddIconAndRow(Variable("ItemIcon.SourceFile", "icon.png", exposedAs: "IconSource"));
        rowType.DefaultState!.Variables.Add(
            new VariableSave { Name = "Icon.IconSource", Type = "string", SetsValue = false, ExposedAsName = "RowSource" });
        AddScreen(new[] { Instance("Single1", "IconType"), Instance("Row1", "RowType") },
            Variable("Single1.IconSource", sourceFile),
            Variable("Row1.RowSource", sourceFile));

        GetReported().ShouldBe(sourceFile == ""
            ? new[] { "Holder: Single1.ItemIcon", "Holder: Row1.Icon.ItemIcon" }
            : Array.Empty<string>());
    }

    [Theory]
    [InlineData("SourceFile", "other.png")]
    [InlineData("RenderTargetTextureSource", "Panel")]
    public void GetAllErrors_ScreenSuppliesTheTextureTheComponentLacks_ShouldReportOnlyTheComponent(string variable, string value)
    {
        AddIconAndRow();
        AddScreen(new[] { Instance("Single1", "IconType"), Instance("Row1", "RowType") },
            Variable("Single1.ItemIcon." + variable, value),
            Variable("Row1.Icon.ItemIcon." + variable, value));

        GetReported().ShouldBe(new[] { "IconType: ItemIcon" });
    }

    [Fact]
    public void GetAllErrors_ComponentLacksTheTextureAndNothingOverridesIt_ShouldReportOnlyTheComponent()
    {
        AddIconAndRow();
        AddScreen(new[] { Instance("Single1", "IconType"), Instance("Row1", "RowType") });

        GetReported().ShouldBe(new[] { "IconType: ItemIcon" });
    }

    [Fact]
    public void GetAllErrors_ScreenShowsAHiddenNestedSprite_ShouldReportIt()
    {
        AddIconAndRow(Variable("ItemIcon.Visible", false));
        AddScreen(new[] { Instance("Shown", "RowType"), Instance("Hidden", "RowType") },
            Variable("Shown.Icon.ItemIcon.Visible", true));

        GetReported().ShouldBe(new[] { "Holder: Shown.Icon.ItemIcon" });
    }

    [Theory]
    [InlineData("Row1.Visible")]
    [InlineData("Row1.Icon.Visible")]
    [InlineData("Row1.Icon.ItemIcon.Visible")]
    public void GetAllErrors_ClearedSpriteHiddenAtAnyLevel_ShouldNotReport(string hiddenVariable)
    {
        AddIconAndRow(Variable("ItemIcon.SourceFile", "icon.png"));
        AddScreen(new[] { Instance("Row1", "RowType") },
            Variable("Row1.Icon.ItemIcon.SourceFile", ""),
            Variable(hiddenVariable, false));

        GetReported().ShouldBeEmpty();
    }

    [Fact]
    public void GetAllErrors_CategoryStatePickedByTheScreen_ShouldUseItsValues()
    {
        (ComponentSave iconType, ComponentSave rowType) = AddIconAndRow(Variable("ItemIcon.SourceFile", "icon.png"));
        AddCategoryState(iconType, "Look", "Empty", Variable("ItemIcon.SourceFile", ""));
        // A state of the row picks a state of the icon inside it.
        AddCategoryState(rowType, "RowLook", "NoIcon", Variable("Icon.LookState", "Empty"));
        AddScreen(new[] { Instance("Single1", "IconType"), Instance("Row1", "RowType"), Instance("Refilled", "RowType") },
            Variable("Single1.LookState", "Empty"),
            Variable("Row1.RowLookState", "NoIcon"),
            Variable("Refilled.RowLookState", "NoIcon"),
            Variable("Refilled.Icon.ItemIcon.SourceFile", "other.png"));

        GetReported().ShouldBe(new[] { "Holder: Single1.ItemIcon", "Holder: Row1.Icon.ItemIcon" });
    }

    [Fact]
    public void GetAllErrors_CategoryStateSuppliesTheTexture_ShouldReportOnlyTheComponent()
    {
        (ComponentSave iconType, _) = AddIconAndRow();
        AddCategoryState(iconType, "Look", "Filled", Variable("ItemIcon.SourceFile", "icon.png"));
        AddScreen(new[] { Instance("Row1", "RowType") }, Variable("Row1.Icon.LookState", "Filled"));

        GetReported().ShouldBe(new[] { "IconType: ItemIcon" });
    }

    [Fact]
    public void GetAllErrors_DerivedComponentClearsInheritedTextures_ShouldReportOnTheDerivedComponentOnly()
    {
        AddComponent("IconType", new[] { Instance("ItemIcon", "Sprite") }, Variable("ItemIcon.SourceFile", "icon.png"));
        AddComponent("Card", new[] { Instance("Direct", "Sprite"), Instance("Nested", "IconType") },
            Variable("Direct.SourceFile", "card.png"));
        ComponentSave derived = AddComponent("ClearedCard",
            new[] { Instance("Direct", "Sprite", definedByBase: true), Instance("Nested", "IconType", definedByBase: true) },
            Variable("Direct.SourceFile", ""),
            Variable("Nested.ItemIcon.SourceFile", ""));
        derived.BaseType = "Card";
        AddScreen(new[] { Instance("Base1", "Card"), Instance("Derived1", "ClearedCard") });

        GetReported().ShouldBe(new[] { "ClearedCard: Direct", "ClearedCard: Nested.ItemIcon" });
    }

    [Fact]
    public void GetAllErrors_NestedComponentDerivesFromSprite_ShouldFollowItsOwnTexture()
    {
        ComponentSave texturedSprite = AddComponent("TexturedSprite", Array.Empty<InstanceSave>(), Variable("SourceFile", "icon.png"));
        texturedSprite.BaseType = "Sprite";
        AddComponent("Frame", new[] { Instance("Picture", "TexturedSprite") });
        AddScreen(new[] { Instance("Kept", "Frame"), Instance("Cleared", "Frame") },
            Variable("Cleared.Picture.SourceFile", ""));

        GetReported().ShouldBe(new[] { "Holder: Cleared.Picture" });
    }

    [Fact]
    public void GetAllErrors_ClearedSpriteInsideASlotInstance_ShouldReportIt()
    {
        AddIconAndRow(Variable("ItemIcon.SourceFile", "icon.png"));
        InstanceSave slot = Instance("Slot", "IconType");
        slot.IsSlot = true;
        AddComponent("Panel", new[] { slot });
        AddScreen(new[] { Instance("Panel1", "Panel"), Instance("Child", "IconType") },
            Variable("Child.Parent", "Panel1.Slot"),
            Variable("Panel1.Slot.ItemIcon.SourceFile", ""));

        GetReported().ShouldBe(new[] { "Holder: Panel1.Slot.ItemIcon" });
    }

    [Fact]
    public void GetAllErrors_ComponentContainsItself_ShouldEnd()
    {
        AddComponent("Loop", new[] { Instance("Icon", "Sprite"), Instance("Inner", "Loop") }, Variable("Icon.SourceFile", "icon.png"));
        AddScreen(new[] { Instance("Loop1", "Loop") }, Variable("Loop1.Icon.SourceFile", ""));

        GetReported().ShouldBe(new[] { "Holder: Loop1.Icon" });
    }

    [Fact]
    public void GetAllErrors_InstanceTypeWithNoDefaultState_ShouldNotThrow()
    {
        Project.Components.Add(new ComponentSave { Name = "Stateless" });
        AddIconAndRow(Variable("ItemIcon.SourceFile", "icon.png"));
        AddScreen(new[] { Instance("Broken", "Stateless"), Instance("Row1", "RowType") },
            Variable("Broken.LookState", "Any"),
            Variable("Row1.Icon.ItemIcon.SourceFile", ""));

        GetReported().ShouldBe(new[] { "Holder: Row1.Icon.ItemIcon" });
    }
}
