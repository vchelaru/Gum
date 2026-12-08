using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests;

// GumService.Default is a typed view of IGumService.Default, the one current-service pointer.
public class GumServiceTypedDefaultTests : BaseTestClass
{
    private readonly IGumService? _original = IGumService.Default;

    public override void Dispose()
    {
        IGumService.Default = _original;
        base.Dispose();
    }

    [Fact]
    public void Default_ShouldBeDeclaredAsGumGumService()
    {
        typeof(Gum.GumService).GetProperty("Default")!.PropertyType.ShouldBe(typeof(Gum.GumService));
    }

    [Fact]
    public void Default_ShouldReturnThePlainService_AssignedThroughTheSetter()
    {
        Gum.GumService plain = new Gum.GumService();

        Gum.GumService.Default = plain;

        Gum.GumService.Default.ShouldBeSameAs(plain);
        IGumService.Default.ShouldBeSameAs(plain);
    }

    [Fact]
    public void Default_ShouldReturnThePlainService_AssignedToTheInterfaceDefault()
    {
        Gum.GumService plain = new Gum.GumService();

        IGumService.Default = plain;

        Gum.GumService.Default.ShouldBeSameAs(plain);
    }

    [Fact]
    public void Default_ShouldReturnTheService_AssignedToTheInterfaceDefault()
    {
#pragma warning disable CS0618 // a legacy-named instance is still a GumService
        Gum.GumService legacy = new MonoGameGum.GumService();
#pragma warning restore CS0618

        IGumService.Default = legacy;

        Gum.GumService.Default.ShouldBeSameAs(legacy);
    }
}
