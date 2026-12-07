using System;
using System.Collections.Generic;
using System.Drawing;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// SPIKE (not for merge): can user code remap project sprites onto a packed atlas at load time by wrapping
/// GraphicalUiElement.SetPropertyOnRenderable? Each test pins observed behavior.
/// </summary>
public class AtlasRemapSpikeTests : BaseTestClass
{
    private static readonly Rectangle SwordRegion = new Rectangle(64, 32, 32, 32);

    private readonly IContentLoader? _originalLoader;
    private readonly Func<IRenderableIpso, GraphicalUiElement, string, object?, bool> _originalSet;
    private readonly Func<string, ISystemManagers, IRenderable?>? _originalCreate;
    private readonly List<string> _hookCalls = new();

    public AtlasRemapSpikeTests()
    {
        StandardElementsManager.Self.Initialize();
        _originalLoader = LoaderManager.Self.ContentLoader;
        Mock<IContentLoader> loader = new();
        loader.Setup(x => x.LoadContent<Texture2D>(It.IsAny<string>()))
            .Returns((string name) => name.EndsWith("Atlas.png") ? MakeTexture(256, 256, name) : MakeTexture(32, 32, name));
        LoaderManager.Self.ContentLoader = loader.Object;
        _originalSet = GraphicalUiElement.SetPropertyOnRenderable;
        _originalCreate = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
    }

