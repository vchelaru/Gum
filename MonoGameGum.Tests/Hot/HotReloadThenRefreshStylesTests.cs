using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// RefreshStyles after a hot reload applies the values of the reloaded files, not the ones the visuals were built from.
/// </summary>
public class HotReloadThenRefreshStylesTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Fact]
    public void Screen_KeepsTheReloadedValues()
    {
        GraphicalUiElement screen = HotReloadFormsProjects.Load(HotReloadFormsProjects.Build(HotReloadFormsProjects.First));
        GraphicalUiElement plain = screen.GetGraphicalUiElementByName("Plain1")!;
        GumProjectSave reloaded = HotReloadFormsProjects.Build(HotReloadFormsProjects.Second);
        HotReloadFormsProjects.Reload(screen, reloaded);
        HotReloadFormsProjects.Red(plain).ShouldBe(110);

        screen.RefreshStyles();

        HotReloadFormsProjects.Red(plain).ShouldBe(110);
        screen.Tag.ShouldBeSameAs(reloaded.Screens.Single(item => item.Name == "TestScreen"));
    }

    [Fact]
    public void ComponentAddedInCode_KeepsTheReloadedValues()
    {
        GumProjectSave loaded = HotReloadFormsProjects.Build(HotReloadFormsProjects.First);
        GraphicalUiElement screen = HotReloadFormsProjects.Load(loaded);
        GraphicalUiElement added = loaded.Components.Single(item => item.Name == "Controls/ButtonStandard")
            .ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        added.Name = "AddedInCode";
        added.Parent = screen;
        TextRuntime text = (TextRuntime)added.GetGraphicalUiElementByName("TextInstance")!;
        text.Text.ShouldBe("First");
        HotReloadFormsProjects.Reload(screen, HotReloadFormsProjects.Build(HotReloadFormsProjects.Second));
        text.Text.ShouldBe("Second");

        screen.RefreshStyles();

        text.Text.ShouldBe("Second");
    }

    [Fact]
    public void TagSetInCode_IsKeptByTheReload()
    {
        GraphicalUiElement screen = HotReloadFormsProjects.Load(HotReloadFormsProjects.Build(HotReloadFormsProjects.First));
        screen.Tag = "from the game";

        HotReloadFormsProjects.Reload(screen, HotReloadFormsProjects.Build(HotReloadFormsProjects.Second));

        screen.Tag.ShouldBe("from the game");
    }
}
