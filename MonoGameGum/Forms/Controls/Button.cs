using Gum.Wireframe;
using System;

#if FRB
using FlatRedBall.Forms.Controls.Primitives;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#endif


#if !FRB
using Gum.Forms.Controls.Primitives;
namespace Gum.Forms.Controls;
#endif

public class Button : ButtonBase
{
    /// <summary>
    /// The name of the Category containing visual states for the Button object.
    /// </summary>
    public const string ButtonCategoryName = "ButtonCategory";

    #region Fields/Properties

    GraphicalUiElement? textComponent;

    /// <summary>
    /// Set on the thumb of a Slider or ScrollBar. A drag handle keeps its Pushed state until the
    /// primary button is released, even if the cursor is dragged off it.
    /// </summary>
    internal bool IsDragHandle { get; set; }

    internal override bool KeepsPushedStateWhenCursorLeaves => IsDragHandle;

    /// <summary>
    /// Text displayed by the button. This property requires that the TextInstance instance be present in the Gum component.
    /// If the TextInstance instance is not present, an exception will be thrown in DEBUG mode.
    /// Setting this property applies localization if a <see cref="Gum.Localization.LocalizationService"/> is registered.
    /// To bypass localization, use <see cref="SetTextNoTranslate"/>.
    /// </summary>
    public virtual string? Text
    {
        get
        {
#if FULL_DIAGNOSTICS
            ReportMissingTextInstance();
#endif
            return _codeText.Read(textComponent);
        }
        set
        {
#if FULL_DIAGNOSTICS
            ReportMissingTextInstance();
#endif
            _codeText.Record(value, translate: true);
            // go through the component instead of the core text object to force a layout refresh if necessary
            textComponent?.SetProperty("Text", value);
        }
    }

    /// <summary>
    /// Sets the button text without applying localization/translation.
    /// </summary>
    /// <remarks>
    /// This is a method rather than a property because the "no translate" state is not preserved on
    /// the underlying text renderable — only the final string is stored.
    /// Use this for text that should not be localized.
    /// </remarks>
    public void SetTextNoTranslate(string? value)
    {
        _codeText.Record(value, translate: false);
        textComponent?.SetProperty("TextNoTranslate", value);
    }


    #endregion

    #region Initialize Methods

    public Button() : base() { }

    public Button(InteractiveGue visual) : base(visual) { }

    protected override void ReactToVisualChanged()
    {
        RefreshInternalVisualReferences();
        base.ReactToVisualChanged();
    }

    protected override void RefreshInternalVisualReferences()
    {
        // The new visual's text is authoritative; text set on the previous visual does not carry over.
        _codeText.Clear();
        RefreshNamedChildren();
    }

    // The text component is optional.
    internal override void RefreshNamedChildren() =>
        _codeText.MoveTo(ref textComponent, base.Visual.GetGraphicalUiElementByName("TextInstance"));


    #endregion

    #region UpdateTo Methods

    public override void UpdateState()
    {
        var state = base.GetDesiredState();

        ApplyInteractionState(ButtonCategoryName, ButtonCategoryName + "State", state);
    }

    // Manual restore rather than RegisterRuntimeProperty because
    // ReactToVisualChanged can fire multiple times (visual reassignment),
    // which would accumulate duplicate registrations. Only text assigned through
    // the property is restored; text the Visual authored is re-applied from the
    // Visual's state instead.
    private CodeAssignedText _codeText;

    private protected override LocalizedTextProperty? GetLocalizedTextProperty(string propertyName) =>
        propertyName == nameof(Text) ? new LocalizedTextProperty(_codeText, textComponent, SetTextNoTranslate) : null;

    /// <inheritdoc/>
    public override void ApplyRuntimeProperties()
    {
        _codeText.Restore(textComponent);
        base.ApplyRuntimeProperties();
    }

    #endregion

    #region Utilities

#if FULL_DIAGNOSTICS
    private void ReportMissingTextInstance()
    {
        if (textComponent == null)
        {
            throw new Exception(
                $"This button was created with a Gum component ({Visual?.ElementSave}) " +
                "that does not have an instance called 'TextInstance'. " +
                "A 'TextInstance' instance must be added to modify the button's Text property.");
        }
    }
#endif

    #endregion
}

/// <summary>
/// The draggable thumb of a <see cref="Slider"/> or <see cref="ScrollBar"/>. It behaves exactly like a
/// <see cref="Button"/> and looks like one by default: until a template is registered for
/// <c>typeof(Thumb)</c> in <see cref="FrameworkElement.DefaultFormsTemplates"/>, a thumb uses the
/// Button template. Registering one restyles thumbs without restyling every button.
/// </summary>
public class Thumb : Button
{
    public Thumb() : base() { }

    public Thumb(InteractiveGue visual) : base(visual) { }
}

/// <summary>
/// The up or down arrow button of a <see cref="ScrollBar"/>. It behaves exactly like a
/// <see cref="Button"/> and looks like one by default: until a template is registered for
/// <c>typeof(ScrollBarButton)</c> in <see cref="FrameworkElement.DefaultFormsTemplates"/>, an arrow uses
/// the Button template. Registering one restyles the arrows without restyling every button.
/// </summary>
public class ScrollBarButton : Button
{
    public ScrollBarButton() : base() { }

    public ScrollBarButton(InteractiveGue visual) : base(visual) { }
}

/// <summary>
/// The thumb of a <see cref="Slider"/>. Until a template is registered for <c>typeof(SliderThumb)</c>,
/// it uses the <see cref="Thumb"/> template, then the <see cref="Button"/> template.
/// </summary>
public class SliderThumb : Thumb
{
    public SliderThumb() : base() { }

    public SliderThumb(InteractiveGue visual) : base(visual) { }
}

/// <summary>
/// The thumb of a <see cref="ScrollBar"/>. Until a template is registered for <c>typeof(ScrollBarThumb)</c>,
/// it uses the <see cref="Thumb"/> template, then the <see cref="Button"/> template.
/// </summary>
public class ScrollBarThumb : Thumb
{
    public ScrollBarThumb() : base() { }

    public ScrollBarThumb(InteractiveGue visual) : base(visual) { }
}
