using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A Text component with a non-Label Forms behavior builds as a DefaultFromFile*Runtime (not a TextRuntime)
/// holding a Text renderable. Text values other than color and blend still reach that renderable.
/// </summary>
public class TextRootedFormsComponentValuesTests : BaseTestClass
{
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

    private static VariableSave Authored(string name, string type, object value) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = true };

    private static InteractiveGue Build(params VariableSave[] values)
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = new ComponentSave { Name = "TextButton", BaseType = "Text" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.AddRange(values);
        component.States.Add(defaultState);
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
