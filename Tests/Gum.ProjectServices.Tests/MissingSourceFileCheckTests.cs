using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Tests.Editing;
using Moq;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// GUM0006 reports a referenced file that is not on disk, whatever the file's format.
/// </summary>
public class MissingSourceFileCheckTests : BaseTestClass
{
    private readonly HeadlessErrorChecker _sut = new HeadlessErrorChecker(new Mock<ITypeResolver>().Object);

    private IReadOnlyList<ErrorResult> Check(string sourceFile, bool createFile)
    {
        string directory = Path.Combine(Path.GetTempPath(), "GumMissingSource_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Project.FullFileName = Path.Combine(directory, "Project.gumx");
            if (createFile)
            {
                File.WriteAllText(Path.Combine(directory, sourceFile), string.Empty);
            }
            ComponentSave component = new ComponentSave { Name = "Holder" };
            component.Instances.Add(new InstanceSave { Name = "MySprite", BaseType = "Sprite" });
            StateSave state = new StateSave { Name = "Default", ParentContainer = component };
            state.Variables.Add(new VariableSave { Name = "MySprite.SourceFile", Value = sourceFile, Type = "string", IsFile = true });
            component.States.Add(state);
            Project.Components.Add(component);

            return _sut.GetErrorsFor(component, Project);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData("pic.fake")]
    [InlineData("pic.psd")]
    [InlineData("pic.PNG")]
    public void GetErrorsFor_ShouldNotReportGum0006_WhenReferencedFileExists(string sourceFile)
    {
        Check(sourceFile, createFile: true).ShouldNotContain(e => e.Code == "GUM0006");
    }

    [Theory]
    [InlineData("pic.fake")]
    [InlineData("pic.psd")]
    [InlineData("pic.png")]
    public void GetErrorsFor_ShouldReportGum0006_WhenReferencedFileIsMissing(string sourceFile)
    {
        Check(sourceFile, createFile: false).ShouldContain(e => e.Code == "GUM0006");
    }

    [Theory]
    [InlineData("Sprites/Icon Sheet.png", null, true)]
    [InlineData("Sprites/Icon Sheet.png", null, false)]
    [InlineData("Sprites/Missing.png", "GUM0006", true)]
    [InlineData("Sprites/Missing.png", "GUM0006", false)]
    [InlineData("Sprites/icon sheet.png", "GUM0008", true)]
    [InlineData("Sprites/icon sheet.png", "GUM0008", false)]
    public void GetErrorsFor_NestedInstanceSourceFile_ReportsMissingAndCaseMismatch(string value, string? expectedCode, bool isFile)
    {
        string directory = Path.Combine(Path.GetTempPath(), "GumMissingSource_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "Sprites"));
        try
        {
            File.WriteAllText(Path.Combine(directory, "Sprites", "Icon Sheet.png"), string.Empty);
            Project.FullFileName = Path.Combine(directory, "Project.gumx");
            // Without the flag on the value itself, Sprite's own SourceFile says it is a file.
            StandardElementsManager.Self.Initialize();
            Project.StandardElements.Single(item => item.Name == "Sprite").DefaultState!.Variables.Add(
                StandardElementsManager.Self.GetDefaultStateFor("Sprite").Variables.Single(item => item.Name == "SourceFile").Clone());
            EditingTestProject.AddInstance(EditingTestProject.AddComponent(Project, "IconType"), "Image", "Sprite");
            EditingTestProject.AddInstance(EditingTestProject.AddComponent(Project, "RowType"), "Icon", "IconType");
            ScreenSave holder = EditingTestProject.AddScreen(Project, "Holder");
            EditingTestProject.AddInstance(holder, "Row1", "RowType");
            holder.DefaultState!.Variables.Add(new VariableSave
            {
                Name = "Row1.Icon.Image.SourceFile", Value = value, Type = "string", IsFile = isFile, SetsValue = true,
            });

            IReadOnlyList<ErrorResult> errors = _sut.GetErrorsFor(holder, Project);

            errors.Select(error => error.Code).ShouldBe(expectedCode == null ? Array.Empty<string>() : new[] { expectedCode });
            if (expectedCode != null)
            {
                errors[0].ElementName.ShouldBe("Holder");
                errors[0].Message.ShouldContain(value);
                errors[0].Message.ShouldContain(expectedCode == "GUM0006" ? "Row1" : "Sprites/Icon Sheet.png");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
