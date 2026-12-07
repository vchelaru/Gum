using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// RollOnIncludingChildren and RollOffIncludingChildren (#8937) fire when the cursor crosses the border of an
/// element's subtree, like DOM mouseenter/mouseleave: leaves innermost first, enters outermost first.
/// </summary>
public class RollOnRollOffIncludingChildrenTests : BaseTestClass
{
    #region Helpers

    private readonly List<string> _log = new();
    private readonly Mock<IInputReceiverKeyboard> _keyboard = new();
    private readonly List<GraphicalUiElement> _roots = new();
    private readonly Mock<ICursor> _cursor = new();

    public RollOnRollOffIncludingChildrenTests()
    {
        _cursor.SetupProperty(c => c.VisualOver);
        _cursor.SetupProperty(c => c.WindowPushed);
        _cursor.SetupProperty(c => c.VisualRightPushed);
        _cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
    }

    // Tracks RollOn/RollOff too so tests can check how the two event pairs interleave.
    private InteractiveGue CreateBox(string name, float x, float y, float size, GraphicalUiElement? parent = null, bool hasEvents = true)
    {
        InteractiveGue box = new(new InvisibleRenderable());
        box.WidthUnits = DimensionUnitType.Absolute;
        box.HeightUnits = DimensionUnitType.Absolute;
        box.X = x;
        box.Y = y;
        box.Width = size;
        box.Height = size;
        box.HasEvents = hasEvents;
        box.Name = name;
        if (parent == null)
        {
            _roots.Add(box);
        }
        else
        {
            parent.AddChild(box);
        }
        box.RollOn += (_, _) => _log.Add("RollOn " + name);
        box.RollOff += (_, _) => _log.Add("RollOff " + name);
        box.RollOnIncludingChildren += (_, _) => _log.Add("RollOnIncludingChildren " + name);
        box.RollOffIncludingChildren += (_, _) => _log.Add("RollOffIncludingChildren " + name);
        return box;
    }

    private List<string> Frame(float x, float y)
    {
        _cursor.Setup(c => c.X).Returns((int)x);
        _cursor.Setup(c => c.Y).Returns((int)y);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
        _log.Clear();
        GueInteractiveExtensionMethods.DoUiActivityRecursively(_roots, _cursor.Object, _keyboard.Object, 0);
        return new List<string>(_log);
    }

    // Outer (0..100) holds Middle (10..60), which holds Inner (10..30 inside Middle, so 20..40 on screen).
    // Sibling (70..90) is a second child of Outer.
    private void CreateNestedTree()
    {
        InteractiveGue outer = CreateBox("Outer", 0, 0, 100);
        InteractiveGue middle = CreateBox("Middle", 10, 10, 50, outer);
        CreateBox("Inner", 10, 10, 20, middle);
        CreateBox("Sibling", 70, 70, 20, outer);
    }

    #endregion

    [Fact]
    public void Walk_ShouldRaiseRollOnIncludingChildrenOutermostFirst_WhenCursorEntersNestedChildFromOutside()
    {
        CreateNestedTree();
        Frame(200, 200).ShouldBeEmpty();

        Frame(25, 25).ShouldBe(new[]
        {
            "RollOn Inner",
            "RollOnIncludingChildren Outer",
            "RollOnIncludingChildren Middle",
            "RollOnIncludingChildren Inner",
        });
    }

    [Fact]
    public void Walk_ShouldRaiseRollOffIncludingChildrenInnermostFirst_WhenCursorLeavesOutermostFromNestedChild()
    {
        CreateNestedTree();
        Frame(25, 25);

        Frame(200, 200).ShouldBe(new[]
        {
            "RollOff Inner",
            "RollOffIncludingChildren Inner",
            "RollOffIncludingChildren Middle",
            "RollOffIncludingChildren Outer",
        });
    }

    [Fact]
    public void Walk_ShouldNotRaiseIncludingChildrenOnSharedParent_WhenCursorMovesBetweenSiblings()
    {
        CreateNestedTree();
        Frame(25, 25);

        Frame(80, 80).ShouldBe(new[]
        {
            "RollOff Inner",
            "RollOffIncludingChildren Inner",
            "RollOffIncludingChildren Middle",
            "RollOn Sibling",
            "RollOnIncludingChildren Sibling",
        });
    }

    [Fact]
    public void Walk_ShouldRaiseRollOffIncludingChildrenOnlyOnChild_WhenCursorMovesFromChildToParent()
    {
        CreateNestedTree();
        Frame(25, 25);

        Frame(15, 15).ShouldBe(new[]
        {
            "RollOff Inner",
            "RollOffIncludingChildren Inner",
            "RollOn Middle",
        });
    }

