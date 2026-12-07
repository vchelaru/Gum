using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Newtonsoft.Json;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8971: the Generate Gum DataTypes Code option was removed. A .codsj that still has the field must load,
/// generate the same code as one with it off, and drop the field on save.
/// </summary>
public class RemovedGenerateGumDataTypesSettingTests : BaseTestClass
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

    private ComponentSave AddCardWithStateCategory()
    {
        ComponentSave card = new ComponentSave { Name = "Card", BaseType = "Container" };
        card.States.Add(new StateSave { Name = "Default", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Container", ParentContainer = card });
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        category.States.Add(new StateSave { Name = "Highlighted", ParentContainer = card });
        card.Categories.Add(category);
        Project.Components.Add(card);
        ObjectFinder.Self.GumProjectSave = Project;
        return card;
    }

    private static CodeOutputProjectSettings Load(bool generateGumDataTypes, int outputLibrary) =>
        JsonConvert.DeserializeObject<CodeOutputProjectSettings>(
            $$"""{ "OutputLibrary": {{outputLibrary}}, "RootNamespace": "MyGame", "GenerateGumDataTypes": {{(generateGumDataTypes ? "true" : "false")}} }""")!;

    [Theory]
    [InlineData((int)OutputLibrary.MonoGame)]
    [InlineData((int)OutputLibrary.GumForms)]
    public void GetGeneratedCodeForElement_CodsjWithGenerateGumDataTypesTrue_GeneratesTheSameCodeAsFalse(int outputLibrary)
    {
        ComponentSave card = AddCardWithStateCategory();
        CodeGenerator generator = CreateCodeGenerator();

        string withTrue = generator.GetGeneratedCodeForElement(card, new CodeOutputElementSettings(), Load(true, outputLibrary));
        string withFalse = generator.GetGeneratedCodeForElement(card, new CodeOutputElementSettings(), Load(false, outputLibrary));

        withTrue.ShouldBe(withFalse);
        withTrue.ShouldNotContain("BindableGraphicalUiElement");
        withTrue.ShouldNotContain("AssignGumReferences");
    }

    [Fact]
    public void Serialize_SettingsLoadedWithGenerateGumDataTypes_DropsTheField()
    {
        string saved = JsonConvert.SerializeObject(Load(true, (int)OutputLibrary.MonoGame));

        saved.ShouldNotContain("GenerateGumDataTypes");
    }
}
