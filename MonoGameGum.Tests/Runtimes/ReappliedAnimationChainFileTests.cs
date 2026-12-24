using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Graphics.Animation;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
#if SKIA_LINKED_TESTS
using FrameTexture = SkiaSharp.SKBitmap;
#elif RAYLIB_LINKED_TESTS
using FrameTexture = Raylib_cs.Texture2D;
#else
using System.Reflection;
using System.Runtime.CompilerServices;
using FrameTexture = Microsoft.Xna.Framework.Graphics.Texture2D;
#endif

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A frame writes its own region to the renderable, but TextureAddress decides the region drawn. Applying a frame
/// whose values the element already has must still leave the region TextureAddress gives.
/// </summary>
public class ReappliedAnimationChainFileTests : BaseTestClass
{
    private const string ChainFile = "/ReappliedAnimationChainFileTests/walk.achx";

    public static TheoryData<bool, TextureAddress, bool, bool> Cases()
    {
        TheoryData<bool, TextureAddress, bool, bool> cases = new();
        foreach (bool isNineSlice in new[] { false, true })
        {
            foreach (TextureAddress address in Enum.GetValues<TextureAddress>())
            {
                foreach (bool animate in new[] { false, true })
                {
                    cases.Add(isNineSlice, address, animate, false);
                    cases.Add(isNineSlice, address, animate, true);
                }
            }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void SourceFileAppliedTwice_MatchesAppliedOnce(bool isNineSlice, TextureAddress address, bool animate, bool setByState)
    {
        // Two 16x8 frames on a 64x32 texture, at x 16 and x 32.
        CacheChain(NewFrame(NewTexture(64, 32), 0.25f), NewFrame(NewTexture(64, 32), 0.5f));
        (GraphicalUiElement once, ContainerRuntime onceParent) = Build(isNineSlice, address, animate);
        (GraphicalUiElement twice, ContainerRuntime twiceParent) = Build(isNineSlice, address, animate);

        SetSourceFile(once, onceParent, setByState);
        SetSourceFile(twice, twiceParent, setByState);
        onceParent.AnimateSelf(0.15);
        twiceParent.AnimateSelf(0.15);
        SetSourceFile(twice, twiceParent, setByState);

        int left = animate ? 32 : 16;
        System.Drawing.Rectangle expected = address == TextureAddress.DimensionsBased
            ? new System.Drawing.Rectangle(left, 8, 40, 20)
            : new System.Drawing.Rectangle(left, 8, 16, 8);
        ((ITextureCoordinate)once.RenderableComponent!).SourceRectangle.ShouldBe(expected);
        Describe(twice).ShouldBe(Describe(once));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrameWithTheSameRegionOnAnotherTexture_KeepsTheDimensionsBasedRegion(bool isNineSlice)
    {
        CacheChain(NewFrame(NewTexture(64, 32), 0.25f), NewFrame(NewTexture(64, 32), 0.25f));
        (GraphicalUiElement element, ContainerRuntime parent) = Build(isNineSlice, TextureAddress.DimensionsBased, animate: true);
        SetSourceFile(element, parent, setByState: false);

        parent.AnimateSelf(0.15);

        FrameIndexOf(element).ShouldBe(1);
        ((ITextureCoordinate)element.RenderableComponent!).SourceRectangle
            .ShouldBe(new System.Drawing.Rectangle(16, 8, 40, 20));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrameWithUnchangedValues_CausesNoLayout_WhenDimensionsBased(bool isNineSlice)
    {
        CacheChain(NewFrame(NewTexture(64, 32), 0.25f), NewFrame(NewTexture(64, 32), 0.25f));
        (GraphicalUiElement element, ContainerRuntime parent) = Build(isNineSlice, TextureAddress.DimensionsBased, animate: true);
        parent.WidthUnits = DimensionUnitType.RelativeToChildren;
        parent.HeightUnits = DimensionUnitType.RelativeToChildren;
        SetSourceFile(element, parent, setByState: false);
        int layoutsBefore = GraphicalUiElement.UpdateLayoutCallCount;

        parent.AnimateSelf(0.15);

        FrameIndexOf(element).ShouldBe(1);
        GraphicalUiElement.UpdateLayoutCallCount.ShouldBe(layoutsBefore);
    }

    // With a missing chain no frame is applied, so the values of the last frame stay.
    [Theory]
    [InlineData("Walk", false)]
    [InlineData("Walk", true)]
    [InlineData("Missing", false)]
    [InlineData("Missing", true)]
    public void CurrentChainName_KeepsTheFrameSize_WhenSwitchedFromDimensionsBasedToCustom(string chainName, bool setByState)
    {
        CacheChain(NewFrame(NewTexture(64, 32), 0.25f), NewFrame(NewTexture(64, 32), 0.5f));
        (GraphicalUiElement element, ContainerRuntime parent) = Build(isNineSlice: false, TextureAddress.DimensionsBased, animate: false);
        SetSourceFile(element, parent, setByState);

        SetVariable(element, parent, "CurrentChainName", chainName, setByState);
        SetVariable(element, parent, "CurrentChainName", chainName, setByState);
        element.TextureAddress = TextureAddress.Custom;

        ((ITextureCoordinate)element.RenderableComponent!).SourceRectangle
            .ShouldBe(new System.Drawing.Rectangle(16, 8, 16, 8));
    }

    // A NineSlice root with a Forms behavior is a plain element, which takes the name through the dispatcher's own branch.
    [Theory]
    [InlineData("Walk", false)]
    [InlineData("Walk", true)]
    [InlineData("Missing", false)]
    [InlineData("Missing", true)]
    public void CurrentChainNameOnAPlainNineSliceElement_KeepsTheFrameSize_WhenDimensionsBased(string chainName, bool setByState)
    {
        CacheChain(NewFrame(NewTexture(64, 32), 0.25f));
        GraphicalUiElement plain = new((IRenderable)new NineSliceRuntime().RenderableComponent!);
        (GraphicalUiElement element, ContainerRuntime parent) = Build(plain, TextureAddress.DimensionsBased, animate: false);
        SetSourceFile(element, parent, setByState);

        SetVariable(element, parent, "CurrentChainName", chainName, setByState);
        SetVariable(element, parent, "CurrentChainName", chainName, setByState);

        ITextureCoordinate renderable = (ITextureCoordinate)element.RenderableComponent!;
        renderable.SourceRectangle.ShouldBe(new System.Drawing.Rectangle(16, 8, 40, 20));
        element.TextureAddress = TextureAddress.Custom;
        renderable.SourceRectangle.ShouldBe(new System.Drawing.Rectangle(16, 8, 16, 8));
    }

    // Applying the file reaches a different method on a NineSlice, with no name variable involved.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SourceFile_KeepsTheFrameSize_WhenTheNamedChainIsMissing(bool isNineSlice)
    {
        CacheChain(NewFrame(NewTexture(64, 32), 0.25f));
        (GraphicalUiElement element, ContainerRuntime parent) = Build(isNineSlice, TextureAddress.DimensionsBased, animate: false);
        SetSourceFile(element, parent, setByState: false);
        if (element is SpriteRuntime sprite)
        {
            sprite.CurrentChainName = "Missing";
        }
        else
        {
            ((NineSliceRuntime)element).CurrentChainName = "Missing";
        }

        SetSourceFile(element, parent, setByState: false);

        element.TextureWidth.ShouldBe(16);
        element.TextureHeight.ShouldBe(8);
    }

    public static TheoryData<string, TextureAddress, string, string?, bool> NoFrameCases()
    {
        TheoryData<string, TextureAddress, string, string?, bool> cases = new();
        foreach (string kind in new[] { "Sprite", "NineSlice", "PlainNineSlice" })
        {
            foreach (TextureAddress address in new[] { TextureAddress.Custom, TextureAddress.EntireTexture })
            {
                foreach (string variable in new[] { "CurrentChainName", "SourceFile" })
                {
                    foreach (string? chainName in new[] { "Missing", null })
                    {
                        cases.Add(kind, address, variable, chainName, false);
                        cases.Add(kind, address, variable, chainName, true);
                    }
                }
            }
        }
        return cases;
    }

    // #9723: no layout has replaced the DimensionsBased region on the renderable yet while suspended.
    [Theory]
    [MemberData(nameof(NoFrameCases))]
    public void SwitchFromDimensionsBased_KeepsTheTextureValues_WhenNoFrameIsApplied(
        string kind, TextureAddress address, string variable, string? chainName, bool isSuspended)
    {
        CacheChain(NewFrame(NewTexture(64, 32), 0.25f));
        GraphicalUiElement built = kind switch
        {
            "Sprite" => new SpriteRuntime(),
            "NineSlice" => new NineSliceRuntime(),
            _ => new GraphicalUiElement((IRenderable)new NineSliceRuntime().RenderableComponent!),
        };
        (GraphicalUiElement element, ContainerRuntime parent) = Build(built, TextureAddress.DimensionsBased, animate: false);
        SetSourceFile(element, parent, setByState: false);
        if (isSuspended)
        {
            element.SuspendLayout();
        }
        if (variable == "SourceFile")
        {
            element.SetProperty("CurrentChainName", chainName);
        }

        element.TextureAddress = address;
        element.SetProperty(variable, variable == "SourceFile" ? ChainFile : chainName);
        if (isSuspended)
        {
            element.ResumeLayout();
        }

        element.TextureAddress.ShouldBe(address);
        element.TextureWidth.ShouldBe(16);
        element.TextureHeight.ShouldBe(8);
        System.Drawing.Rectangle? expected = address == TextureAddress.Custom ? new System.Drawing.Rectangle(16, 8, 16, 8) : null;
        ((ITextureCoordinate)element.RenderableComponent!).SourceRectangle.ShouldBe(expected);
    }

    private static (GraphicalUiElement element, ContainerRuntime parent) Build(bool isNineSlice, TextureAddress address, bool animate) =>
        Build(isNineSlice ? new NineSliceRuntime() : new SpriteRuntime(), address, animate);

    private static (GraphicalUiElement element, ContainerRuntime parent) Build(GraphicalUiElement element, TextureAddress address, bool animate)
    {
        ContainerRuntime parent = new();
        element.Name = "Picture";
        element.WidthUnits = DimensionUnitType.Absolute;
        element.HeightUnits = DimensionUnitType.Absolute;
        element.Width = 40;
        element.Height = 20;
        element.TextureWidthScale = 1;
        element.TextureHeightScale = 1;
        element.TextureAddress = address;
        element.SetProperty("Animate", animate);
        parent.AddChild(element);
        return (element, parent);
    }

    private static void SetSourceFile(GraphicalUiElement element, ContainerRuntime parent, bool setByState) =>
        SetVariable(element, parent, "SourceFile", ChainFile, setByState);

    private static void SetVariable(GraphicalUiElement element, ContainerRuntime parent, string variable, object value, bool setByState)
    {
        if (setByState)
        {
            StateSave state = new();
            state.Variables.Add(new VariableSave { Name = "Picture." + variable, Value = value, SetsValue = true });
            parent.ApplyState(state);
        }
        else
        {
            element.SetProperty(variable, value);
        }
    }

    private static int FrameIndexOf(GraphicalUiElement element) => element is SpriteRuntime sprite
        ? sprite.AnimationChainFrameIndex
        : ((NineSliceRuntime)element).AnimationChainFrameIndex;

    private static string Describe(GraphicalUiElement element) =>
        $"source {((ITextureCoordinate)element.RenderableComponent!).SourceRectangle} " +
        $"size {element.AbsoluteWidth}x{element.AbsoluteHeight} address {element.TextureAddress} " +
        $"texture values {element.TextureLeft},{element.TextureTop},{element.TextureWidth},{element.TextureHeight} " +
        $"frame {FrameIndexOf(element)}";

    private static void CacheChain(params AnimationFrame[] frames)
    {
        AnimationChain chain = new() { Name = "Walk" };
        chain.AddRange(frames);
        LoaderManager.Self.CacheTextures = true;
        LoaderManager.Self.AddDisposable(ChainFile, new AnimationChainList { chain }, LoaderManager.ExistingContentBehavior.Replace);
    }

    private static AnimationFrame NewFrame(FrameTexture texture, float left) => new()
    {
        Texture = texture,
        FrameLength = 0.1f,
        LeftCoordinate = left,
        RightCoordinate = left + 0.25f,
        TopCoordinate = 0.25f,
        BottomCoordinate = 0.5f,
    };

    private static FrameTexture NewTexture(int width, int height)
    {
#if SKIA_LINKED_TESTS
        return new FrameTexture(width, height);
#elif RAYLIB_LINKED_TESTS
        return new FrameTexture { Width = width, Height = height };
#else
        // A real texture needs a graphics device, which these tests do not have.
        FrameTexture texture = (FrameTexture)RuntimeHelpers.GetUninitializedObject(typeof(FrameTexture));
        typeof(FrameTexture).GetField("width", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(texture, width);
        typeof(FrameTexture).GetField("height", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(texture, height);
        return texture;
#endif
    }
}
