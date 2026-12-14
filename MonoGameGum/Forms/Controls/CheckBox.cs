using Gum.Wireframe;
using System;

#if FRB
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#endif


#if !FRB
namespace Gum.Forms.Controls;

#endif

public class CheckBox : ToggleButton
{
    #region Initialize Methods

    public CheckBox() : base() { }

    public CheckBox(InteractiveGue visual) : base(visual) { }

    #endregion

    #region UpdateTo Methods

    private protected override string StateCategoryName => "CheckBoxCategory";

    private protected override string StatePropertyName => "CheckBoxCategoryState";

    private protected override bool HasIndeterminateStates => true;

    #endregion
}
