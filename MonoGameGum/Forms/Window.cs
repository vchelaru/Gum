using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RenderingLibrary.Graphics;
using RenderingLibrary;




#if FRB
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
using MonoGameGum.Input;
using FlatRedBall.Forms.Controls;
namespace FlatRedBall.Forms;
#endif

#if !FRB
using Gum.Forms.Controls;
namespace Gum.Forms;

#endif

/// <summary>
/// A resizable, movable FrameworkElement
/// </summary>
public class Window : Gum.Forms.Controls.FrameworkElement
{
    public const string WindowCategoryName = "WindowCategory";

    List<FrameworkElement> _children = new List<FrameworkElement>();

    public float TitleHeight
    {
        get => titleBar?.Height ?? 0;
        set
        {
            if(titleBar != null)
            {
                titleBar.Height = value;
            }
        }
    }

    ResizeMode _resizeMode = ResizeMode.CanResize;
    public ResizeMode ResizeMode
    {
        get => _resizeMode;
        set
        {
            if (value != _resizeMode)
            {
                _resizeMode = value;
                AssignCursorsOnBorders();
                ReportFormsPropertyChanged();
            }
            ResizeModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }


    GraphicalUiElement? innerPanel;

    InteractiveGue? titleBar;

    InteractiveGue? _borderTopLeft;
    InteractiveGue? _borderTop;
    InteractiveGue? _borderTopRight;
    InteractiveGue? _borderLeft;
    InteractiveGue? _borderRight;
    InteractiveGue? _borderBottomLeft;
    InteractiveGue? _borderBottom;
    InteractiveGue? _borderBottomRight;

    /// <summary>
    /// The container that holds the window's content, found by the name InnerPanelInstance.
    /// Every Window visual is expected to provide one.
    /// </summary>
    public GraphicalUiElement InnerPanel => innerPanel!;


    /// <summary>
    /// Returns a read-only list of the children FrameworkElements of this panel. 
    /// </summary>
    /// <remarks>
    /// This list is updated whenever the underlying Visual's Children change.
    /// This only contains FrameworkElements, so if a non-FrameworkElement Visual
    /// is added to this panel, it will not appear in this list.
    /// </remarks>
    public IReadOnlyList<FrameworkElement> Children
    {
        get => _children;
    }

    public event EventHandler? ResizeModeChanged;

    #region Initialize Methods

    public Window() : base()
    {
        InitializeInternal();
    }
    public Window(InteractiveGue visual) : base(visual)
    {
        InitializeInternal();
    }

    private void InitializeInternal()
    {
        if(Visual != null)
        {
            // this allows the window to consume cursor events:
            this.Visual.Click += (_,_) => { };
        }
        ResizeMode = ResizeMode.CanResize;
    }


    protected override void ReactToVisualChanged()
    {
        RefreshInternalVisualReferences();
        base.ReactToVisualChanged();
    }

    protected override void RefreshInternalVisualReferences() => RefreshNamedChildren();

    internal override void RefreshNamedChildren()
    {
        if (Visual != null)
        {
            GraphicalUiElement foundPanel = Visual.GetGraphicalUiElementByName("InnerPanelInstance")
                ?? throw new InvalidOperationException("Window Visual must contain a child named InnerPanelInstance");

            UnhookChildren();

            GraphicalUiElement? previousPanel = innerPanel;
            innerPanel = foundPanel;
            MoveContent(previousPanel, innerPanel);

            titleBar = Visual.GetGraphicalUiElementByName("TitleBarInstance") as InteractiveGue;

            _borderTopLeft = Visual.GetGraphicalUiElementByName("BorderTopLeftInstance") as InteractiveGue;

            _borderTop = Visual.GetGraphicalUiElementByName("BorderTopInstance") as InteractiveGue;

            _borderTopRight = Visual.GetGraphicalUiElementByName("BorderTopRightInstance") as InteractiveGue;

            _borderLeft = Visual.GetGraphicalUiElementByName("BorderLeftInstance") as InteractiveGue;

            _borderRight = Visual.GetGraphicalUiElementByName("BorderRightInstance") as InteractiveGue;

            _borderBottomLeft = Visual.GetGraphicalUiElementByName("BorderBottomLeftInstance") as InteractiveGue;

            _borderBottom = Visual.GetGraphicalUiElementByName("BorderBottomInstance") as InteractiveGue;

            _borderBottomRight = Visual.GetGraphicalUiElementByName("BorderBottomRightInstance") as InteractiveGue;

            foreach (InteractiveGue? dragSource in GetDragSources())
            {
                if (dragSource != null)
                {
                    dragSource.Push += HandleVisualPush;
                    dragSource.Dragging += HandleVisualDragging;
                }
            }

            AssignCursorsOnBorders();

            Visual.ExposeChildrenEvents = true;

            InnerPanel.Children.CollectionChanged += HandleInnerPanelChildrenChanged;
            RefreshChildren();
        }
    }

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();
        UnhookChildren();
        _children.Clear();
    }