    public override void Dispose()
    {
        GraphicalUiElement.SetPropertyOnRenderable = _originalSet;
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _originalCreate;
        LoaderManager.Self.ContentLoader = _originalLoader;
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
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

    #region The user-facing snippet under test

    // What the docs page would ship (plus the atlas map). Region lives on the renderable itself, so no
    // ConditionalWeakTable is needed.
    private class AtlasSprite : Sprite, ITextureCoordinate, IAspectRatio
    {
        private Rectangle? _region;
        private Rectangle? _requested;

        public AtlasSprite() : base(null) { }

        public Rectangle? Region
        {
            get => _region;
            set { _region = value; Remap(); }
        }

        private void Remap() => SourceRectangle = _region is Rectangle r
            ? (_requested is Rectangle q ? new Rectangle(q.X + r.X, q.Y + r.Y, q.Width, q.Height) : r)
            : _requested;

        Rectangle? ITextureCoordinate.SourceRectangle
        {
            get => _requested;
            set { _requested = value; Remap(); }
        }

        float? ITextureCoordinate.TextureWidth => _region?.Width ?? TextureWidth;
        float? ITextureCoordinate.TextureHeight => _region?.Height ?? TextureHeight;
        float IAspectRatio.AspectRatio => _region is Rectangle r ? r.Width / (float)r.Height
            : Texture != null ? Texture.Width / (float)Texture.Height : 1;
    }

    private void InstallAtlas(Dictionary<string, Rectangle> map, string atlasFile = "Atlas.png")
    {
        // Loading builds a Sprite through the registered runtime (new SpriteRuntime() hard-codes new Sprite),
        // so the renderable is swapped here, not in CustomCreateGraphicalComponentFunc.
        ElementSaveExtensions.RegisterGueInstantiation("Sprite", () =>
        {
            var runtime = new Gum.GueDeriving.SpriteRuntime(fullInstantiation: false);
            runtime.SetContainedObject(new AtlasSprite());
            runtime.Width = 100;
            runtime.Height = 100;
            runtime.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
            runtime.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
            return runtime;
        }, overwriteIfAlreadyExists: true);

        var originalSet = GraphicalUiElement.SetPropertyOnRenderable;
        GraphicalUiElement.SetPropertyOnRenderable = (renderable, gue, name, value) =>
        {
            _hookCalls.Add($"{name}={value}");
            if (name == "SourceFile" && renderable is AtlasSprite sprite)
            {
                if (value is string file && map.TryGetValue(file, out Rectangle region))
                {
                    sprite.Region = region;
                    return originalSet(renderable, gue, name, atlasFile);
                }
                sprite.Region = null;
            }
            return originalSet(renderable, gue, name, value);
        };
    }

    #endregion

    #region Project data

    private static void Add(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static GumProjectSave NewProject()
    {
        GumProjectSave project = new GumProjectSave();
        foreach (string name in new[] { "Container", "Sprite", "NineSlice" })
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

    private static StateSave AddCategoryState(ComponentSave component, string category, string state)
    {
        StateSaveCategory cat = new StateSaveCategory { Name = category };
        StateSave saved = new StateSave { Name = state, ParentContainer = component };
        cat.States.Add(saved);
        component.Categories.Add(cat);
        return saved;
    }

    #endregion

    [Fact]
    public void Hook_SeesSourceFile_FromBaseInstanceAndCategory_ButNeverTextureCoordinates()
    {
        GumProjectSave project = NewProject();
        ComponentSave iconBase = AddComponent(project, "IconBase", "Sprite");
        Add(iconBase.DefaultState, "SourceFile", "string", "Icons/Shield.png");
        Add(iconBase.DefaultState, "TextureAddress", "TextureAddress", TextureAddress.Custom);
        Add(iconBase.DefaultState, "TextureLeft", "int", 4);
        ComponentSave derived = AddComponent(project, "DerivedIcon", "IconBase");
        ComponentSave holder = AddComponent(project, "Holder", "Container");
        holder.Instances.Add(new InstanceSave { Name = "Spr", BaseType = "Sprite", ParentContainer = holder });
        Add(holder.DefaultState, "Spr.SourceFile", "string", "Icons/Sword.png");
        StateSave equipped = AddCategoryState(holder, "Look", "Equipped");
        Add(equipped, "Spr.SourceFile", "string", "Icons/Bow.png");
        Add(equipped, "Spr.TextureTop", "int", 3);
        InstallAtlas(new Dictionary<string, Rectangle>());

        derived.ToGraphicalUiElement();
        GraphicalUiElement root = holder.ToGraphicalUiElement();
        root.ApplyState(equipped);

        _hookCalls.ShouldContain("SourceFile=Icons/Shield.png"); // inherited from base component
        _hookCalls.ShouldContain("SourceFile=Icons/Sword.png");  // instance in default state
        _hookCalls.ShouldContain("SourceFile=Icons/Bow.png");    // category state
        // Texture coordinates are claimed by GraphicalUiElement.TrySetValueOnThis before the hook.
        _hookCalls.ShouldNotContain(c => c.StartsWith("Texture"));
    }

    [Fact]
    public void NaiveHook_SettingSourceRectangleDirectly_IsWipedByLayout()
    {
        GumProjectSave project = NewProject();
        ComponentSave holder = AddComponent(project, "Holder", "Container");
        holder.Instances.Add(new InstanceSave { Name = "Spr", BaseType = "Sprite", ParentContainer = holder });
        Add(holder.DefaultState, "Spr.SourceFile", "string", "Icons/Sword.png");
        var originalSet = GraphicalUiElement.SetPropertyOnRenderable;
        GraphicalUiElement.SetPropertyOnRenderable = (renderable, gue, name, value) =>
        {
            if (name == "SourceFile" && renderable is Sprite sprite && value is "Icons/Sword.png")
            {
                bool handled = originalSet(renderable, gue, name, "Atlas.png");
                sprite.SourceRectangle = SwordRegion;
                return handled;
            }
            return originalSet(renderable, gue, name, value);
        };

        GraphicalUiElement root = holder.ToGraphicalUiElement();
        root.UpdateLayout();

        var spr = (Sprite)root.GetGraphicalUiElementByName("Spr")!.RenderableComponent;
        spr.Texture!.Name.ShouldEndWith("Atlas.png");
        spr.SourceRectangle.ShouldBeNull(); // EntireTexture layout overwrote the region
    }

    [Fact]
    public void AtlasSprite_EntireTexture_DrawsRegion_AndSizesToRegion()
    {
        GumProjectSave project = NewProject();
        ComponentSave holder = AddComponent(project, "Holder", "Container");
        holder.Instances.Add(new InstanceSave { Name = "Spr", BaseType = "Sprite", ParentContainer = holder });
        Add(holder.DefaultState, "Spr.SourceFile", "string", "Icons/Sword.png");
        InstallAtlas(new Dictionary<string, Rectangle> { ["Icons/Sword.png"] = SwordRegion });

        GraphicalUiElement root = holder.ToGraphicalUiElement();

        GraphicalUiElement spr = root.GetGraphicalUiElementByName("Spr")!;
        var sprite = (Sprite)spr.RenderableComponent;
        sprite.Texture!.Name.ShouldEndWith("Atlas.png");
        sprite.SourceRectangle.ShouldBe(SwordRegion);
        spr.GetAbsoluteWidth().ShouldBe(32); // PercentageOfSourceFile follows the region, not the atlas
    }

    [Fact]
    public void AtlasSprite_CustomCoordsBeforeSourceFile_InheritedFromBase_AreOffsetIntoRegion()
    {
        GumProjectSave project = NewProject();
        ComponentSave iconBase = AddComponent(project, "IconBase", "Sprite");
        Add(iconBase.DefaultState, "TextureAddress", "TextureAddress", TextureAddress.Custom);
        Add(iconBase.DefaultState, "TextureLeft", "int", 8);
        Add(iconBase.DefaultState, "TextureTop", "int", 4);
        Add(iconBase.DefaultState, "TextureWidth", "int", 16);
        Add(iconBase.DefaultState, "TextureHeight", "int", 12);
        ComponentSave derived = AddComponent(project, "SwordIcon", "IconBase");
        Add(derived.DefaultState, "SourceFile", "string", "Icons/Sword.png");
        InstallAtlas(new Dictionary<string, Rectangle> { ["Icons/Sword.png"] = SwordRegion });

        GraphicalUiElement root = derived.ToGraphicalUiElement();

        ((Sprite)root.RenderableComponent).SourceRectangle.ShouldBe(new Rectangle(72, 36, 16, 12));
        root.GetAbsoluteWidth().ShouldBe(16);
    }

    [Fact]
    public void AtlasSprite_CategoryStateSwitchesAddressAndFile_StaysInRegion()
    {
        GumProjectSave project = NewProject();
        ComponentSave holder = AddComponent(project, "Holder", "Container");
        holder.Instances.Add(new InstanceSave { Name = "Spr", BaseType = "Sprite", ParentContainer = holder });
        Add(holder.DefaultState, "Spr.SourceFile", "string", "Icons/Sword.png");
        Add(holder.DefaultState, "Spr.TextureLeft", "int", 8);
        Add(holder.DefaultState, "Spr.TextureWidth", "int", 16);
        Add(holder.DefaultState, "Spr.TextureHeight", "int", 16);
        StateSave custom = AddCategoryState(holder, "Look", "Cropped");
        Add(custom, "Spr.TextureAddress", "TextureAddress", TextureAddress.Custom);
        StateSave whole = new StateSave { Name = "Whole", ParentContainer = holder };
        Add(whole, "Spr.TextureAddress", "TextureAddress", TextureAddress.EntireTexture);
        holder.Categories[0].States.Add(whole);
        StateSave loose = new StateSave { Name = "Loose", ParentContainer = holder };
        Add(loose, "Spr.SourceFile", "string", "Icons/Unpacked.png");
        holder.Categories[0].States.Add(loose);
        InstallAtlas(new Dictionary<string, Rectangle> { ["Icons/Sword.png"] = SwordRegion });
        GraphicalUiElement root = holder.ToGraphicalUiElement();
        var sprite = (Sprite)root.GetGraphicalUiElementByName("Spr")!.RenderableComponent;

        root.ApplyState(custom);
        sprite.SourceRectangle.ShouldBe(new Rectangle(72, 32, 16, 16));

        root.ApplyState(whole);
        sprite.SourceRectangle.ShouldBe(SwordRegion);

        root.ApplyState(loose);
        sprite.Texture!.Name.ShouldEndWith("Unpacked.png");
        sprite.SourceRectangle.ShouldBeNull();
    }

    [Fact]
    public void CodeOnlySpriteRuntime_GetsPlainSprite_SoGeneratedCodeIsNotRemapped()
    {
        InstallAtlas(new Dictionary<string, Rectangle> { ["Icons/Sword.png"] = SwordRegion });

        // Fully generated code does `new SpriteRuntime()` then `SourceFileName = ...`.
        var runtime = new Gum.GueDeriving.SpriteRuntime();
        runtime.SourceFileName = "Icons/Sword.png";

        _hookCalls.ShouldContain("SourceFile=Icons/Sword.png"); // the hook does run
        runtime.RenderableComponent.ShouldNotBeOfType<AtlasSprite>(); // but the ctor hard-codes new Sprite(null)
        ((Sprite)runtime.RenderableComponent).Texture!.Name.ShouldEndWith("Sword.png");
    }
}
