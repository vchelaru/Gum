using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Graphics.Animation;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.IO;
using Xunit;
#if SKIA_LINKED_TESTS
using NineSlice = SkiaGum.Renderables.NineSlice;
using Texture = SkiaSharp.SKBitmap;
#elif RAYLIB_LINKED_TESTS
using NineSlice = Gum.Renderables.NineSlice;
using Texture = Raylib_cs.Texture2D;
#else
using NineSlice = RenderingLibrary.Graphics.NineSlice;
using Texture = Microsoft.Xna.Framework.Graphics.Texture2D;
#endif

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A setter that changes the size an element lays out at lays the element and its parent out, set directly or by a
/// state. A state marks only what it changed (#9651), so nothing else would.
/// </summary>
public class RenderableSizeSetterLayoutTests : BaseTestClass
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CircleRadius_ResizesTheCircleAndItsParent(bool setByState)
    {
        CircleRuntime circle = new();
        ContainerRuntime panel = PanelWith(circle);

        Set(circle, panel, "Radius", 30f, setByState);

        SizeOf(circle).ShouldBe((60, 60));
        SizeOf(panel).ShouldBe((60, 60));
    }

    [Fact]
    public void CircleRadius_SameValueOrSuspended_RunsNoLayout()
    {
        CircleRuntime circle = new();
        ContainerRuntime panel = PanelWith(circle);
        circle.SetProperty("Radius", 30f);

        LayoutsRunBy(() => circle.SetProperty("Radius", 30f)).ShouldBe(0);

        circle.SuspendLayout();
        LayoutsRunBy(() => circle.SetProperty("Radius", 40f)).ShouldBe(0);
        circle.ResumeLayout();
        SizeOf(panel).ShouldBe((80, 80));
    }

    // Both frames show the same 20x10 region, so no texture value changes with the frame.
    [Theory]
    [InlineData(false, false, "AnimationChains")]
    [InlineData(true, false, "AnimationChains")]
#if SKIA_LINKED_TESTS
    // By name, the other runtimes write the chains to the renderable, which shows no frame until it animates.
    [InlineData(false, true, "AnimationChains")]
    [InlineData(true, true, "AnimationChains")]
#endif
    [InlineData(false, true, "AnimationChainFrameIndex")]
    [InlineData(true, true, "AnimationChainFrameIndex")]
    [InlineData(false, true, "AnimationChainTime")]
    [InlineData(true, true, "AnimationChainTime")]
    [InlineData(false, false, "CurrentChainName")]
    [InlineData(true, false, "CurrentChainName")]
    public void AnimationSetter_ShowingAFrameOfAnotherTexture_ResizesTheElementAndItsParent(
        bool isNineSlice, bool setByState, string variable)
    {
        AnimationFrame small = Frame(20, 10, rightCoordinate: 1);
        AnimationFrame large = Frame(40, 10, rightCoordinate: .5f);
        GraphicalUiElement element = isNineSlice ? new NineSliceRuntime() : new SpriteRuntime();
        // Sized from the whole texture rather than from the region the frame shows.
        element.TextureAddress = TextureAddress.DimensionsBased;
        ContainerRuntime panel = AnimatedPanel(element, small, large);
        SizeOf(panel).ShouldBe((20, 10));

        Set(element, panel, variable, ValueShowing(variable, large), setByState);

        SizeOf(element).ShouldBe((40, 10));
        SizeOf(panel).ShouldBe((40, 10));
    }

    [Theory]
    [InlineData(false)]
#if SKIA_LINKED_TESTS
    [InlineData(true)]
