using System;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Pins the sample on docs/code/files-and-fonts/atlas-remapping.md. AtlasSprite and InstallAtlasRemap's
/// body are copied from the page word for word; keep them in sync.
/// </summary>
public class AtlasRemapSampleTests : BaseTestClass
{
    public AtlasRemapSampleTests()
    {
        StandardElementsManager.Self.Initialize();
        Mock<IContentLoader> loader = new();
        loader.Setup(x => x.LoadContent<Texture2D>(It.IsAny<string>()))
            .Returns((string name) => name.EndsWith("Atlas.png") ? MakeTexture(256, 256, name) : MakeTexture(32, 32, name));
        LoaderManager.Self.ContentLoader = loader.Object;
    }

    private static Texture2D MakeTexture(int width, int height, string name)
    {
        Type type = typeof(Texture2D);
        var texture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        type.GetField("width", flags)!.SetValue(texture, width);
        type.GetField("height", flags)!.SetValue(texture, height);
        texture.Name = name;
        return texture;
    }

    #region Docs sample

    public class AtlasSprite : Sprite, ITextureCoordinate, IAspectRatio
    {
        System.Drawing.Rectangle? region;
        System.Drawing.Rectangle? requested;

        public AtlasSprite() : base(null) { }

        // Where the original file sits in the atlas, or null if the file is not packed
        public System.Drawing.Rectangle? Region
        {
            get => region;
            set { region = value; UpdateSourceRectangle(); }
        }

        // Gum reads and writes texture coordinates here, measured inside the original file
        System.Drawing.Rectangle? ITextureCoordinate.SourceRectangle
        {
            get => requested;
            set { requested = value; UpdateSourceRectangle(); }
        }

        float? ITextureCoordinate.TextureWidth => region?.Width ?? TextureWidth;
        float? ITextureCoordinate.TextureHeight => region?.Height ?? TextureHeight;

        float IAspectRatio.AspectRatio => region is System.Drawing.Rectangle r
            ? r.Width / (float)r.Height
            : Texture != null ? Texture.Width / (float)Texture.Height : 1;

        // The sprite draws the requested coordinates moved into the region
        void UpdateSourceRectangle() => SourceRectangle = region is System.Drawing.Rectangle r
            ? requested is System.Drawing.Rectangle q
                ? new System.Drawing.Rectangle(r.X + q.X, r.Y + q.Y, q.Width, q.Height)
                : r
            : requested;
    }

    private static void InstallAtlasRemap()
    {
        // Initialize
        // Fill this from your packer's output. Keys are SourceFile values as the Gum project stores them.
        var atlasRegions = new System.Collections.Generic.Dictionary<string, System.Drawing.Rectangle>
        {
            ["Icons/Sword.png"] = new System.Drawing.Rectangle(64, 32, 32, 32),
            ["Icons/Shield.png"] = new System.Drawing.Rectangle(96, 32, 64, 32),
        };
        const string atlasFile = "Atlas.png";

        ElementSaveExtensions.RegisterGueInstantiation("Sprite", () =>
        {
            var runtime = new SpriteRuntime(fullInstantiation: false);
            runtime.SetContainedObject(new AtlasSprite());
            runtime.Width = 100;
            runtime.Height = 100;
            runtime.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
            runtime.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
            return runtime;
        }, overwriteIfAlreadyExists: true);

        var defaultSetProperty = GraphicalUiElement.SetPropertyOnRenderable;
        GraphicalUiElement.SetPropertyOnRenderable = (renderable, gue, name, value) =>
        {
            if (name == "SourceFile" && renderable is AtlasSprite sprite)
            {
                if (value is string file && atlasRegions.TryGetValue(file, out var region))
                {
                    sprite.Region = region;
                    value = atlasFile;
                }
                else
                {
                    sprite.Region = null;
                }
            }
            return defaultSetProperty(renderable, gue, name, value);
        };
    }

    #endregion

    private static readonly System.Drawing.Rectangle SwordRegion = new System.Drawing.Rectangle(64, 32, 32, 32);

