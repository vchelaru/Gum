using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>A saved project can hold Parents that form a loop. It has to load and lay out, so it can be repaired.</summary>
public class ParentLoopTests : BaseTestClass
{
    private static (ContainerRuntime Page, ContainerRuntime Box, ContainerRuntime Host) CreatePage()
    {
        ContainerRuntime page = new ContainerRuntime();
        ContainerRuntime box = new ContainerRuntime { Name = "Box", ElementGueContainingThis = page };
        ContainerRuntime host = new ContainerRuntime { Name = "Host", ElementGueContainingThis = page };
        page.AddChild(box);
        page.AddChild(host);
        return (page, box, host);
    }

    [Fact]
    public void ParentVariablesThatFormALoop_KeepBothInTheTree()
    {
        (ContainerRuntime page, ContainerRuntime box, ContainerRuntime host) = CreatePage();

        box.SetProperty("Parent", "Host");
        host.SetProperty("Parent", "Box");
        page.UpdateLayout();

        box.Parent.ShouldBe(host);
        host.Parent.ShouldBe(page);
    }

    [Fact]
    public void ParentVariableNamingTheObjectItself_IsIgnored()
    {
        (ContainerRuntime page, ContainerRuntime box, _) = CreatePage();

        box.SetProperty("Parent", "Box");

        box.Parent.ShouldBe(page);
    }

    // While it is applied, the state goes through a loop: Box moves into Host before Host has left Box.
    [Fact]
    public void ApplyState_ThatSwapsAParentAndItsChild_AppliesBoth()
    {
        (ContainerRuntime page, ContainerRuntime box, ContainerRuntime host) = CreatePage();
        ContainerRuntime other = new ContainerRuntime { Name = "Other", ElementGueContainingThis = page };
        page.AddChild(other);
        box.SetProperty("Parent", "Other");
        host.SetProperty("Parent", "Box");
        StateSave swap = new StateSave { Name = "Swap" };
        swap.SetValue("Box.Parent", "Host", "string");
        swap.SetValue("Host.Parent", "Other", "string");

        page.ApplyState(swap);

        host.Parent.ShouldBe(other);
        box.Parent.ShouldBe(host);
        other.Children.ShouldBe(new[] { host });
    }
}
