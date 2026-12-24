using Gum.Wireframe;
using RenderingLibrary.Graphics;

#if FRB
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#endif

#if !FRB
namespace Gum.Forms.Controls;
#endif



public class StackPanel : Panel
{
    #region Fields/Properties

    Orientation orientation = Orientation.Vertical;
    public Orientation Orientation
    {
        get { return orientation; }
        set
        {
            if(value != orientation)
            {
                orientation = value;
                UpdateToOrientation();
                ReportFormsPropertyChanged();
            }
        }
    }

    public float Spacing
    {
        get => Visual.StackSpacing;
        set
        {
            float previous = Visual.StackSpacing;
            Visual.StackSpacing = value;
            if (previous != value)
            {
                ReportFormsPropertyChanged();
            }
        }
    }

    #endregion

    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        
        UpdateToOrientation();
    }

    public StackPanel() :  base()
        //base(new global::Gum.Wireframe.GraphicalUiElement(new InvisibleRenderable(), null))
    {
    }

    public StackPanel(InteractiveGue visual) : base(visual) 
    {
    }


    private bool _isStackedByOrientation;

    internal override void KeepOwnPartValues()
    {
        base.KeepOwnPartValues();
        _isStackedByOrientation = Visual.ChildrenLayout == LayoutOfOrientation;
    }

    internal override void PutBackOwnPartValues()
    {
        base.PutBackOwnPartValues();
        // A layout the project gave the panel itself stays.
        if (_isStackedByOrientation)
        {
            UpdateToOrientation();
        }
    }

    private global::Gum.Managers.ChildrenLayout LayoutOfOrientation => Orientation == Orientation.Horizontal
        ? global::Gum.Managers.ChildrenLayout.LeftToRightStack
        : global::Gum.Managers.ChildrenLayout.TopToBottomStack;

    private void UpdateToOrientation()
    {
        if(Visual != null)
        {
            Visual.ChildrenLayout = LayoutOfOrientation;
        }
    }
}
