using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// The <see cref="ClipMode.Bounds"/> clip (#8797) in both orderers, and the scissor behavior it sits next to.
/// The tree is a 100x100 clip holding a panel taller than the clip, whose rows are inside, crossing the
/// bottom edge, and far below.
/// </summary>
public class BoundsClipModeOrdererTests : BaseTestClass
{
    public static TheoryData<string> Orderers => new() { "hierarchical", "grouped" };

    private sealed class FakeRenderable : IRenderableIpso, IClipModeSource
    {
        public FakeRenderable(string name, Rectangle bounds)
        {
            Name = name;
            Bounds = bounds;
            Visible = true;
            Children = new ObservableCollection<IRenderableIpso>();
        }

        public Rectangle Bounds { get; }
        public ClipMode ClipMode { get; set; }
        public string? Name { get; set; }
        public bool Visible { get; set; }
        public bool ClipsChildren { get; set; }
        public bool IsRenderTarget => false;
        public ObservableCollection<IRenderableIpso> Children { get; }
        public IRenderableIpso? Parent { get; set; }
        IVisible? IVisible.Parent => Parent;
        public bool AbsoluteVisible => Visible;
        public void SetParentDirect(IRenderableIpso? newParent) => Parent = newParent;
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float Rotation { get; set; }
        public bool FlipHorizontal { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
        public object? Tag { get; set; }
        public int Alpha => 255;
        public ColorOperation ColorOperation => ColorOperation.Modulate;
        public Gum.BlendState BlendState => Gum.BlendState.NonPremultiplied;
        public bool Wrap => false;
        public string BatchKey => string.Empty;
        public void Render(ISystemManagers managers) { }
        public void PreRender() { }
        public void StartBatch(ISystemManagers managers) { }
        public void EndBatch(ISystemManagers managers) { }

        public FakeRenderable Add(string name, Rectangle bounds)
        {
            FakeRenderable child = new FakeRenderable(name, bounds);
            child.SetParentDirect(this);
            Children.Add(child);
            return child;
        }
    }

    private static FakeRenderable BuildList(ClipMode mode)
    {
        FakeRenderable list = new FakeRenderable("list", new Rectangle(0, 0, 100, 100));
        list.ClipsChildren = true;
        list.ClipMode = mode;
        FakeRenderable panel = list.Add("panel", new Rectangle(0, -30, 100, 300));
        panel.Add("inside", new Rectangle(0, 10, 100, 20));
        FakeRenderable crossing = panel.Add("crossing", new Rectangle(0, 90, 100, 20));
        crossing.Add("crossingChildInside", new Rectangle(0, 92, 50, 5));
        panel.Add("below", new Rectangle(0, 200, 100, 20));
        return list;
    }

