using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Moq;
using Shouldly;
using System.Linq;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8921: with GenerateGumDataTypes on, each instance's reference apply sits behind a null check on the
/// element's save object. The check must guard the apply, not end in an empty statement (CS0642).
/// </summary>
public class CodeGeneratorGumDataTypesReferenceGuardTests : BaseTestClass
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

    private string Generate(ElementSave element)
    {
        element.States.Add(new StateSave { Name = "Default", ParentContainer = element });
        element.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Container", ParentContainer = element });
        if (element is ScreenSave screen)
        {
            Project.Screens.Add(screen);
        }
        else
        {
            Project.Components.Add((ComponentSave)element);
        }
        ObjectFinder.Self.GumProjectSave = Project;

        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            OutputLibrary = OutputLibrary.MonoGame,
            RootNamespace = "MyGame",
            GenerateGumDataTypes = true,
        };
        return CreateCodeGenerator().GetGeneratedCodeForElement(element, new CodeOutputElementSettings(), settings);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetGeneratedCodeForElement_GumDataTypes_ReferenceApplyIsInsideTheNullCheck(bool isScreen)
    {
        ElementSave element = isScreen
            ? new ScreenSave { Name = "Hud" }
            : new ComponentSave { Name = "Card", BaseType = "Container" };

        string code = Generate(element);

        SyntaxNode root = CSharpSyntaxTree.ParseText(code).GetRoot();
        InvocationExpressionSyntax apply = root.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Single(item => item.Expression.ToString().EndsWith("ApplyVariableReferences"));
        IfStatementSyntax? guard = apply.Ancestors().OfType<IfStatementSyntax>().FirstOrDefault();
        guard.ShouldNotBeNull(code);
        guard!.Condition.ToString().ShouldBe($"{(isScreen ? "ScreenSave" : "ComponentSave")}?.DefaultState != null");
        root.DescendantNodes().OfType<EmptyStatementSyntax>().ShouldBeEmpty(code);
    }
}
