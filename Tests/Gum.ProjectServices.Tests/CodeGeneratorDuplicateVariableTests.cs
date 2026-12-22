using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;
using System.Text.RegularExpressions;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #9481: a state can hold a variable twice (GUM0022). Generated code declares and assigns it once, with the last
/// value, as the runtime uses it.
/// </summary>
public class CodeGeneratorDuplicateVariableTests : BaseTestClass
{
    [Fact]
    public void VariableStoredTwice_IsDeclaredAndAssignedOnce_WithTheLastValue()
    {
        ComponentSave card = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = card };
        card.States.Add(defaultState);
        card.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = card });
        StateSave on = new StateSave { Name = "On", ParentContainer = card };
        card.Categories.Add(new StateSaveCategory { Name = "Look", States = { on } });
        foreach (string text in new[] { "Hi", "Bye" })
        {
            defaultState.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = text, SetsValue = true, ExposedAsName = "LabelText" });
            defaultState.Variables.Add(new VariableSave { Name = "Title", Type = "string", Value = text + "Title", SetsValue = true, IsCustomVariable = true });
            on.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = text + "On", SetsValue = true });
        }
        defaultState.KeepOneEntryPerName();
        on.KeepOneEntryPerName();
        Project.StandardElements.Single(item => item.Name == "Text").DefaultState.Variables
            .Add(new VariableSave { Name = "Text", Type = "string", Value = "", SetsValue = true });
        Project.Components.Add(card);

        string code = Generate(card);

        Regex.Matches(code, @"public string LabelText\b").Count.ShouldBe(1);
        Regex.Matches(code, @"public string Title\b").Count.ShouldBe(1);
        code.ShouldContain("\"ByeOn\"");
        code.ShouldNotContain("\"HiOn\"");
        code.ShouldNotContain("\"Hi\"");
        code.ShouldNotContain("\"HiTitle\"");
        code.ShouldContain("\"Bye\"");
    }

    private string Generate(ComponentSave component)
    {
        Mock<INameVerifier> nameVerifier = new Mock<INameVerifier>();
        string whyNotValid;
        CommonValidationError error;
        nameVerifier.Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error)).Returns(true);
        FixedProjectDirectoryProvider directoryProvider = new FixedProjectDirectoryProvider(projectDirectory: null);
        CodeGenerator generator = new CodeGenerator(new CodeGenerationNameVerifier(nameVerifier.Object), new LocalizationService(),
            new CodeOutputElementSettingsManager(directoryProvider), directoryProvider);

        ObjectFinder.Self.GumProjectSave = Project;
        try
        {
            return generator.GetGeneratedCodeForElement(component, elementSettings: null!, new CodeOutputProjectSettings
            {
                OutputLibrary = OutputLibrary.MonoGame,
                RootNamespace = "MyGame",
                ObjectInstantiationType = ObjectInstantiationType.FullyInCode,
            });
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }
}
