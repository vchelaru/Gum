using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices;
using Gum.Services;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.Managers;

public class ErrorCheckerTests : BaseTestClass
{
    private readonly ErrorChecker _sut;

    public ErrorCheckerTests()
    {
        ITypeResolver typeResolver = new DefaultTypeResolver();
        IHeadlessErrorChecker headlessErrorChecker = new HeadlessErrorChecker(typeResolver);
        Mock<IPluginManager> mockPluginManager = new Mock<IPluginManager>();
        IErrorDocsRegistry errorDocsRegistry = new ErrorDocsRegistry();
        _sut = new ErrorChecker(headlessErrorChecker, mockPluginManager.Object, errorDocsRegistry, Mock.Of<IFileSystemRevealService>(), Mock.Of<IVariableReferenceConflictFixer>(), Mock.Of<Gum.Plugins.Errors.IFileCaseMismatchFixer>());
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenComponentHasInvalidBaseType()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave component = new ComponentSave { Name = "DerivedComponent", BaseType = "NonExistentBase" };
        project.Components.Add(component);

        ErrorViewModel[] errors = _sut.GetErrorsFor(component, project);

        errors.Length.ShouldBe(1);
        errors[0].Message.ShouldContain("NonExistentBase");
        errors[0].ElementName.ShouldBe("DerivedComponent");
    }

    [Fact]
    public void GetErrorsFor_ShouldReportCircularReference_OnEachElementOfALoopAcrossElements()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave panel = AddComponentWithRow(project, "Panel", "A", "Width = Components/Other.B.Width + 1");
        ComponentSave other = AddComponentWithRow(project, "Other", "B", "Width = Components/Panel.A.Width + 1");

