using Gum.Automation;
using Gum.Forms.Controls;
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
}
