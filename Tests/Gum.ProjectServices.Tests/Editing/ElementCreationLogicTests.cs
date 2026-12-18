using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class ElementCreationLogicTests : BaseTestClass
{
    private readonly ElementCreationLogic _logic = new ElementCreationLogic();
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ElementCreationLogicTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void AddScreenAndAddComponent_ListTheAnimationsFileAlreadyOnDiskAtTheNewName()
    {
        Project.FullFileName = Path.Combine(_directory, "Project.gumx").Replace('\\', '/');
        Project.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        foreach (string leftOver in new[] { "Screens/TitleAnimations.ganx", "Components/Menus/CardAnimations.ganx" })
        {
            string path = Path.Combine(_directory, leftOver);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "<ElementAnimationsSave />");
        }
        ScreenSave title = new ScreenSave { Name = "Title" };
        ComponentSave card = new ComponentSave { Name = "Menus/Card" };
        ComponentSave plain = new ComponentSave { Name = "Plain" };

        _logic.AddScreen(Project, title);
        _logic.AddComponent(Project, card);
        _logic.AddComponent(Project, plain);

        title.AnimationFiles.ShouldBe(new[] { "Screens/TitleAnimations.ganx" });
        card.AnimationFiles.ShouldBe(new[] { "Components/Menus/CardAnimations.ganx" });
        plain.AnimationFiles.ShouldBeEmpty();
    }

    [Fact]
    public void AddScreen_AddsReferenceAndDefaultState_SortedByName()
    {
        _logic.AddScreen(Project, new ScreenSave { Name = "Zeta" });
        _logic.AddScreen(Project, new ScreenSave { Name = "Alpha" });

        Project.ScreenReferences.Select(item => item.Name).ShouldBe(new[] { "Alpha", "Zeta" });
        Project.Screens.Select(item => item.Name).ShouldBe(new[] { "Alpha", "Zeta" });
        Project.Screens[0].DefaultState.ShouldNotBeNull();
    }

    [Fact]
    public void PrepareNewComponent_ClearsPositionAndTurnsOnEvents()
    {
        ComponentSave component = new ComponentSave();
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 5f, SetsValue = true });
        defaultState.Variables.Add(new VariableSave { Name = "HasEvents", Type = "bool", Value = false, SetsValue = true });
        component.States.Add(defaultState);

        _logic.PrepareNewComponent(component, "Controls/Counter", "Text");
        _logic.AddComponent(Project, component);

        component.Name.ShouldBe("Controls/Counter");
        component.BaseType.ShouldBe("Text");
        component.DefaultState.GetVariableSave("X")!.SetsValue.ShouldBeFalse();
        component.DefaultState.GetValue("X").ShouldBeNull();
        component.DefaultState.GetVariableSave("HasEvents")!.Value.ShouldBe(true);
        Project.ComponentReferences.Single().Name.ShouldBe("Controls/Counter");
    }

    public override void Dispose()
    {
        base.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