    private static void Add(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static GumProjectSave NewProject()
    {
        GumProjectSave project = new GumProjectSave();
        foreach (string name in new[] { "Container", "Sprite" })
        {
            StandardElementSave element = new StandardElementSave { Name = name };
            element.States.Add(StandardElementsManager.Self.GetDefaultStateFor(name)!);
            element.DefaultState!.ParentContainer = element;
            project.StandardElements.Add(element);
        }
        StandardRuntimeRegistrations.Register();
        ObjectFinder.Self.GumProjectSave = project;
        return project;
    }

    private static ComponentSave AddComponent(GumProjectSave project, string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        return component;
    }

    private static ComponentSave AddHolderWithSprite(GumProjectSave project, string sourceFile)
    {
        ComponentSave holder = AddComponent(project, "Holder", "Container");
        holder.Instances.Add(new InstanceSave { Name = "Spr", BaseType = "Sprite", ParentContainer = holder });
        Add(holder.DefaultState!, "Spr.SourceFile", "string", sourceFile);
        return holder;
    }

    // The constructor shape by-reference code generation emits for a component.
    private class HolderRuntime : ContainerRuntime
    {
        public HolderRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
        {
            if (fullInstantiation)
            {
                var element = ObjectFinder.Self.GetElementSave("Holder");
                element?.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
            }
        }
    }

    [Fact]
    public void ByReferenceGeneratedComponent_ChildSpriteDrawsRegion()
    {
        GumProjectSave project = NewProject();
        AddHolderWithSprite(project, "Icons/Sword.png");
        InstallAtlasRemap();

        HolderRuntime holder = new HolderRuntime();

        var sprite = holder.GetGraphicalUiElementByName("Spr")!.RenderableComponent.ShouldBeOfType<AtlasSprite>();
        sprite.Texture!.Name.ShouldEndWith("Atlas.png");
        sprite.SourceRectangle.ShouldBe(SwordRegion);
    }

    [Fact]
    public void CategoryState_SwitchingAddressAndFile_StaysInRegion()
    {
        GumProjectSave project = NewProject();
        ComponentSave holder = AddHolderWithSprite(project, "Icons/Sword.png");
        Add(holder.DefaultState!, "Spr.TextureLeft", "int", 8);
        Add(holder.DefaultState!, "Spr.TextureWidth", "int", 16);
        Add(holder.DefaultState!, "Spr.TextureHeight", "int", 16);
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        StateSave cropped = new StateSave { Name = "Cropped", ParentContainer = holder };
        Add(cropped, "Spr.TextureAddress", "TextureAddress", TextureAddress.Custom);
        StateSave whole = new StateSave { Name = "Whole", ParentContainer = holder };
        Add(whole, "Spr.TextureAddress", "TextureAddress", TextureAddress.EntireTexture);
        StateSave loose = new StateSave { Name = "Loose", ParentContainer = holder };
        Add(loose, "Spr.SourceFile", "string", "Icons/Unpacked.png");
        category.States.AddRange(new[] { cropped, whole, loose });
        holder.Categories.Add(category);
        InstallAtlasRemap();
        GraphicalUiElement root = holder.ToGraphicalUiElement()!;
        var sprite = (Sprite)root.GetGraphicalUiElementByName("Spr")!.RenderableComponent!;

        root.ApplyState(cropped);
        sprite.SourceRectangle.ShouldBe(new System.Drawing.Rectangle(72, 32, 16, 16));

        root.ApplyState(whole);
        sprite.SourceRectangle.ShouldBe(SwordRegion);

        root.ApplyState(loose);
        sprite.Texture!.Name.ShouldEndWith("Unpacked.png");
        sprite.SourceRectangle.ShouldBeNull();
    }

    [Fact]
    public void CodeOnlySpriteRuntime_IsNotRemapped()
    {
        InstallAtlasRemap();

        // Fully generated code does `new SpriteRuntime()` then sets SourceFileName.
        var runtime = new SpriteRuntime();
        runtime.SourceFileName = "Icons/Sword.png";

        runtime.RenderableComponent.ShouldNotBeOfType<AtlasSprite>();
        ((Sprite)runtime.RenderableComponent!).Texture!.Name.ShouldEndWith("Sword.png");
    }

    [Fact]
    public void CustomCoordinatesInheritedFromBase_AreOffsetIntoRegion()
    {
        GumProjectSave project = NewProject();
        ComponentSave iconBase = AddComponent(project, "IconBase", "Sprite");
        Add(iconBase.DefaultState!, "TextureAddress", "TextureAddress", TextureAddress.Custom);
        Add(iconBase.DefaultState!, "TextureLeft", "int", 8);
        Add(iconBase.DefaultState!, "TextureTop", "int", 4);
        Add(iconBase.DefaultState!, "TextureWidth", "int", 16);
        Add(iconBase.DefaultState!, "TextureHeight", "int", 12);
        ComponentSave derived = AddComponent(project, "SwordIcon", "IconBase");
        Add(derived.DefaultState!, "SourceFile", "string", "Icons/Sword.png");
        InstallAtlasRemap();

        GraphicalUiElement root = derived.ToGraphicalUiElement()!;

        ((Sprite)root.RenderableComponent!).SourceRectangle.ShouldBe(new System.Drawing.Rectangle(72, 36, 16, 12));
        root.AbsoluteWidth.ShouldBe(16);
    }

    [Fact]
    public void EntireTexture_DrawsRegion_AndSizesToRegion()
    {
        GumProjectSave project = NewProject();
        ComponentSave holder = AddHolderWithSprite(project, "Icons/Sword.png");
        InstallAtlasRemap();

        GraphicalUiElement root = holder.ToGraphicalUiElement()!;

        GraphicalUiElement spr = root.GetGraphicalUiElementByName("Spr")!;
        var sprite = (Sprite)spr.RenderableComponent!;
        sprite.Texture!.Name.ShouldEndWith("Atlas.png");
        sprite.SourceRectangle.ShouldBe(SwordRegion);
        spr.AbsoluteWidth.ShouldBe(32);
    }

    [Fact]
    public void MaintainFileAspectRatio_UsesRegionAspectRatio()
    {
        GumProjectSave project = NewProject();
        ComponentSave holder = AddHolderWithSprite(project, "Icons/Shield.png");
        Add(holder.DefaultState!, "Spr.WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
        Add(holder.DefaultState!, "Spr.Width", "float", 20f);
        Add(holder.DefaultState!, "Spr.HeightUnits", "DimensionUnitType", DimensionUnitType.MaintainFileAspectRatio);
        Add(holder.DefaultState!, "Spr.Height", "float", 100f);
        InstallAtlasRemap();

        GraphicalUiElement root = holder.ToGraphicalUiElement()!;

        // The Shield region is 64x32; the whole atlas is square.
        root.GetGraphicalUiElementByName("Spr")!.AbsoluteHeight.ShouldBe(10);
    }
}
