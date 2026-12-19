using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

public class MissingAnimationMessageTests : BaseTestClass
{
    private static GraphicalUiElement CreateElementWithNoAnimations(string projectFile, int version, params string[] animationFiles)
    {
        GumProjectSave project = new GumProjectSave { FullFileName = projectFile, Version = version };
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave component = new ComponentSave { Name = "MyComponent" };
        component.AnimationFiles.AddRange(animationFiles);
        return new GraphicalUiElement { Tag = component };
    }

    [Fact]
    public void PlayAnimation_NamesGanj_ForAJsonProject()
    {
        GraphicalUiElement element = CreateElementWithNoAnimations("/game/Project.gumj", version: 10);

        ArgumentException exception = Should.Throw<ArgumentException>(() => element.PlayAnimation("Flicker"));

        exception.Message.ShouldContain("'MyComponentAnimations.ganj'");
        exception.Message.ShouldNotContain(".ganx");
    }

    [Fact]
    public void PlayAnimation_NamesGanx_ForAnXmlProject()
    {
        GraphicalUiElement element = CreateElementWithNoAnimations("/game/Project.gumx", version: 10);

        ArgumentException exception = Should.Throw<ArgumentException>(() => element.PlayAnimation(0));

        exception.Message.ShouldContain("'MyComponentAnimations.ganx'");
        exception.Message.ShouldNotContain(".ganj");
    }

    [Fact]
    public void PlayAnimation_TellsAnOlderProjectToCallLoadAnimations()
    {
        GraphicalUiElement element = CreateElementWithNoAnimations("/game/Project.gumj", version: 10);

        ArgumentException exception = Should.Throw<ArgumentException>(() => element.PlayAnimation("Flicker"));

        exception.Message.ShouldContain("call GumService.LoadAnimations() after Initialize and before creating this element");
    }

    [Fact]
    public void PlayAnimation_SaysTheElementListsNoAnimationFile_ForAVersion11Project()
    {
        GraphicalUiElement element = CreateElementWithNoAnimations("/game/Project.gumj", version: 11);

        ArgumentException exception = Should.Throw<ArgumentException>(() => element.PlayAnimation("Flicker"));

        exception.Message.ShouldNotContain("LoadAnimations");
        exception.Message.ShouldContain("lists no animation file");
        exception.Message.ShouldContain("'MyComponentAnimations.ganj'");
    }

    [Fact]
    public void PlayAnimation_NamesTheListedFileThatWasNotFound_ForAVersion11Project()
    {
        GraphicalUiElement element = CreateElementWithNoAnimations(
            "/game/Project.gumj", version: 11, "Components/MyComponentAnimations.ganj");

        ArgumentException exception = Should.Throw<ArgumentException>(() => element.PlayAnimation("Flicker"));

        exception.Message.ShouldNotContain("LoadAnimations");
        exception.Message.ShouldContain("'Components/MyComponentAnimations.ganj' was not found");
    }

    [Fact]
    public void PlayAnimation_NullAnimation_UsesTheSameNoAnimationsMessage()
    {
        GraphicalUiElement element = CreateElementWithNoAnimations("/game/Project.gumj", version: 11);

        ArgumentNullException exception = Should.Throw<ArgumentNullException>(
            () => element.PlayAnimation((Gum.StateAnimation.Runtime.AnimationRuntime)null!));

        exception.Message.ShouldContain("lists no animation file");
        exception.Message.ShouldNotContain("LoadAnimations");
    }
}
