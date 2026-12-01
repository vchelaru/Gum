using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;
using System;
using System.IO;
using Xunit;
using Text = SkiaGum.Text;

namespace SkiaGum.Tests.Forms;

/// <summary>
/// A Text component with a non-Label Forms behavior builds as a DefaultFromFileTextRuntime (a TextRuntime)
/// holding a Text renderable, so its Text values reach that renderable on Skia.
/// </summary>
public class TextRootedFormsComponentValuesSkiaTests : BaseTestClass
{
    // Font values (Font, FontSize, IsBold, ...) are not here: they live on TextRuntime only (#8718).
    public static TheoryData<string, string, object, object> TextValues => new()
    {
        { "FontScale", "float", 2f, 2f },
        { "HorizontalAlignment", "HorizontalAlignment", HorizontalAlignment.Right, HorizontalAlignment.Right },
        { "VerticalAlignment", "VerticalAlignment", VerticalAlignment.Bottom, VerticalAlignment.Bottom },
        { "LineHeightMultiplier", "float", 1.5f, 1.5f },
        { "MaxLettersToShow", "int?", 3, 3 },
        { "MaxNumberOfLines", "int?", 2, 2 },
        { "TextOverflowHorizontalMode", "TextOverflowHorizontalMode", TextOverflowHorizontalMode.EllipsisLetter, true },
        { "Red", "int", 40, 40 },
        { "Green", "int", 50, 50 },
        { "Blue", "int", 30, 30 },
        { "Alpha", "int", 60, 60 },
        { "Color", "Color", System.Drawing.Color.FromArgb(70, 10, 20, 30), new SKColor(10, 20, 30, 70) },
        { "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive, Gum.RenderingLibrary.Blend.Additive },
    };

    [Theory]
    [MemberData(nameof(TextValues))]
    public void ByName_TextRootWithButtonBehavior_DefaultStateValue_ReachesRenderable(string variable, string type, object value, object expected)
    {
        GraphicalUiElement visual = Build(defaultValues: [Authored(variable, type, value)], categoryValues: []);

        visual.ShouldBeAssignableTo<Gum.GueDeriving.TextRuntime>();
        ReadBack(visual, variable).ShouldBe(expected);
    }

    [Fact]
    public void ByName_TextRootWithButtonBehavior_FontScale_RelaysOutSizedToChildren()
    {
        GraphicalUiElement visual = Build(
            defaultValues:
            [
                Authored("Text", "string", "Hello"),
                Authored("WidthUnits", "DimensionUnitType", Gum.DataTypes.DimensionUnitType.RelativeToChildren),
                Authored("Width", "float", 0f),
            ],
            categoryValues: []);
        float widthBefore = visual.GetAbsoluteWidth();

        visual.SetProperty("FontScale", 2f);

        visual.GetAbsoluteWidth().ShouldBeGreaterThan(widthBefore);
    }

    [Theory]
    [MemberData(nameof(TextValues))]
    public void ByName_TextRootWithButtonBehavior_CategoryStateValue_ReachesRenderable(string variable, string type, object value, object expected)
    {
        GraphicalUiElement visual = Build(defaultValues: [], categoryValues: [Authored(variable, type, value)]);

        visual.ApplyState("Look", "Changed");

        ReadBack(visual, variable).ShouldBe(expected);
    }

    private static object? ReadBack(GraphicalUiElement visual, string variable)
    {
        Text text = visual.RenderableComponent.ShouldBeOfType<Text>();
        string member = variable == "TextOverflowHorizontalMode" ? nameof(Text.IsTruncatingWithEllipsisOnLastLine) : variable;
        return typeof(Text).GetProperty(member).ShouldNotBeNull().GetValue(text);
    }

    private static VariableSave Authored(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static GraphicalUiElement Build(VariableSave[] defaultValues, VariableSave[] categoryValues)
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        // The template's Text standard names a .ttf the test output does not hold; the root is a TextRuntime, so it loads it.
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = new ComponentSave { Name = "TextButton", BaseType = "Text" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.AddRange(defaultValues);
        component.States.Add(defaultState);
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        StateSave changed = new StateSave { Name = "Changed", ParentContainer = component };
        changed.Variables.AddRange(categoryValues);
        category.States.Add(changed);
        component.Categories.Add(category);
        project.Components.Add(component);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        return component.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
    }

    private static string LocateRepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GumFull.sln")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"Could not locate GumFull.sln by walking up from {AppContext.BaseDirectory}.");
    }
}
