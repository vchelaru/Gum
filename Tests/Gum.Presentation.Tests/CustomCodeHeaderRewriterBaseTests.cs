using CodeOutputPlugin.Manager;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;
using System;
using System.IO;

namespace Gum.Presentation.Tests;

/// <summary>
/// <see cref="CustomCodeHeaderRewriter"/> recognizes a custom file's old base in any form (bare, namespaced,
/// <c>global::</c>) as the generated base, so a rewrite never leaves the base declared twice (#9175).
/// </summary>
public class CustomCodeHeaderRewriterBaseTests : BaseTestClass
{
    private readonly string _tempDirectory;
    private readonly GumProjectSave _project;

    public CustomCodeHeaderRewriterBaseTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumHeaderRewriterBaseTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _project = new GumProjectSave();
        _project.Components.Add(CreateComponent("Cards/Card", "Container"));
        _project.Components.Add(CreateComponent("Other/BigCard", "Cards/Card"));
    }

    [Theory]
    [InlineData("Card")]
    [InlineData("MyGame.Components.Cards.Card")]
    [InlineData("global::MyGame.Components.Cards.Card")]
    public void Rewrite_InheritanceInGeneratedCode_DropsTheOldBaseInAnyForm_KeepsInterfaces(string oldBase)
    {
        string contents = $"namespace MyGame.Components.Other;\n\npartial class BigCard : {oldBase}, global::System.IDisposable\n{{\n}}\n";

        string result = Rewrite(contents, InheritanceLocation.InGeneratedCode);

        result.ShouldContain("partial class BigCard : global::System.IDisposable\n");
    }

    [Fact]
    public void Rewrite_InheritanceInCustomCode_ReplacesABareOldBaseWithTheQualifiedOne()
    {
        string contents = "namespace MyGame.Components.Other;\n\npartial class BigCard : Card\n{\n}\n";

        string result = Rewrite(contents, InheritanceLocation.InCustomCode);

        result.ShouldContain("partial class BigCard : global::MyGame.Components.Cards.Card\n");
    }

    [Theory]
    [InlineData("Card")]
    [InlineData("global::MyGame.Components.Cards.Card")]
    // The base element changed from Panel to Card.
    [InlineData("global::MyGame.Components.Cards.Panel")]
    public void Rewrite_InheritanceInCustomCode_KeepsInterfacesAfterTheNewBase(string oldBase)
    {
        string contents = $"namespace MyGame.Components.Other;\n\npartial class BigCard : {oldBase}, IFoo, IBar<A, B>\n{{\n}}\n";

        string result = Rewrite(contents, InheritanceLocation.InCustomCode);

        result.ShouldContain("partial class BigCard : global::MyGame.Components.Cards.Card, IFoo, IBar<A, B>\n");
    }

    // The old base list is read in the mode it was written in: an InCustomCode list starts with the base, an
    // InGeneratedCode list holds only additions (or a hand-written copy of the base). With no previous mode the
    // file is read in the current one, so an interfaces-only list then loses its first entry.
    [Theory]
    [InlineData(InheritanceLocation.InGeneratedCode, InheritanceLocation.InCustomCode, "IFoo, IBar", "partial class BigCard : global::MyGame.Components.Cards.Card, IFoo, IBar\n")]
    [InlineData(InheritanceLocation.InGeneratedCode, InheritanceLocation.InCustomCode, "Card, IFoo", "partial class BigCard : global::MyGame.Components.Cards.Card, IFoo\n")]
    [InlineData(InheritanceLocation.InCustomCode, InheritanceLocation.InGeneratedCode, "global::MyGame.Components.Cards.Card, IFoo", "partial class BigCard : IFoo\n")]
    [InlineData(InheritanceLocation.InCustomCode, InheritanceLocation.InGeneratedCode, "OldBase, IFoo", "partial class BigCard : IFoo\n")]
    [InlineData(null, InheritanceLocation.InGeneratedCode, "global::MyGame.Components.Cards.Card, IFoo", "partial class BigCard : IFoo\n")]
    [InlineData(null, InheritanceLocation.InCustomCode, "IFoo, IBar", "partial class BigCard : global::MyGame.Components.Cards.Card, IBar\n")]
    public void Rewrite_ReadsTheOldBaseListInThePreviousInheritanceMode(
        InheritanceLocation? previousMode, InheritanceLocation currentMode, string oldBaseList, string expectedHeader)
    {
        string contents = $"namespace MyGame.Components.Other;\n\npartial class BigCard : {oldBaseList}\n{{\n}}\n";

        string result = Rewrite(contents, currentMode, previousMode);

        result.ShouldContain(expectedHeader);
    }

    private string Rewrite(string contents, InheritanceLocation inheritanceLocation, InheritanceLocation? previousInheritanceLocation = null)
    {
        ObjectFinder.Self.GumProjectSave = _project;
        Mock<INameVerifier> nameVerifier = new();
        string? whyNotValid;
        CommonValidationError error;
        nameVerifier.Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error)).Returns(true);
        CodeGenerationNameVerifier codeGenNameVerifier = new(nameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new(_tempDirectory + Path.DirectorySeparatorChar);
        CodeGenerator codeGenerator = new(codeGenNameVerifier, new LocalizationService(), new CodeOutputElementSettingsManager(directoryProvider), directoryProvider);
        CustomCodeHeaderRewriter rewriter = new(codeGenerator, new CustomCodeGenerator(codeGenerator, codeGenNameVerifier));
        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            CodeProjectRoot = "./",
            RootNamespace = "MyGame",
            AppendFolderToNamespace = true,
            OutputLibrary = OutputLibrary.GumForms,
            InheritanceLocation = inheritanceLocation
        };

        return rewriter.Rewrite(contents, _project.Components[1], elementSettings: null, settings, previousInheritanceLocation);
    }

    private static ComponentSave CreateComponent(string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        return component;
    }

    public override void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
        base.Dispose();
    }
}