#endif
    public void AnimationChains_ShowingAFrameTrimmedFromAnotherSize_ResizesTheSpriteAndItsParent(bool setByState)
    {
        AnimationFrame small = Frame(20, 10, rightCoordinate: 1);
        AnimationFrame trimmed = Frame(20, 10, rightCoordinate: 1);
        trimmed.OriginalWidth = 48;
        trimmed.OriginalHeight = 30;
        trimmed.TrimX = 0;
        trimmed.TrimY = 0;
        SpriteRuntime sprite = new();
        ContainerRuntime panel = AnimatedPanel(sprite, small, trimmed);
        SizeOf(panel).ShouldBe((20, 10));

        Set(sprite, panel, "AnimationChains", ValueShowing("AnimationChains", trimmed), setByState);

        SizeOf(sprite).ShouldBe((48, 30));
        SizeOf(panel).ShouldBe((48, 30));
    }

    [Fact]
    public void AnimationChainFrameIndex_OfTheFrameAlreadyShown_RunsNoLayout()
    {
        SpriteRuntime sprite = new();
        AnimatedPanel(sprite, Frame(20, 10, rightCoordinate: 1), Frame(40, 10, rightCoordinate: 1));
        sprite.AnimationChainFrameIndex = 1;

        LayoutsRunBy(() => sprite.AnimationChainFrameIndex = 1).ShouldBe(0);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void PlayingAnimation_ReachingAFrameOfAnotherSize_ResizesTheElementAndItsParent(bool isNineSlice, bool isTrimmed)
    {
        AnimationFrame small = Frame(20, 10, rightCoordinate: 1);
        // The same 20x10 region, of a larger texture or trimmed from a larger frame.
        AnimationFrame large = isTrimmed ? Frame(20, 10, rightCoordinate: 1) : Frame(40, 10, rightCoordinate: .5f);
        GraphicalUiElement element = isNineSlice ? new NineSliceRuntime() : new SpriteRuntime();
        if (isTrimmed)
        {
            large.OriginalWidth = 40;
            large.OriginalHeight = 10;
            large.TrimX = 0;
            large.TrimY = 0;
        }
        else
        {
            element.TextureAddress = TextureAddress.DimensionsBased;
        }
        ContainerRuntime panel = AnimatedPanel(element, small, large);
        SetDirectly(element, "Animate", true);
        SizeOf(panel).ShouldBe((20, 10));

        panel.AnimateSelf(1.5);

        SizeOf(element).ShouldBe((40, 10));
        SizeOf(panel).ShouldBe((40, 10));
    }

    [Fact]
    public void PlayingAnimation_ReachingAFrameOfTheSameSizeAndRegion_RunsNoLayout()
    {
        SpriteRuntime sprite = new();
        ContainerRuntime panel = AnimatedPanel(sprite, Frame(20, 10, rightCoordinate: 1), Frame(20, 10, rightCoordinate: 1));
        sprite.Animate = true;

        LayoutsRunBy(() => panel.AnimateSelf(1.5)).ShouldBe(0);

        sprite.AnimationChainFrameIndex.ShouldBe(1);
    }

    [Fact]
    public void NineSliceCurrentChainName_SetByAState_KeepsItsRegionInTheNextLayout()
    {
        AnimationFrame right = Frame(40, 10, rightCoordinate: 1);
        right.LeftCoordinate = .5f;
        NineSliceRuntime nineSlice = new();
        ContainerRuntime panel = AnimatedPanel(nineSlice, Frame(40, 10, rightCoordinate: .5f), right);

        Set(nineSlice, panel, "CurrentChainName", "Second", setByState: true);
        panel.UpdateLayout();

        nineSlice.TextureLeft.ShouldBe(20);
        ((ITextureCoordinate)nineSlice.RenderableComponent!).SourceRectangle!.Value.Left.ShouldBe(20);
    }

    // A NineSlice component with a Forms behavior builds as a DefaultFromFile*Runtime holding the renderable, not as
    // a NineSliceRuntime.
    [Fact]
    public void CurrentChainName_SetByAStateOfANineSliceFormsComponent_KeepsItsRegionInTheNextLayout()
    {
        ComponentSave component = new() { Name = "NineSliceButton", BaseType = "NineSlice" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSave state = new() { Name = "Highlighted", ParentContainer = component };
        state.Variables.Add(new VariableSave { Name = "CurrentChainName", Type = "string", Value = "Second", SetsValue = true });
        StateSaveCategory category = new() { Name = "Look" };
        category.States.Add(state);
        component.Categories.Add(category);
        GraphicalUiElement button = BuildInFormsProject(component);
        button.ShouldNotBeAssignableTo<NineSliceRuntime>();
        NineSlice nineSlice = button.RenderableComponent.ShouldBeOfType<NineSlice>();
        AnimationFrame right = Frame(40, 10, rightCoordinate: 1);
        right.LeftCoordinate = .5f;
        nineSlice.AnimationLogic.AnimationChains =
            new AnimationChainList { Chain("First", Frame(40, 10, rightCoordinate: .5f)), Chain("Second", right) };
        nineSlice.AnimationLogic.CurrentChainName = "First";
        button.UpdateTextureValuesFrom(nineSlice);

        button.ApplyState("Look", "Highlighted");
        button.UpdateLayout();

        nineSlice.AnimationLogic.CurrentChainName.ShouldBe("Second");
        button.TextureLeft.ShouldBe(20);
        ((ITextureCoordinate)nineSlice).SourceRectangle!.Value.Left.ShouldBe(20);
    }

    private static GraphicalUiElement BuildInFormsProject(ComponentSave component)
    {
        string directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "GumFull.sln")))
        {
            directory = Path.GetDirectoryName(directory)!;
        }
        GumProjectSave project = GumProjectSave.Load(
            Path.Combine(directory, "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx"), out _)!;
        project.Components.Add(component);
        StandardElementsManager.Self.Initialize();
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        try
        {
            return component.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        }
        finally
        {
            // Not every platform's test base undoes it.
            Gum.Forms.FormsUtilities.UnregisterFromFileFormRuntimeDefaults();
        }
    }

    private static int LayoutsRunBy(Action action)
    {
        int before = GraphicalUiElement.UpdateLayoutCallCount;
        action();
        return GraphicalUiElement.UpdateLayoutCallCount - before;
    }

    private static object ValueShowing(string variable, AnimationFrame frame) => variable switch
    {
        "AnimationChains" => new AnimationChainList { Chain("First", frame) },
        "AnimationChainFrameIndex" => 1,
        "AnimationChainTime" => 1.5,
        _ => "Second",
    };

    // The first chain plays both frames, the second only the second one.
    private static ContainerRuntime AnimatedPanel(GraphicalUiElement element, AnimationFrame first, AnimationFrame second)
    {
        element.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
        element.Width = 100;
        element.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
        element.Height = 100;
        AnimationChainList chains = new() { Chain("First", first, second), Chain("Second", second) };
        SetDirectly(element, "AnimationChains", chains);
        SetDirectly(element, "CurrentChainName", "First");
        return PanelWith(element);
    }

    private static AnimationChain Chain(string name, params AnimationFrame[] frames)
    {
        AnimationChain chain = new() { Name = name };
        chain.AddRange(frames);
        return chain;
    }

    private static AnimationFrame Frame(int textureWidth, int textureHeight, float rightCoordinate) => new()
    {
        FrameLength = 1,
        Texture = NewTexture(textureWidth, textureHeight),
        RightCoordinate = rightCoordinate,
        BottomCoordinate = 1,
    };

    // Only the size is read, so no graphics device is needed.
    private static Texture NewTexture(int width, int height)
    {
#if SKIA_LINKED_TESTS
        return new Texture(width, height);
#elif RAYLIB_LINKED_TESTS
        return new Texture { Id = 1, Width = width, Height = height };
#else
        const System.Reflection.BindingFlags Flags =
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        Texture texture = (Texture)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Texture));
        typeof(Texture).GetField("width", Flags)!.SetValue(texture, width);
        typeof(Texture).GetField("height", Flags)!.SetValue(texture, height);
        return texture;
#endif
    }

    private static ContainerRuntime PanelWith(GraphicalUiElement child)
    {
        ContainerRuntime panel = new();
        panel.WidthUnits = DimensionUnitType.RelativeToChildren;
        panel.Width = 0;
        panel.HeightUnits = DimensionUnitType.RelativeToChildren;
        panel.Height = 0;
        child.Name = "Child";
        panel.AddChild(child);
        panel.UpdateLayout();
        panel.UpdateLayout();
        return panel;
    }

    private static void Set(GraphicalUiElement element, ContainerRuntime panel, string variable, object value, bool setByState)
    {
        if (setByState)
        {
            StateSave state = new();
            state.Variables.Add(new VariableSave { Name = "Child." + variable, Value = value, SetsValue = true });
            panel.ApplyState(state);
        }
        else
        {
            SetDirectly(element, variable, value);
        }
    }

    // Through the property, as game code sets it.
    private static void SetDirectly(GraphicalUiElement element, string property, object value) =>
        element.GetType().GetProperty(property)!.SetValue(element, value);

    private static (float Width, float Height) SizeOf(GraphicalUiElement element) =>
        (element.AbsoluteWidth, element.AbsoluteHeight);
}
