using Gum.ProjectServices;
using Shouldly;

namespace Gum.ProjectServices.Tests;

public class DefaultTypeResolverTests
{
    private readonly DefaultTypeResolver _sut;

    public DefaultTypeResolverTests()
    {
        _sut = new DefaultTypeResolver();
    }

    [Fact]
    public void GetTypeFromString_ShouldResolveFullyQualifiedTypeName()
    {
        Type? result = _sut.GetTypeFromString("Gum.Managers.TextureAddress");

        result.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("Boolean", typeof(bool))]
    [InlineData("Int32", typeof(int))]
    [InlineData("Single", typeof(float))]
    [InlineData("String", typeof(string))]
    [InlineData("Double", typeof(double))]
    public void GetTypeFromString_ShouldResolveRegisteredTypes(string typeName, Type expectedType)
    {
        Type? result = _sut.GetTypeFromString(typeName);

        result.ShouldBe(expectedType);
    }

    // Gum.Blend, the enum of blend factors, has the same short name.
    [Theory]
    [InlineData("Blend", typeof(Gum.RenderingLibrary.Blend))]
    [InlineData("Blend?", typeof(Gum.RenderingLibrary.Blend?))]
    public void GetTypeFromString_ShouldResolveBlendToTheVariableType(string typeName, Type expectedType)
    {
        Type? result = _sut.GetTypeFromString(typeName);

        result.ShouldBe(expectedType);
    }

    [Fact]
    public void GetTypeFromString_ShouldReturnNull_ForUnknownType()
    {
        Type? result = _sut.GetTypeFromString("CompletelyFakeType");

        result.ShouldBeNull();
    }

    [Fact]
    public void RegisterType_ShouldMakeTypeResolvable()
    {
        _sut.RegisterType(typeof(Uri));

        Type? result = _sut.GetTypeFromString("Uri");

        result.ShouldBe(typeof(Uri));
    }
}
