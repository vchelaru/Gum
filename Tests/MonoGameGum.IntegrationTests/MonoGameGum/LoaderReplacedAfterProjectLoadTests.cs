using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using MonoGameGum.IntegrationTests.MonoGameGum.Rendering;
using RenderingLibrary;
using RenderingLibrary.Content;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// A game that wraps the content loader after Initialize loaded its project, and points a state at an absolute
/// path only the wrapper knows, sees the wrapper's texture in everything it builds from then on.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class LoaderReplacedAfterProjectLoadTests : BaseTestClass
{
    private readonly IContentLoader? _loaderBefore = LoaderManager.Self.ContentLoader;

    public override void Dispose()
    {
        LoaderManager.Self.ContentLoader = _loaderBefore!;
        base.Dispose();
    }

    private sealed class AtlasLoader : IContentLoader
    {
        private readonly IContentLoader _inner;
        private readonly string _atlasPath;
        private readonly Texture2D _atlas;

        public AtlasLoader(IContentLoader inner, string atlasPath, Texture2D atlas)
        {
            _inner = inner;
            _atlasPath = atlasPath;
            _atlas = atlas;
        }

        public List<string> Requested { get; } = new();

        public T? LoadContent<T>(string contentName)
        {
            Requested.Add(contentName);
            return contentName == _atlasPath ? (T)(object)_atlas : _inner.LoadContent<T>(contentName);
        }

        public T? TryLoadContent<T>(string contentName) => LoadContent<T>(contentName);
    }

    private static Texture2D CreateSolidTexture(GraphicsDevice graphicsDevice, XnaColor color)
    {
        Texture2D texture = new(graphicsDevice, 4, 4);
        texture.SetData(Enumerable.Repeat(color, 16).ToArray());
        return texture;
    }

    // Builds the screen, draws it and returns the pixel in the middle of its 4x4 sprite.
    private static XnaColor BuildAndDraw(ScreenSave screen, GraphicsDevice graphicsDevice)
    {
        GraphicalUiElement visual = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: true);
        XnaColor[] pixels = ZoomedCapture.Draw(graphicsDevice, zoom: 1, XnaColor.Black);
        visual.RemoveFromManagers();
        return pixels[2 * ZoomedCapture.Width + 2];
    }

    [Fact]
    public void LoaderSetAfterProjectLoad_IsAskedForLaterBuilds()
    {
        string folder = Path.Combine(Path.GetTempPath(), "LoaderReplaced_" + Path.GetRandomFileName());
        string projectPath = Path.Combine(folder, "Gum", "Project.gumx");
        // Exists only in the wrapper.
        string atlasPath = Path.Combine(folder, "Atlases", "Atlas0.png");
        Directory.CreateDirectory(Path.Combine(folder, "Gum"));
        Directory.CreateDirectory(Path.Combine(folder, "Content"));
        try
        {
            GumProjectSave project = new GumProjectSave();
            StandardElementsManager.Self.Initialize();
            StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
            ScreenSave screen = new ScreenSave { Name = "Main" };
            StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
            state.Variables.Add(new VariableSave { Name = "Spr.SourceFile", Type = "string", Value = "../Content/a.png", IsFile = true, SetsValue = true });
            screen.States.Add(state);
            screen.Instances.Add(new InstanceSave { Name = "Spr", BaseType = "Sprite", ParentContainer = screen });
            project.Screens.Add(screen);
            project.ScreenReferences.Add(new ElementReference { Name = "Main", ElementType = ElementType.Screen });
            project.Save(projectPath, saveElements: true);

            using GumServiceUnitTests.ProjectGame game = new(projectPath);
            using (Texture2D onDisk = CreateSolidTexture(game.GraphicsDevice, XnaColor.Lime))
            using (FileStream stream = File.Create(Path.Combine(folder, "Content", "a.png")))
            {
                onDisk.SaveAsPng(stream, 4, 4);
            }
            game.RunOneFrame();
            ScreenSave loaded = ObjectFinder.Self.GumProjectSave!.Screens.Single();
            BuildAndDraw(loaded, game.GraphicsDevice).ShouldBe(XnaColor.Lime);

            using Texture2D atlas = CreateSolidTexture(game.GraphicsDevice, XnaColor.Blue);
            AtlasLoader loader = new(LoaderManager.Self.ContentLoader!, atlasPath, atlas);
            LoaderManager.Self.ContentLoader = loader;
            loaded.DefaultState!.Variables.Single(variable => variable.Name == "Spr.SourceFile").Value = atlasPath;

            XnaColor drawn = BuildAndDraw(loaded, game.GraphicsDevice);

            loader.Requested.ShouldBe(new[] { atlasPath });
            drawn.ShouldBe(XnaColor.Blue);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
