using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using Moq;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A Text component with a non-Label Forms behavior builds as a DefaultFromFileTextRuntime (a TextRuntime).
/// Its font values still resolve a font, as they do on a Label-behavior Text root (a TextRuntime).
/// </summary>
public class TextRootedFormsComponentFontTests : BaseTestClass
{
    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.FontService = null;
        base.Dispose();
    }

    [Theory]
    [InlineData(StandardFormsBehaviorNames.LabelBehaviorName)]
    [InlineData(StandardFormsBehaviorNames.ButtonBehaviorName)]
    public void ByName_TextRoot_FontValues_RequestFont(string? behavior)
    {
        List<BmfcSave> requested = new();
        Mock<IRuntimeFontService> fontService = new();
        fontService.Setup(x => x.AbsoluteFontCacheFolder).Returns("C:/FontCache8713/");
        fontService.Setup(x => x.CreateFontIfNecessary(It.IsAny<BmfcSave>()))
            .Callback<BmfcSave>(requested.Add);
        CustomSetPropertyOnRenderable.FontService = fontService.Object;

        Build(behavior,
            Authored("Font", "string", "NoSuchFont8713"),
            Authored("FontSize", "int", 37));

        requested.ShouldContain(bmfc => bmfc.FontName == "NoSuchFont8713" && bmfc.FontSize == 37);
    }

    [Fact]
    public void ByName_TextRoot_CheckBox_FontValues_RequestFont()
    {
        List<BmfcSave> requested = new();
        Mock<IRuntimeFontService> fontService = new();
        fontService.Setup(x => x.AbsoluteFontCacheFolder).Returns("C:/FontCache8713/");
        fontService.Setup(x => x.CreateFontIfNecessary(It.IsAny<BmfcSave>()))
            .Callback<BmfcSave>(requested.Add);
        CustomSetPropertyOnRenderable.FontService = fontService.Object;

        Build(StandardFormsBehaviorNames.CheckBoxBehaviorName,
            Authored("Font", "string", "NoSuchFont8713"),
            Authored("FontSize", "int", 37),
            Authored("IsBold", "bool", true));

        requested.ShouldContain(bmfc => bmfc.FontName == "NoSuchFont8713" && bmfc.FontSize == 37 && bmfc.IsBold);
    }

    [Fact]
    public void ByName_TextRoot_Button_IsTextRuntimeAndClicks()
    {
        GraphicalUiElement visual = Build(StandardFormsBehaviorNames.ButtonBehaviorName);

        Gum.GueDeriving.TextRuntime text = visual.ShouldBeAssignableTo<Gum.GueDeriving.TextRuntime>()!;
        Gum.Forms.Controls.Button button = ((InteractiveGue)visual).FormsControlAsObject.ShouldBeOfType<Gum.Forms.Controls.Button>();
        bool clicked = false;
        button.Click += (_, _) => clicked = true;
        button.PerformClick();
        clicked.ShouldBeTrue();
        text.Text = "changed";
        visual.RenderableComponent.ShouldBeOfType<RenderingLibrary.Graphics.Text>().RawText.ShouldBe("changed");
    }

    [Fact]
    public void ByName_TextRoot_CheckBox_TogglesIsChecked()
    {
        GraphicalUiElement visual = Build(StandardFormsBehaviorNames.CheckBoxBehaviorName);

        Gum.Forms.Controls.CheckBox checkBox = ((InteractiveGue)visual).FormsControlAsObject.ShouldBeOfType<Gum.Forms.Controls.CheckBox>();
        checkBox.IsChecked.ShouldBe(false);
        checkBox.PerformClick();
        checkBox.IsChecked.ShouldBe(true);
    }

    [Fact]
    public void ByName_ContainerRoot_Button_StaysDefaultFromFileButtonRuntime()
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        GraphicalUiElement visual = project.Components.Find(c => c.Name == "Controls/ButtonStandard")!.ToGraphicalUiElement();

        visual.ShouldBeOfType<Gum.Forms.DefaultFromFileVisuals.DefaultFromFileButtonRuntime>();
    }

    private static VariableSave Authored(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static GraphicalUiElement Build(string? behavior, params VariableSave[] values)
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = new ComponentSave { Name = "TextFontRoot", BaseType = "Text" };
        if (behavior != null)
        {
            component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior });
        }
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.AddRange(values);
        component.States.Add(defaultState);
        project.Components.Add(component);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        return component.ToGraphicalUiElement();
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