        foreach (ComponentSave holder in new[] { panel, other })
        {
            ErrorViewModel[] errors = _sut.GetErrorsFor(holder, project);

            ErrorViewModel error = errors.Where(item => item.Message.Contains("Circular variable reference")).ShouldHaveSingleItem();
            error.ElementName.ShouldBe(holder.Name);
        }
    }

    private static ComponentSave AddComponentWithRow(GumProjectSave project, string name, string instance, string row)
    {
        ComponentSave component = new ComponentSave { Name = name };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = instance, BaseType = "Container", ParentContainer = component });
        VariableListSave<string> list = new VariableListSave<string> { Name = instance + ".VariableReferences", Type = "string" };
        list.Value.Add(row);
        component.DefaultState.VariableLists.Add(list);
        project.Components.Add(component);
        return component;
    }

    [Fact]
    public void GetErrorsFor_ShouldReportError_WhenComponentInstanceHasInvalidBaseType()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave validComponent = new ComponentSave { Name = "ValidType" };
        project.Components.Add(validComponent);

        ComponentSave component = new ComponentSave { Name = "TestComponent" };
        component.Instances.Add(new InstanceSave
        {
            Name = "GoodInstance",
            BaseType = "ValidType"
        });
        component.Instances.Add(new InstanceSave
        {
            Name = "BadInstance",
            BaseType = "NonExistentType"
        });
        project.Components.Add(component);

        ErrorViewModel[] errors = _sut.GetErrorsFor(component, project);

        errors.Length.ShouldBe(1);
        errors[0].Message.ShouldContain("NonExistentType");
    }

    [Fact]
    public void GetPluginErrors_LinksHelp_AndDoesNotRaiseErrorsChecked()
    {
        PluginBase plugin = new Mock<PluginBase>().Object;
        Mock<IPluginManager> mockPluginManager = new Mock<IPluginManager>();
        mockPluginManager
            .Setup(m => m.FillWithErrors(It.IsAny<List<ErrorViewModel>>(), plugin))
            .Callback<List<ErrorViewModel>, object?>(
                (list, _) => list.Add(new ErrorViewModel { Code = "GUM0005", Message = "plugin error" }));
        ErrorChecker sut = new ErrorChecker(Mock.Of<IHeadlessErrorChecker>(), mockPluginManager.Object,
            new ErrorDocsRegistry(), Mock.Of<IFileSystemRevealService>(), Mock.Of<IVariableReferenceConflictFixer>(), Mock.Of<Gum.Plugins.Errors.IFileCaseMismatchFixer>());
        int raisedCount = 0;
        sut.ErrorsChecked += (_, _) => raisedCount++;

        ErrorViewModel[] errors = sut.GetPluginErrors(plugin);

        errors.ShouldHaveSingleItem().HelpUrl.ShouldNotBeNull();
        raisedCount.ShouldBe(0);
    }

    [Fact]
    public void GetErrorsFor_RaisesErrorsChecked_WithTheElementsErrors()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave component = new ComponentSave { Name = "DerivedComponent", BaseType = "NonExistentBase" };
        project.Components.Add(component);
        List<(ElementSave, ErrorViewModel[])> raised = new List<(ElementSave, ErrorViewModel[])>();
        _sut.ErrorsChecked += (element, errors) => raised.Add((element, errors));

        ErrorViewModel[] returned = _sut.GetErrorsFor(component, project);

        (ElementSave checkedElement, ErrorViewModel[] reported) = raised.ShouldHaveSingleItem();
        checkedElement.ShouldBe(component);
        reported.ShouldBe(returned);
        reported.ShouldNotBeEmpty();
    }

    [Fact]
    public void GetProjectErrors_OffersToShowTheFile_WhenTheErrorNamesOne()
    {
        GumProjectSave project = new GumProjectSave();
        string filePath = "C:/Game/Localization/strings.csv";
        Mock<IHeadlessErrorChecker> headlessErrorChecker = new Mock<IHeadlessErrorChecker>();
        headlessErrorChecker.Setup(c => c.GetProjectErrors(project)).Returns(new[]
        {
            new ErrorResult { ElementName = "(project)", Code = "GUM0008", Message = "case", FilePath = filePath },
            new ErrorResult { ElementName = "(project)", Message = "no file" },
        });
        Mock<IFileSystemRevealService> revealService = new Mock<IFileSystemRevealService>();
        ErrorChecker sut = new ErrorChecker(headlessErrorChecker.Object, new Mock<IPluginManager>().Object,
            new ErrorDocsRegistry(), revealService.Object, Mock.Of<IVariableReferenceConflictFixer>(), Mock.Of<Gum.Plugins.Errors.IFileCaseMismatchFixer>());

        ErrorViewModel[] errors = sut.GetProjectErrors(project);

        errors.Length.ShouldBe(2);
        errors[0].HelpUrl.ShouldNotBeNull();
        errors[1].HasAction.ShouldBeFalse();
        errors[0].ActionCommand!.Execute(null);
        revealService.Verify(r => r.RevealFile(filePath), Times.Once);
    }

    [Fact]
    public void GetErrorsFor_OffersToApplyTheReference_WhenTheErrorIsAStaleReferenceValue()
    {
        GumProjectSave project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave component = new ComponentSave { Name = "Stale", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        VariableReferenceConflict conflict = new VariableReferenceConflict(
            component, state, "X", instanceName: null, oldValue: 255f, newValue: 6f, referenceLine: "X = SourceX");
        Mock<IHeadlessErrorChecker> headlessErrorChecker = new Mock<IHeadlessErrorChecker>();
        headlessErrorChecker.Setup(c => c.GetErrorsFor(component, project)).Returns(new[]
        {
            new ErrorResult { ElementName = "Stale", Code = "GUM0002", Message = "stale", ReferenceConflict = conflict },
            new ErrorResult { ElementName = "Stale", Code = "GUM0009", Message = "other" },
        });
        Mock<IVariableReferenceConflictFixer> fixer = new Mock<IVariableReferenceConflictFixer>();
        fixer.Setup(f => f.GetActionLabel(conflict)).Returns("Set X to 6");
        ErrorChecker sut = new ErrorChecker(headlessErrorChecker.Object, new Mock<IPluginManager>().Object,
            new ErrorDocsRegistry(), Mock.Of<IFileSystemRevealService>(), fixer.Object, Mock.Of<Gum.Plugins.Errors.IFileCaseMismatchFixer>());

        ErrorViewModel[] errors = sut.GetErrorsFor(component, project);

        errors[0].ActionName.ShouldBe("Set X to 6\n(match reference)");
        errors[1].HasAction.ShouldBeFalse();
        fixer.Verify(f => f.Fix(It.IsAny<VariableReferenceConflict>()), Times.Never);
        errors[0].ActionCommand!.Execute(null);
        fixer.Verify(f => f.Fix(conflict), Times.Once);
    }

    [Fact]
    public void GetProjectErrors_OffersFixInPlaceOfShowFile_WhenTheCaseMismatchCanBeFixed()
    {
        GumProjectSave project = new GumProjectSave();
        FileNameCaseMismatchDetails details = new FileNameCaseMismatchDetails { ReferencedPath = "../ui_sheet.png", OnDiskPath = "../UI_Sheet.png" };
        Mock<IHeadlessErrorChecker> headlessErrorChecker = new Mock<IHeadlessErrorChecker>();
        headlessErrorChecker.Setup(c => c.GetProjectErrors(project)).Returns(new[]
        {
            new ErrorResult { ElementName = "Menu", Code = "GUM0008", Message = "case", FilePath = "C:/Game/UI_Sheet.png", Details = details },
        });
        Mock<Gum.Plugins.Errors.IFileCaseMismatchFixer> fixer = new Mock<Gum.Plugins.Errors.IFileCaseMismatchFixer>();
        fixer.Setup(f => f.CanFix(details)).Returns(true);
        Mock<IFileSystemRevealService> revealService = new Mock<IFileSystemRevealService>();
        ErrorChecker sut = new ErrorChecker(headlessErrorChecker.Object, new Mock<IPluginManager>().Object,
            new ErrorDocsRegistry(), revealService.Object, Mock.Of<IVariableReferenceConflictFixer>(), fixer.Object);

        ErrorViewModel[] errors = sut.GetProjectErrors(project);

        errors[0].ActionName.ShouldBe("Fix");
        errors[0].ActionToolTip.ShouldBe("Change the reference to match the file on disk");
        errors[0].ActionCommand!.Execute(null);
        fixer.Verify(f => f.Fix(details), Times.Once);
        revealService.Verify(r => r.RevealFile(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void GetProjectErrors_OffersShowInTokensTab_WhenATokenFileHasAProblem()
    {
        GumProjectSave project = new GumProjectSave();
        Mock<IHeadlessErrorChecker> headlessErrorChecker = new Mock<IHeadlessErrorChecker>();
        headlessErrorChecker.Setup(c => c.GetProjectErrors(project)).Returns(new[]
        {
            new ErrorResult { ElementName = "Design.tokens.json", Code = "GUM0053", Message = "broken",
                Details = new DesignTokenFileDetails { Alias = "Design", Path = "Design.tokens.json", TokenPath = "colors.accent" } },
        });
        Mock<Gum.Plugins.InternalPlugins.DesignTokens.IDesignTokensTab> tokensTab = new Mock<Gum.Plugins.InternalPlugins.DesignTokens.IDesignTokensTab>();
        ErrorChecker sut = new ErrorChecker(headlessErrorChecker.Object, new Mock<IPluginManager>().Object,
            new ErrorDocsRegistry(), Mock.Of<IFileSystemRevealService>(), Mock.Of<IVariableReferenceConflictFixer>(),
            Mock.Of<Gum.Plugins.Errors.IFileCaseMismatchFixer>(), new Lazy<Gum.Plugins.InternalPlugins.DesignTokens.IDesignTokensTab>(() => tokensTab.Object));

        ErrorViewModel error = sut.GetProjectErrors(project).ShouldHaveSingleItem();

        error.ActionName.ShouldBe("Show in Tokens tab");
        error.ActionCommand!.Execute(null);
        tokensTab.Verify(t => t.ShowToken(It.Is<DesignTokenInfo>(token => token.Alias == "Design" && token.Path == "colors.accent")), Times.Once);
    }
}
