using Gum.Automation;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Automation;

/// <summary>
/// The name lookup shared by the desktop driver and the web bridge.
/// </summary>
public class GumElementLookupTests : BaseTestClass
{
    [Fact]
    public void Find_NameInModalRootAndRoot_ReturnsTheModalRootOne()
    {
        Gum.GumService service = Gum.GumService.Default;
        Button inRoot = new Button { Name = "Ok" };
        inRoot.AddToRoot();
        Button inModal = new Button { Name = "Ok" };
        service.ModalRoot.Children.Add(inModal.Visual);

        GraphicalUiElement? found = GumElementLookup.Find(service, "Ok");

        found.ShouldBeSameAs(inModal.Visual);
    }

    [Fact]
    public void Find_DottedPath_ResolvesEachSegmentUnderThePreviousOne()
    {
        Gum.GumService service = Gum.GumService.Default;
        Button first = new Button { Name = "First" };
        first.AddToRoot();
        Button second = new Button { Name = "Second" };
        second.AddToRoot();

        GraphicalUiElement? found = GumElementLookup.Find(service, "Second.TextInstance");

        found.ShouldNotBeNull();
        found.ShouldBeSameAs(second.Visual.FindByName("TextInstance"));
        GumElementLookup.Find(service, "Second.NoSuchChild").ShouldBeNull();
    }

    [Fact]
    public void Find_TwoSameNameElementsAtTheShallowestDepth_ThrowsListingEachWithItsRect()
    {
        Gum.GumService service = Gum.GumService.Default;
        ContainerRuntime first = new ContainerRuntime { Name = "Ok", X = 10, Y = 20, Width = 30, Height = 40 };
        service.Root.Children.Add(first);
        ContainerRuntime second = new ContainerRuntime { Name = "Ok", X = 50, Y = 60, Width = 70, Height = 80 };
        service.Root.Children.Add(second);
        service.Root.UpdateLayout();

        GumAutomationException exception = Should.Throw<GumAutomationException>(() => GumElementLookup.Find(service, "Ok"));

        exception.Message.ShouldBe(
            "'Ok' matches 2 elements: Main Root.Ok at (10, 20, 30x40), Main Root.Ok at (50, 60, 70x80). Use a dotted path.");
    }

    [Fact]
    public void Find_SameNameAtDifferentDepths_ReturnsTheShallowest()
    {
        Gum.GumService service = Gum.GumService.Default;
        ContainerRuntime panel = new ContainerRuntime { Name = "Panel" };
        service.Root.Children.Add(panel);
        panel.Children.Add(new ContainerRuntime { Name = "Ok" });
        ContainerRuntime shallow = new ContainerRuntime { Name = "Ok" };
        service.Root.Children.Add(shallow);

        GumElementLookup.Find(service, "Ok").ShouldBeSameAs(shallow);
    }

    [Fact]
    public void Find_TieInRootButOneMatchInModalRoot_ReturnsTheModalRootOne()
    {
        Gum.GumService service = Gum.GumService.Default;
        service.Root.Children.Add(new ContainerRuntime { Name = "Ok" });
        service.Root.Children.Add(new ContainerRuntime { Name = "Ok" });
        ContainerRuntime inModal = new ContainerRuntime { Name = "Ok" };
        service.ModalRoot.Children.Add(inModal);

        GumElementLookup.Find(service, "Ok").ShouldBeSameAs(inModal);
    }

    [Fact]
    public void Find_TieUnderDifferentParents_DottedPathResolvesIt()
    {
        Gum.GumService service = Gum.GumService.Default;
        ContainerRuntime left = new ContainerRuntime { Name = "Left" };
        service.Root.Children.Add(left);
        left.Children.Add(new ContainerRuntime { Name = "Ok" });
        ContainerRuntime right = new ContainerRuntime { Name = "Right" };
        service.Root.Children.Add(right);
        ContainerRuntime rightOk = new ContainerRuntime { Name = "Ok" };
        right.Children.Add(rightOk);

        Should.Throw<GumAutomationException>(() => GumElementLookup.Find(service, "Ok"))
            .Message.ShouldStartWith("'Ok' matches 2 elements: Main Root.Left.Ok at ");
        GumElementLookup.Find(service, "Right.Ok").ShouldBeSameAs(rightOk);
    }