    [Fact]
    public void Walk_ShouldRaiseRollOnIncludingChildrenOnlyOnChild_WhenCursorMovesFromParentToChild()
    {
        CreateNestedTree();
        Frame(15, 15);

        Frame(25, 25).ShouldBe(new[]
        {
            "RollOff Middle",
            "RollOn Inner",
            "RollOnIncludingChildren Inner",
        });
    }

    [Fact]
    public void Walk_ShouldRaiseNothing_WhenCursorStaysInsideTheSameElement()
    {
        CreateNestedTree();
        Frame(25, 25);

        Frame(26, 26).ShouldBeEmpty();
    }

    [Fact]
    public void Walk_ShouldPassCursorInArgs_ForBothIncludingChildrenEvents()
    {
        InteractiveGue box = CreateBox("Box", 0, 0, 10);
        object? onDevice = null;
        object? offDevice = null;
        box.RollOnIncludingChildren += (_, args) => onDevice = ((InputEventArgs)args).InputDevice;
        box.RollOffIncludingChildren += (_, args) => offDevice = ((InputEventArgs)args).InputDevice;

        Frame(5, 5);
        Frame(50, 50);

        onDevice.ShouldBe(_cursor.Object);
        offDevice.ShouldBe(_cursor.Object);
    }

    [Fact]
    public void Walk_ShouldSkipAncestorWithHasEventsFalse_LikeRollOn()
    {
        InteractiveGue outer = CreateBox("Outer", 0, 0, 100, hasEvents: false);
        CreateBox("Inner", 10, 10, 20, outer);

        Frame(15, 15).ShouldBe(new[] { "RollOn Inner", "RollOnIncludingChildren Inner" });
        Frame(200, 200).ShouldBe(new[] { "RollOff Inner", "RollOffIncludingChildren Inner" });
    }

    [Fact]
    public void Walk_ShouldRaiseOnDisabledAncestor_LikeRollOn()
    {
        InteractiveGue outer = CreateBox("Outer", 0, 0, 100);
        CreateBox("Inner", 10, 10, 20, outer);
        outer.IsEnabled = false;

        // A disabled element still takes VisualOver and receives RollOn today, so it receives these too.
        Frame(50, 50).ShouldBe(new[] { "RollOn Outer", "RollOnIncludingChildren Outer" });
        Frame(15, 15).ShouldBe(new[] { "RollOff Outer", "RollOn Inner", "RollOnIncludingChildren Inner" });
    }

    [Fact]
    public void Walk_ShouldRaiseLeaveOnlyOnRemovedChild_WhenElementUnderCursorIsRemovedFromItsParent()
    {
        CreateNestedTree();
        Frame(25, 25);
        InteractiveGue inner = (InteractiveGue)_roots[0].Children[0].Children[0];

        inner.Parent = null;

        Frame(25, 25).ShouldBe(new[]
        {
            "RollOff Inner",
            "RollOffIncludingChildren Inner",
            "RollOn Middle",
        });
    }

    [Fact]
    public void Walk_ShouldRaiseLeaveOnWholeChain_WhenRootUnderCursorIsRemoved()
    {
        CreateNestedTree();
        Frame(25, 25);

        _roots.Clear();

        Frame(25, 25).ShouldBe(new[]
        {
            "RollOff Inner",
            "RollOffIncludingChildren Inner",
            "RollOffIncludingChildren Middle",
            "RollOffIncludingChildren Outer",
        });
    }

    [Fact]
    public void Walk_ShouldLeaveOldParentAndEnterNewParent_WhenElementUnderCursorIsReparentedToSibling()
    {
        CreateNestedTree();
        Frame(25, 25);
        GraphicalUiElement outer = _roots[0];
        InteractiveGue inner = (InteractiveGue)outer.Children[0].Children[0];
        GraphicalUiElement sibling = outer.Children[1];

        inner.Parent = sibling;

        // Inner now sits at 80..100 on screen, and the cursor follows it so Inner stays under the cursor.
        Frame(85, 85).ShouldBe(new[]
        {
            "RollOffIncludingChildren Middle",
            "RollOnIncludingChildren Sibling",
        });
        Frame(200, 200).ShouldBe(new[]
        {
            "RollOff Inner",
            "RollOffIncludingChildren Inner",
            "RollOffIncludingChildren Sibling",
            "RollOffIncludingChildren Outer",
        });
    }

    [Fact]
    public void Walk_ShouldRaiseRollOffIncludingChildrenOnWholeChain_WhenAncestorBecomesInvisible()
    {
        CreateNestedTree();
        Frame(25, 25);
        _roots[0].Visible = false;

        Frame(25, 25).ShouldBe(new[]
        {
            "RollOff Inner",
            "RollOffIncludingChildren Inner",
            "RollOffIncludingChildren Middle",
            "RollOffIncludingChildren Outer",
        });
    }
}
