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


    private ValueOverProject<global::Gum.Managers.ChildrenLayout> _layoutByOrientation;

    private protected override void KeepOwnPartValues()
    {
        base.KeepOwnPartValues();
        _layoutByOrientation.Keep(Visual.ChildrenLayout);
    }

    private protected override void PutBackOwnPartValues()
    {
        base.PutBackOwnPartValues();
        if (_layoutByOrientation.IsPutBackOver(Visual.ChildrenLayout))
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
            _layoutByOrientation.Written(Visual.ChildrenLayout, LayoutOfOrientation, Visual, nameof(Visual.ChildrenLayout));
            Visual.ChildrenLayout = LayoutOfOrientation;
        }
    }
}