    private static List<string> Build(string orderer, params IRenderableIpso[] roots)
    {
        Rectangle GetScissorRectangle(IRenderableIpso r) => ((FakeRenderable)r).Bounds;
        List<DrawCommand> commands = new List<DrawCommand>();
        IRenderableOrderer instance = orderer == "grouped" ? BatchKeyGroupedOrderer.Instance : HierarchicalOrderer.Instance;
        instance.BuildDrawList(new List<IRenderableIpso>(roots), commands, new ClipBoundsSource(GetScissorRectangle));
        List<string> result = new List<string>();
        foreach (DrawCommand command in commands)
        {
            result.Add(command.Kind + ":" + ((FakeRenderable)command.Target).Name);
        }
        return result;
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ScissorMode_DrawsCrossingChildInsideClipAndCullsOnlyFarChild(string orderer)
    {
        Build(orderer, BuildList(ClipMode.Scissor)).ShouldBe(new[]
        {
            "BeginClip:list",
            "DrawRenderable:list",
            "DrawRenderable:panel",
            "DrawRenderable:inside",
            "DrawRenderable:crossing",
            "DrawRenderable:crossingChildInside",
            "EndClip:list",
        });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_BoundsMode_EmitsNoClipAndSkipsCrossingSubtreeAndLargerThanClipSelf(string orderer)
    {
        // The panel is taller than the clip: it is not drawn, but its rows are tested one by one.
        // The crossing row is skipped with its child, even though that child alone is inside.
        Build(orderer, BuildList(ClipMode.Bounds)).ShouldBe(new[]
        {
            "DrawRenderable:list",
            "DrawRenderable:inside",
        });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_BoundsMode_ScissorClipperInsideKeepsItsOwnClip(string orderer)
    {
        FakeRenderable list = new FakeRenderable("list", new Rectangle(0, 0, 100, 100));
        list.ClipsChildren = true;
        list.ClipMode = ClipMode.Bounds;
        FakeRenderable inner = list.Add("inner", new Rectangle(10, 10, 50, 50));
        inner.ClipsChildren = true;
        // Crosses the inner scissor's edge: the scissor cuts it instead of the bounds rule hiding it.
        inner.Add("innerCrossing", new Rectangle(40, 40, 30, 30));

        Build(orderer, list).ShouldBe(new[]
        {
            "DrawRenderable:list",
            "BeginClip:inner",
            "DrawRenderable:inner",
            "DrawRenderable:innerCrossing",
            "EndClip:inner",
        });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_BoundsMode_ScissorClipperLargerThanBoundsClip_BeginClipCarriesBoundsRect(string orderer)
    {
        // A scissor clipper larger than the Bounds clip is walked for its children; its scissor must
        // still stay inside the Bounds container, which sets no scissor of its own.
        FakeRenderable list = new FakeRenderable("list", new Rectangle(0, 0, 100, 100));
        list.ClipsChildren = true;
        list.ClipMode = ClipMode.Bounds;
        FakeRenderable scroller = list.Add("scroller", new Rectangle(0, -30, 100, 300));
        scroller.ClipsChildren = true;
        scroller.Add("row", new Rectangle(0, 90, 100, 20));

        List<DrawCommand> commands = new List<DrawCommand>();
        IRenderableOrderer instance = orderer == "grouped" ? BatchKeyGroupedOrderer.Instance : HierarchicalOrderer.Instance;
        instance.BuildDrawList(new List<IRenderableIpso> { list }, commands,
            new ClipBoundsSource(r => ((FakeRenderable)r).Bounds));

        DrawCommand beginClip = commands.Find(c => c.Kind == DrawCommandKind.BeginClip);
        ((FakeRenderable)beginClip.Target).Name.ShouldBe("scroller");
        beginClip.EnclosingBoundsClip.ShouldBe(new Rectangle(0, 0, 100, 100));
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_RenderableWithoutClipModeSource_ClipsWithScissor(string orderer)
    {
        // ClipMode defaults to Scissor, so the default tree matches the scissor expectation.
        Build(orderer, BuildList(default)).ShouldBe(Build(orderer, BuildList(ClipMode.Scissor)));
    }

    [Fact]
    public void GetBoundsClipResult_ShouldBeDraw_WhenEdgesTouchClipEdges()
    {
        CameraScissorExtensions.GetBoundsClipResult(new Rectangle(0, 0, 100, 100), new Rectangle(0, 0, 100, 100))
            .ShouldBe(BoundsClipResult.Draw);
    }

    [Fact]
    public void GetBoundsClipResult_ShouldBeSkip_WhenCrossingEdgeAndFits()
    {
        CameraScissorExtensions.GetBoundsClipResult(new Rectangle(0, 99, 100, 2), new Rectangle(0, 0, 100, 100))
            .ShouldBe(BoundsClipResult.Skip);
    }

    [Fact]
    public void GetBoundsClipResult_ShouldBeWalkChildrenOnly_WhenTallerThanClip()
    {
        CameraScissorExtensions.GetBoundsClipResult(new Rectangle(0, -10, 100, 101), new Rectangle(0, 0, 100, 100))
            .ShouldBe(BoundsClipResult.WalkChildrenOnly);
    }

    [Fact]
    public void GetBoundsClipResult_ShouldBeWalkChildrenOnly_WhenWiderThanClip()
    {
        CameraScissorExtensions.GetBoundsClipResult(new Rectangle(-1, 0, 101, 10), new Rectangle(0, 0, 100, 100))
            .ShouldBe(BoundsClipResult.WalkChildrenOnly);
    }
}