    private void UnhookChildren()
    {
        foreach (InteractiveGue? dragSource in GetDragSources())
        {
            if (dragSource != null)
            {
                dragSource.Push -= HandleVisualPush;
                dragSource.Dragging -= HandleVisualDragging;
            }
        }

        if (innerPanel != null)
        {
            innerPanel.Children.CollectionChanged -= HandleInnerPanelChildrenChanged;
        }
    }

    private IEnumerable<InteractiveGue?> GetDragSources()
    {
        yield return titleBar;
        yield return _borderTopLeft;
        yield return _borderTop;
        yield return _borderTopRight;
        yield return _borderLeft;
        yield return _borderRight;
        yield return _borderBottomLeft;
        yield return _borderBottom;
        yield return _borderBottomRight;
    }

    private void HandleInnerPanelChildrenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RefreshChildren();
    }

    private void RefreshChildren()
    {
        // Keeps the internal list matching the inner panel's children.
        _children.Clear();
        foreach (var child in InnerPanel.Children)
        {
            if (child is InteractiveGue gue && gue.FormsControlAsObject is FrameworkElement frameworkElement)
            {
                _children.Add(frameworkElement);
            }
        }
    }

    private void AssignCursorsOnBorders()
    {
        if(ResizeMode == ResizeMode.CanResize)
        {
            TryAssignCursor(_borderTopLeft, Cursors.SizeNWSE);
            TryAssignCursor(_borderTop, Cursors.SizeNS);
            TryAssignCursor(_borderTopRight, Cursors.SizeNESW);
            TryAssignCursor(_borderLeft, Cursors.SizeWE);
            TryAssignCursor(_borderRight, Cursors.SizeWE);
            TryAssignCursor(_borderBottomLeft, Cursors.SizeNESW);
            TryAssignCursor(_borderBottom, Cursors.SizeNS);
            TryAssignCursor(_borderBottomRight, Cursors.SizeNWSE);
        }
        else
        {
            TryAssignCursor(_borderTopLeft, null);
            TryAssignCursor(_borderTop, null);
            TryAssignCursor(_borderTopRight, null);
            TryAssignCursor(_borderLeft, null);
            TryAssignCursor(_borderRight, null);
            TryAssignCursor(_borderBottomLeft, null);
            TryAssignCursor(_borderBottom, null);
            TryAssignCursor(_borderBottomRight, null);
        }

            void TryAssignCursor(InteractiveGue? interactiveGue, Cursors? cursor)
            {
                if (interactiveGue == null) return;

                var frameworkElement = interactiveGue.FormsControlAsObject as FrameworkElement;
                if (frameworkElement != null)
                {
                    frameworkElement.CustomCursor = cursor;
                }
            }
    }

    float? leftGrabbedInOffset;
    float? topGrabbedInOffset;
    float? rightGrabbedInOffset;
    float? bottomGrabbedInOffset;

    float? titleGrabbedInXOffset;
    float? titleGrabbedInYOffset;

    #endregion

    private void HandleVisualDragging(object? sender, EventArgs e)
    {
        VisualLayout before = VisualLayout.Of(Visual);
        ApplyDrag();
        RecordDrag(Visual, before);
    }

    private void ApplyDrag()
    {
        bool shouldConsiderMove = true;

        var cursorX = FrameworkElement.MainCursor.XRespectingGumZoomAndBounds();
        var cursorY = FrameworkElement.MainCursor.YRespectingGumZoomAndBounds();

        if(this.Visual.Parent != null)
        {
            // see if the cursor is over the parent, recursively
            shouldConsiderMove = IsOverParentRecursively(this.Visual.Parent,
                cursorX, cursorY);
        }

        ////////////////////////////Early Out/////////////////////////////
        if(!shouldConsiderMove)
        {
            return;
        }
        //////////////////////////End Early Out/////////////////////////////


        if (leftGrabbedInOffset != null)
        {
            var desiredLeft = cursorX - leftGrabbedInOffset.Value;
            var difference = desiredLeft - Visual.AbsoluteLeft;

            // Capture before any mutation so we can derive how mWidth maps to
            // absolute width for the current WidthUnits (e.g. Absolute is 1:1,
            // RelativeToChildren has a children-size offset). This lets the
            // MinWidth clamp below restore the absolute width to at least
            // MinWidth without overshooting for non-absolute units.
            var widthUnitBefore = Visual.Width;
            var absoluteWidthBefore = Visual.AbsoluteWidth;

            switch (Visual.XOrigin)
            {
                case global::RenderingLibrary.Graphics.HorizontalAlignment.Left:
                    {
                        var widthBefore = Visual.AbsoluteWidth;
                        Visual.Width -= difference;
                        var addedWidth = Visual.AbsoluteWidth - widthBefore;
                        Visual.X -= addedWidth;
                    }
                    break;
                case global::RenderingLibrary.Graphics.HorizontalAlignment.Center:
                    {
                        var widthBefore = Visual.AbsoluteWidth;
                        Visual.Width -= difference;
                        var addedWidth = Visual.AbsoluteWidth - widthBefore;
                        Visual.X -= addedWidth / 2f;
                    }
                    break;
                case global::RenderingLibrary.Graphics.HorizontalAlignment.Right:
                    Visual.Width -= difference;
                    break;
            }
            ClampMinWidth(widthUnitBefore, absoluteWidthBefore);
        }
        if (topGrabbedInOffset != null)
        {
            var desiredTop = cursorY - topGrabbedInOffset.Value;
            var difference = desiredTop - Visual.AbsoluteTop;

            var heightUnitBefore = Visual.Height;
            var absoluteHeightBefore = Visual.AbsoluteHeight;

            switch (Visual.YOrigin)
            {
                case global::RenderingLibrary.Graphics.VerticalAlignment.Top:
                    {
                        var heightBefore = Visual.AbsoluteHeight;
                        Visual.Height -= difference;
                        var addedHeight = Visual.AbsoluteHeight - heightBefore;
                        Visual.Y -= addedHeight;
                    }
                    break;
                case global::RenderingLibrary.Graphics.VerticalAlignment.Center:
                    {
                        var heightBefore = Visual.AbsoluteHeight;
                        Visual.Height -= difference;
                        var addedHeight = Visual.AbsoluteHeight - heightBefore;
                        Visual.Y -= addedHeight / 2f;
                    }
                    break;
                case global::RenderingLibrary.Graphics.VerticalAlignment.Bottom:
                    Visual.Height -= difference;
                    break;
            }
            ClampMinHeight(heightUnitBefore, absoluteHeightBefore);
        }
        if (rightGrabbedInOffset != null)
        {
            var desiredRight = cursorX + rightGrabbedInOffset.Value;

            var difference = desiredRight - Visual.AbsoluteRight;

            var widthUnitBefore = Visual.Width;
            var absoluteWidthBefore = Visual.AbsoluteWidth;

            switch (Visual.XOrigin)
            {
                case global::RenderingLibrary.Graphics.HorizontalAlignment.Left:
                    Visual.Width += difference;
                    break;
                case global::RenderingLibrary.Graphics.HorizontalAlignment.Center:
                    {
                        var widthBefore = Visual.AbsoluteWidth;
                        Visual.Width += difference;
                        var addedWidth = Visual.AbsoluteWidth - widthBefore;
                        Visual.X += addedWidth / 2f;
                    }

                    break;
                case global::RenderingLibrary.Graphics.HorizontalAlignment.Right:
                    {
                        var widthBefore = Visual.AbsoluteWidth;
                        Visual.Width += difference;
                        var addedWidth = Visual.AbsoluteWidth - widthBefore;
                        Visual.X += addedWidth;
                    }
                    break;
            }
            ClampMinWidth(widthUnitBefore, absoluteWidthBefore);
        }
        if (bottomGrabbedInOffset != null)
        {
            // todo - finish here
            var desiredBottom = cursorY + bottomGrabbedInOffset.Value;
            var difference = desiredBottom - Visual.AbsoluteBottom;

            var heightUnitBefore = Visual.Height;
            var absoluteHeightBefore = Visual.AbsoluteHeight;

            switch (Visual.YOrigin)
            {
                case global::RenderingLibrary.Graphics.VerticalAlignment.Top:
                    Visual.Height += difference;
                    break;
                case global::RenderingLibrary.Graphics.VerticalAlignment.Center:
                    {
                        var heightBefore = Visual.AbsoluteHeight;
                        Visual.Height += difference;
                        var addedHeight = Visual.AbsoluteHeight - heightBefore;
                        Visual.Y += addedHeight / 2f;

                    }
                    break;
                case global::RenderingLibrary.Graphics.VerticalAlignment.Bottom:
                    {
                        var heightBefore = Visual.AbsoluteHeight;
                        Visual.Height += difference;
                        var addedHeight = Visual.AbsoluteHeight - heightBefore;
                        Visual.Y += addedHeight;
                    }
                    break;
            }
            ClampMinHeight(heightUnitBefore, absoluteHeightBefore);
        }

        if (titleGrabbedInXOffset != null)
        {
            var desiredLeft = cursorX - titleGrabbedInXOffset.Value;
            var desiredTop = cursorY - (titleGrabbedInYOffset ?? 0);

            var differenceX = desiredLeft - Visual.AbsoluteLeft;
            var differenceY = desiredTop - Visual.AbsoluteTop;

            Visual.X += differenceX;
            Visual.Y += differenceY;
        }

    }

    /// <summary>
    /// Ensures Visual.AbsoluteWidth is at least Visual.MinWidth by adjusting Visual.Width
    /// by the deficit only. Using Math.Max(MinWidth, Visual.Width) directly is only correct
    /// for WidthUnits=Absolute; for RelativeToChildren the unit value is an offset added to
    /// children's size, so clamping it to MinWidth overshoots and inflates the absolute width,
    /// which then causes the window to shift on the next drag tick.
    /// </summary>
    private void ClampMinWidth(float widthUnitBefore, float absoluteWidthBefore)
    {
        if (Visual.EffectiveMinWidth == null)
        {
            return;
        }

        // For Absolute the offset is 0 and the relation is 1:1. For RelativeToChildren
        // the offset is the children's intrinsic width (absoluteBefore - unitBefore), and
        // changing the unit value shifts absolute by the same amount.
        var unitToAbsoluteOffset = absoluteWidthBefore - widthUnitBefore;
        var projectedAbsoluteWidth = unitToAbsoluteOffset + Visual.Width;
        if (projectedAbsoluteWidth < Visual.EffectiveMinWidth.Value)
        {
            Visual.Width += Visual.EffectiveMinWidth.Value - projectedAbsoluteWidth;
        }
    }

    /// <summary>
    /// Height counterpart of <see cref="ClampMinWidth"/>. See that method's remarks.
    /// </summary>
    private void ClampMinHeight(float heightUnitBefore, float absoluteHeightBefore)
    {
        if (Visual.EffectiveMinHeight == null)
        {
            return;
        }

        var unitToAbsoluteOffset = absoluteHeightBefore - heightUnitBefore;
        var projectedAbsoluteHeight = unitToAbsoluteOffset + Visual.Height;
        if (projectedAbsoluteHeight < Visual.EffectiveMinHeight.Value)
        {
            Visual.Height += Visual.EffectiveMinHeight.Value - projectedAbsoluteHeight;
        }
    }

    private bool IsOverParentRecursively(IRenderableIpso item, float cursorX, float cursorY)
    {
        var isOver = false;
        var interactiveGue = item as InteractiveGue;
        if(interactiveGue?.RaiseChildrenEventsOutsideOfBounds == true)
        {
            isOver = true;
        }

        if(!isOver)
        {
            // bounds matter, so let's see if the cursor is inside:
            var left = item.GetAbsoluteLeft();
            var right = item.GetAbsoluteRight();
            var top = item.GetAbsoluteTop();
            var bottom = item.GetAbsoluteBottom();

            isOver = left <= cursorX && right >= cursorX &&
                top <= cursorY && bottom >= cursorY;
        }

        if(isOver)
        {
            var asGue = interactiveGue ?? item as GraphicalUiElement;

            var parent = asGue?.Parent;

            if(parent != null)
            {
                isOver = IsOverParentRecursively(parent, cursorX, cursorY);
            }
        }

        return isOver;
    }
