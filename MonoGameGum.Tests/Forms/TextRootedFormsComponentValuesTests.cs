using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.IO;
using System.Reflection;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A Text component with a non-Label Forms behavior builds as a DefaultFromFile*Runtime (not a TextRuntime)
/// holding a Text renderable. Text values other than color and blend still reach that renderable.
/// </summary>
public class TextRootedFormsComponentValuesTests : BaseTestClass
{
    // Font values (Font, FontSize, IsBold, ...) are not here: they live on TextRuntime, which this root is not.
    public static TheoryData<string, string, string, object> TextValues()
    {
        TheoryData<string, string, string, object> data = new();
        foreach (string behavior in new[] { StandardFormsBehaviorNames.ButtonBehaviorName, StandardFormsBehaviorNames.CheckBoxBehaviorName })
        {
            data.Add(behavior, "Text", "string", "Hello");
            data.Add(behavior, "FontScale", "float", 2f);
            data.Add(behavior, "HorizontalAlignment", "HorizontalAlignment", HorizontalAlignment.Right);
            data.Add(behavior, "VerticalAlignment", "VerticalAlignment", VerticalAlignment.Bottom);
            data.Add(behavior, "LineHeightMultiplier", "float", 1.5f);
            data.Add(behavior, "MaxLettersToShow", "int?", 3);
            data.Add(behavior, "MaxNumberOfLines", "int?", 2);
            data.Add(behavior, "TextOverflowHorizontalMode", "TextOverflowHorizontalMode", TextOverflowHorizontalMode.EllipsisLetter);
            data.Add(behavior, "IsBbCodeEnabled", "bool", false);
        }
        return data;
    }

    [Fact]
    public void ByName_TextRootWithButtonBehavior_AppliesTextValuesToRenderable()
    {
        InteractiveGue visual = Build(
            Authored("FontScale", "float", 2f),
            Authored("HorizontalAlignment", "HorizontalAlignment", HorizontalAlignment.Right));

        visual.ShouldNotBeAssignableTo<Gum.GueDeriving.TextRuntime>();
        Text text = visual.RenderableComponent.ShouldBeOfType<Text>();
        text.FontScale.ShouldBe(2f);
        text.HorizontalAlignment.ShouldBe(HorizontalAlignment.Right);
    }

    // Typeface holds a loaded font object, which a project file can't author, so it is set in code.
    [Fact]
    public void ByName_TextRootWithButtonBehavior_Typeface_ReachesRenderable()
    {
        InteractiveGue visual = Build();
        BitmapFont font = new BitmapFont((Microsoft.Xna.Framework.Graphics.Texture2D)null!,
            "info face=\"Arial\" size=-18\n" +
            "common lineHeight=20 base=20 scaleW=256 scaleH=256 pages=1\n" +
            "page id=0 file=\"x.png\"\n" +
            "chars count=1\n" +
            "char id=65 x=0 y=0 width=10 height=13 xoffset=0 yoffset=4 xadvance=10 page=0 chnl=15\n");

        visual.SetProperty("Typeface", font);

        visual.RenderableComponent.ShouldBeOfType<Text>().BitmapFont.ShouldBeSameAs(font);
    }

    [Theory]
    [MemberData(nameof(TextValues))]
    public void ByName_TextRootWithFormsBehavior_DefaultStateValue_ReachesRenderable(string behavior, string variable, string type, object value)
    {
        InteractiveGue visual = Build(behavior, defaultValues: [Authored(variable, type, value)], categoryValues: []);

        visual.ShouldNotBeAssignableTo<Gum.GueDeriving.TextRuntime>();
        ReadBack(visual, variable).ShouldBe(value);
    }

    [Theory]
    [MemberData(nameof(TextValues))]
    public void ByName_TextRootWithFormsBehavior_CategoryStateValue_ReachesRenderable(string behavior, string variable, string type, object value)
    {
        InteractiveGue visual = Build(behavior, defaultValues: [], categoryValues: [Authored(variable, type, value)]);

        visual.ApplyState("Look", "Changed");

        ReadBack(visual, variable).ShouldBe(value);
    }

    private static object? ReadBack(InteractiveGue visual, string variable)
    {
        Text text = visual.RenderableComponent.ShouldBeOfType<Text>();
        return variable switch
        {
            "Text" => text.RawText,
            "TextOverflowHorizontalMode" => text.IsTruncatingWithEllipsisOnLastLine
                ? TextOverflowHorizontalMode.EllipsisLetter
                : TextOverflowHorizontalMode.TruncateWord,
            // IsBbCodeEnabled is internal on the renderable.
            _ => typeof(Text).GetProperty(variable, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).ShouldNotBeNull().GetValue(text),
        };
    }

    private static VariableSave Authored(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static InteractiveGue Build(params VariableSave[] values) =>
        Build(StandardFormsBehaviorNames.ButtonBehaviorName, values, []);

    private static InteractiveGue Build(string behavior, VariableSave[] defaultValues, VariableSave[] categoryValues)
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = new ComponentSave { Name = "TextButton", BaseType = "Text" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior });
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

        return component.ToGraphicalUiElement().ShouldBeAssignableTo<InteractiveGue>()!;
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
