using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A game that replaces LoaderManager's content loader is asked for a file by the absolute SourceFile exactly
/// as the state holds it, so names that exist only in that loader (an atlas page) resolve.
/// </summary>
public class ReplacedContentLoaderTests : BaseTestClass
{
    private static readonly string AtlasFile = Path.Combine(Path.GetTempPath(), "Atlases", "Atlas0.png");
    private static readonly string OtherAtlasFile = Path.Combine(Path.GetTempPath(), "Atlases", "Atlas1.png");

    private readonly RecordingLoader _loader = new();

    public ReplacedContentLoaderTests()
    {
        LoaderManager.Self.ContentLoader = _loader;
    }

    private sealed class RecordingLoader : IContentLoader
    {
        public List<string> Requested { get; } = new();
        public Dictionary<string, Texture2D> Returned { get; } = new();

        public T LoadContent<T>(string contentName)
        {
            Requested.Add(contentName);
            Texture2D texture = NineSliceSourceCutRenderTests.MakeTexture(32, 32);
            Returned[contentName] = texture;
            return (T)(object)texture;
        }

        public T TryLoadContent<T>(string contentName) => LoadContent<T>(contentName);
    }

    private static StateSave SourceFileState(ComponentSave component, string name, string sourceFile)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = component };
        state.Variables.Add(new VariableSave { Name = "Art.SourceFile", Type = "string", Value = sourceFile, SetsValue = true });
        return state;
    }

    private static ComponentSave BuildComponent(string instanceType, string sourceFile)
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        ComponentSave component = new ComponentSave { Name = "Holder", BaseType = "Container" };
        component.Instances.Add(new InstanceSave { Name = "Art", BaseType = instanceType, ParentContainer = component });
        component.States.Add(SourceFileState(component, "Default", sourceFile));
        project.Components.Add(component);
        StandardRuntimeRegistrations.Register();
        ObjectFinder.Self.GumProjectSave = project;
        return component;
    }

    private static object ArtOf(GraphicalUiElement root) => root.GetGraphicalUiElementByName("Art")!.RenderableComponent!;

    [Fact]
    public void SpriteSourceFile_Absolute_ReachesTheLoaderUnchanged()
    {
        ComponentSave component = BuildComponent("Sprite", AtlasFile);

        GraphicalUiElement root = component.ToGraphicalUiElement();

        _loader.Requested.ShouldBe(new[] { AtlasFile });
        ((Sprite)ArtOf(root)).Texture.ShouldBeSameAs(_loader.Returned[AtlasFile]);
    }

    [Fact]
    public void NineSliceSourceFile_Absolute_ReachesTheLoaderUnchanged()
    {
        ComponentSave component = BuildComponent("NineSlice", AtlasFile);

        GraphicalUiElement root = component.ToGraphicalUiElement();

        _loader.Requested.ShouldBe(new[] { AtlasFile });
        NineSlice nineSlice = (NineSlice)ArtOf(root);
        nineSlice.GetSection(NineSliceSections.TopLeft).Texture.ShouldBeSameAs(_loader.Returned[AtlasFile]);
        nineSlice.GetSection(NineSliceSections.BottomRight).Texture.ShouldBeSameAs(_loader.Returned[AtlasFile]);
    }

    [Theory]
    [InlineData("Sprite")]
    [InlineData("NineSlice")]
    public void CategoryState_SourceFile_ReachesTheLoaderUnchanged(string instanceType)
    {
        ComponentSave component = BuildComponent(instanceType, AtlasFile);
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        StateSave other = SourceFileState(component, "Other", OtherAtlasFile);
        category.States.Add(other);
        component.Categories.Add(category);
        GraphicalUiElement root = component.ToGraphicalUiElement();
        _loader.Requested.Clear();

        root.ApplyState(other);

        _loader.Requested.ShouldBe(new[] { OtherAtlasFile });
        object art = ArtOf(root);
        Texture2D? drawn = art is Sprite sprite ? sprite.Texture : ((NineSlice)art).GetSection(NineSliceSections.Center).Texture;
        drawn.ShouldBeSameAs(_loader.Returned[OtherAtlasFile]);
    }
}