#if FRB
    private void HandleVisualPush(IWindow window)
#else
    private void HandleVisualPush(object? sender, EventArgs e)
#endif
    {
        leftGrabbedInOffset = null;
        topGrabbedInOffset = null;
        rightGrabbedInOffset = null;
        bottomGrabbedInOffset = null;

        titleGrabbedInXOffset = null;
        titleGrabbedInYOffset = null;

        var cursorX = FrameworkElement.MainCursor.XRespectingGumZoomAndBounds();
        var cursorY = FrameworkElement.MainCursor.YRespectingGumZoomAndBounds();

        // If the cursor is within the resize border, we can resize:
        if (ResizeMode == ResizeMode.CanResize)
        {
            // first check the edges:
            var relativeToLeftIn = cursorX - Visual.AbsoluteLeft;
            var relativeToTopIn = cursorY - Visual.AbsoluteTop;
            var relativeToRightIn = Visual.AbsoluteRight - cursorX;
            var relativeToBottomIn = Visual.AbsoluteBottom - cursorY;

            if (sender == _borderTopLeft || sender == _borderLeft || sender == _borderBottomLeft)
            {
                leftGrabbedInOffset = relativeToLeftIn;
            }
            else if (sender == _borderTopRight || sender == _borderRight || sender == _borderBottomRight)
            {
                rightGrabbedInOffset = relativeToRightIn;
            }

            if (sender == _borderTopLeft || sender == _borderTop || sender == _borderTopRight)
            {
                topGrabbedInOffset = relativeToTopIn;
            }
            else if (sender == _borderBottomLeft || sender == _borderBottom || sender == _borderBottomRight)
            {
                bottomGrabbedInOffset = relativeToBottomIn;
            }
        }


        var grabbedBorder = leftGrabbedInOffset.HasValue || topGrabbedInOffset.HasValue ||
            rightGrabbedInOffset.HasValue || bottomGrabbedInOffset.HasValue;

        if (!grabbedBorder)
        {
            if (sender == titleBar)
            {
                // If the cursor is within the title, we can move:
                titleGrabbedInXOffset = cursorX - Visual.AbsoluteLeft;
                titleGrabbedInYOffset = cursorY - Visual.AbsoluteTop;
            }
        }

    }

    public override void AddChild(FrameworkElement child)
    {
        this.InnerPanel.AddChild(child.Visual);
    }

    public override void RemoveChild(FrameworkElement child) =>
        this.InnerPanel.Children.Remove(child.Visual);

    public override void AddChild(GraphicalUiElement child) =>
        this.InnerPanel.AddChild(child);

    public override void RemoveChild(GraphicalUiElement child) =>
        this.InnerPanel.Children.Remove(child);
}
