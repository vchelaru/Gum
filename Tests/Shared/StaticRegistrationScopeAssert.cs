#nullable enable
using Gum.GueDeriving;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.TestsCommon;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using System;

namespace Gum.Tests.Shared;

/// <summary>
/// Asserts that disposing a runtime test base class puts back the renderable hooks, the content loader and the
/// element-type registrations its test changed.
/// </summary>
public static class StaticRegistrationScopeAssert
{
    public static void DisposeRestores(Func<IDisposable> createTest)
    {
        // Puts the hooks back when an assertion below fails, so the stand-ins do not reach later tests.
        using StaticRegistrationScope scope = new StaticRegistrationScope();
        Func<IRenderableIpso, GraphicalUiElement, string, object?, bool> setProperty = GraphicalUiElement.SetPropertyOnRenderable;
        Action<IText, GraphicalUiElement>? updateFont = GraphicalUiElement.UpdateFontFromProperties;
        Action<GraphicalUiElement>? throwForMissingFiles = GraphicalUiElement.ThrowExceptionsForMissingFiles;
        Action<IRenderableIpso, ISystemManagers, Layer?>? addRenderable = GraphicalUiElement.AddRenderableToManagers;
        Action<IRenderableIpso, ISystemManagers>? removeRenderable = GraphicalUiElement.RemoveRenderableFromManagers;
        Func<string, ISystemManagers, IRenderable?>? createComponent = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        IContentLoader contentLoader = LoaderManager.Self.ContentLoader;
        const string elementName = "LeakedElement6565";

        IDisposable test = createTest();
        GraphicalUiElement.SetPropertyOnRenderable = (_, _, _, _) => false;
        GraphicalUiElement.UpdateFontFromProperties = null;
        GraphicalUiElement.ThrowExceptionsForMissingFiles = _ => { };
        GraphicalUiElement.AddRenderableToManagers = (_, _, _) => { };
        GraphicalUiElement.RemoveRenderableFromManagers = (_, _) => { };
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (_, _) => null;
        LoaderManager.Self.ContentLoader = new Mock<IContentLoader>().Object;
        ElementSaveExtensions.RegisterGueInstantiation(elementName, () => new ContainerRuntime());

        test.Dispose();

        GraphicalUiElement.SetPropertyOnRenderable.ShouldBe(setProperty);
        GraphicalUiElement.UpdateFontFromProperties.ShouldBe(updateFont);
        GraphicalUiElement.ThrowExceptionsForMissingFiles.ShouldBe(throwForMissingFiles);
        GraphicalUiElement.AddRenderableToManagers.ShouldBe(addRenderable);
        GraphicalUiElement.RemoveRenderableFromManagers.ShouldBe(removeRenderable);
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc.ShouldBe(createComponent);
        LoaderManager.Self.ContentLoader.ShouldBe(contentLoader);
        Gum.ElementTypeRegistry.Base.ContainsName(elementName).ShouldBeFalse();
        (Gum.GumContext.Current?.ElementTypes.ContainsName(elementName) ?? false).ShouldBeFalse();
    }
}