    [Fact]
    public void Find_TieInALaterDottedSegment_Throws()
    {
        Gum.GumService service = Gum.GumService.Default;
        ContainerRuntime panel = new ContainerRuntime { Name = "Panel" };
        service.Root.Children.Add(panel);
        panel.Children.Add(new ContainerRuntime { Name = "Ok" });
        panel.Children.Add(new ContainerRuntime { Name = "Ok" });

        Should.Throw<GumAutomationException>(() => GumElementLookup.Find(service, "Panel.Ok"))
            .Message.ShouldStartWith("'Panel.Ok' matches 2 elements: Main Root.Panel.Ok at ");
    }

    [Fact]
    public void Find_TieInModalRootWithAUniqueMatchInRoot_Throws()
    {
        Gum.GumService service = Gum.GumService.Default;
        service.Root.Children.Add(new ContainerRuntime { Name = "Ok" });
        service.ModalRoot.Children.Add(new ContainerRuntime { Name = "Ok" });
        service.ModalRoot.Children.Add(new ContainerRuntime { Name = "Ok" });

        Should.Throw<GumAutomationException>(() => GumElementLookup.Find(service, "Ok"))
            .Message.ShouldStartWith("'Ok' matches 2 elements: ");
    }

    [Fact]
    public void Find_TieUnderUnnamedParents_ListedPathsSkipTheUnnamedAncestors()
    {
        Gum.GumService service = Gum.GumService.Default;
        ContainerRuntime firstWrapper = new ContainerRuntime { Name = null };
        service.Root.Children.Add(firstWrapper);
        firstWrapper.Children.Add(new ContainerRuntime { Name = "Ok", X = 1, Y = 2, Width = 3, Height = 4 });
        ContainerRuntime secondWrapper = new ContainerRuntime { Name = "" };
        service.Root.Children.Add(secondWrapper);
        secondWrapper.Children.Add(new ContainerRuntime { Name = "Ok", X = 5, Y = 6, Width = 7, Height = 8 });
        service.Root.UpdateLayout();

        Should.Throw<GumAutomationException>(() => GumElementLookup.Find(service, "Ok"))
            .Message.ShouldBe(
                "'Ok' matches 2 elements: Main Root.Ok at (1, 2, 3x4), Main Root.Ok at (5, 6, 7x8). Use a dotted path.");
    }

    [Fact]
    public void FindByText_DifferentCase_ReturnsTheTextElement()
    {
        Button button = new Button { Text = "New Game" };
        button.AddToRoot();

        GraphicalUiElement? found = GumElementLookup.FindByText(Gum.GumService.Default, "nEW gAME");

        found.ShouldBeSameAs(button.Visual.FindByName("TextInstance"));
    }

    [Fact]
    public void FindByText_PartOfTheText_ReturnsNull()
    {
        Button button = new Button { Text = "New Game" };
        button.AddToRoot();

        GumElementLookup.FindByText(Gum.GumService.Default, "New").ShouldBeNull();
    }

    [Fact]
    public void FindByText_TwoMatchesInOneRoot_ThrowsListingEachPathAndRect()
    {
        Button first = new Button { Name = "First", Text = "Ok", X = 10 };
        first.AddToRoot();
        Button second = new Button { Name = "Second", Text = "Ok", X = 300 };
        second.AddToRoot();

        GumAutomationException exception = Should.Throw<GumAutomationException>(
            () => GumElementLookup.FindByText(Gum.GumService.Default, "Ok"));

        exception.Message.ShouldContain("First.TextInstance");
        exception.Message.ShouldContain("Second.TextInstance");
        GraphicalUiElement secondText = second.Visual.FindByName("TextInstance")!;
        exception.Message.ShouldContain($"Main Root.Second.TextInstance at ({secondText.AbsoluteLeft}, ");
    }

    [Fact]
    public void FindByText_MatchInModalRootAndRoot_ReturnsTheModalRootOne()
    {
        Button inRoot = new Button { Text = "Ok" };
        inRoot.AddToRoot();
        Button inModal = new Button { Text = "Ok" };
        Gum.GumService.Default.ModalRoot.Children.Add(inModal.Visual);

        GraphicalUiElement? found = GumElementLookup.FindByText(Gum.GumService.Default, "Ok");

        found.ShouldBeSameAs(inModal.Visual.FindByName("TextInstance"));
    }
}
