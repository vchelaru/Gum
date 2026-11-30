using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;
using System.Linq;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8615: from syntax version 9, a FullyInCode constructor sets a standard child's default state as typed sets,
/// leaving out the values the runtime constructors already produce, instead of calling <c>SetInitialState()</c>.
/// </summary>
public class CodeGeneratorStandardDefaultsTests : BaseTestClass
{
    private static CodeGenerator CreateCodeGenerator()
    {
        Mock<INameVerifier> mockNameVerifier = new Mock<INameVerifier>();
        string? whyNotValid;
        CommonValidationError error;
        mockNameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        FixedProjectDirectoryProvider directoryProvider = new FixedProjectDirectoryProvider(projectDirectory: null);
        return new CodeGenerator(
            new CodeGenerationNameVerifier(mockNameVerifier.Object),
            new LocalizationService(),
            new CodeOutputElementSettingsManager(directoryProvider),
            directoryProvider);
    }

    private string Generate(int syntaxVersion, float circleWidth, string? extraVariable = null, bool containerChildWithoutEvents = false)
    {
        StandardElementSave circle = new StandardElementSave { Name = "Circle" };
        StateSave circleDefault = StandardElementsManager.Self.GetDefaultStateFor("Circle")!.Clone();
        circleDefault.ParentContainer = circle;
        circleDefault.GetVariableSave("Width")!.Value = circleWidth;
        if (extraVariable != null)
        {
            circleDefault.Variables.Add(new VariableSave { Name = extraVariable, Type = "bool", Value = false, SetsValue = true });
        }
        circle.States.Add(circleDefault);
        Project.StandardElements.Add(circle);

        ComponentSave component = new ComponentSave { Name = "Card", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Ring", BaseType = "Circle", ParentContainer = component });
        if (containerChildWithoutEvents)
        {
            StandardElementSave container = Project.StandardElements.Single(item => item.Name == "Container");
            StateSave containerDefault = StandardElementsManager.Self.GetDefaultStateFor("Container")!.Clone();
            containerDefault.ParentContainer = container;
            containerDefault.GetVariableSave("HasEvents")!.Value = false;
            container.States[0] = containerDefault;
            component.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = component });
        }
        Project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = Project;

        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            OutputLibrary = OutputLibrary.GumForms,
            ObjectInstantiationType = ObjectInstantiationType.FullyInCode,
            RootNamespace = "MyGame",
            SyntaxVersion = syntaxVersion.ToString(),
        };
        return CreateCodeGenerator().GetGeneratedCodeForElement(component, new CodeOutputElementSettings(), settings);
    }

    [Fact]
    public void GetGeneratedCodeForElement_StandardChild_SetsOnlyValuesTheConstructorLacksAtSyntaxVersion9()
    {
        float stockWidth = (float)StandardElementsManager.Self.GetDefaultStateFor("Circle")!.GetValue("Width")!;

        string code = Generate(syntaxVersion: 9, circleWidth: stockWidth);

        code.ShouldNotContain("Ring.SetInitialState();");
        // Only the standard's default state sets the gradient's second stop.
        code.ShouldContain("this.Ring.Red2 = 255;");
        // The constructor already holds the stock width.
        code.ShouldNotContain("this.Ring.Width =");
    }

    [Fact]
    public void GetGeneratedCodeForElement_StandardChild_SetsAnEditedValueTheConstructorAlsoSets()
    {
        string code = Generate(syntaxVersion: 9, circleWidth: 40f);

        code.ShouldContain("this.Ring.Width = 40f;");
    }

    // Older projects save tool-only flags in every standard; they have no runtime member.
    [Fact]
    public void GetGeneratedCodeForElement_StandardChild_SkipsToolOnlyFlags()
    {
        string code = Generate(syntaxVersion: 9, circleWidth: 40f, extraVariable: "IsOverrideInCodeGen");

        code.ShouldNotContain("Ring.SetInitialState();");
        code.ShouldNotContain("IsOverrideInCodeGen");
    }

    // A variable the stock state lacks (a legacy one such as Circle Radius) may have no typed property.
    [Fact]
    public void GetGeneratedCodeForElement_StandardChildWithAVariableTheStockStateLacks_KeepsSetInitialState()
    {
        string code = Generate(syntaxVersion: 9, circleWidth: 40f, extraVariable: "LegacyFlag");

        code.ShouldContain("if (Ring.ElementSave != null) Ring.SetInitialState();");
        code.ShouldNotContain("LegacyFlag");
    }

    [Fact]
    public void GetGeneratedCodeForElement_StandardChild_KeepsSetInitialStateBelowSyntaxVersion9()
    {
        string code = Generate(syntaxVersion: 8, circleWidth: 40f);

        code.ShouldContain("if (Ring.ElementSave != null) Ring.SetInitialState();");
        code.ShouldNotContain("this.Ring.Red2");
    }

    // Circle and Rectangle are InteractiveGue only on Skia; elsewhere the event flags have no member to set.
    [Fact]
    public void GetGeneratedCodeForElement_StandardChildEventFlags_SetOnlyWhereTheRuntimeHasThem()
    {
        string code = Generate(syntaxVersion: 9, circleWidth: 40f);

        code.ShouldNotContain("SetProperty(\"HasEvents\"");
        code.ShouldNotContain("SetProperty(\"ExposeChildrenEvents\"");
        code.ShouldContain("if ((object)this.Ring is global::Gum.Wireframe.InteractiveGue RingInteractive) RingInteractive.ExposeChildrenEvents = false;");
    }

    [Fact]
    public void GetGeneratedCodeForElement_EditedEventFlagOnAnInteractiveChild_IsATypedSet()
    {
        string code = Generate(syntaxVersion: 9, circleWidth: 40f, containerChildWithoutEvents: true);

        code.ShouldContain("this.Box.HasEvents = false;");
        code.ShouldNotContain("SetProperty(\"HasEvents\"");
    }
}
