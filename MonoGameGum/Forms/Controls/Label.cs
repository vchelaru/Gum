using Gum.Wireframe;
using System;

#if FRB
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#endif


#if !FRB
namespace Gum.Forms.Controls;
#endif

public class Label :
#if FRB
    FrameworkElement
#else
    Gum.Forms.Controls.FrameworkElement
#endif
{
    protected GraphicalUiElement? textComponent;
    protected global::RenderingLibrary.Graphics.IText? coreTextObject;

    /// <summary>
    /// The visual that displays the text: the Visual itself if it is a text object, otherwise its child
    /// named TextInstance. Null if the Visual has neither.
    /// </summary>
    public GraphicalUiElement? TextComponent => textComponent;

    /// <summary>
    /// Gets or sets the label text. Setting this property applies localization
    /// if a <see cref="Gum.Localization.LocalizationService"/> is registered.
    /// To bypass localization, use <see cref="SetTextNoTranslate"/>.
    /// </summary>
    public string? Text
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
            _codeText.Record(value, translate: true);
#if FULL_DIAGNOSTICS
            ReportMissingTextInstance();
#endif
            string? before = Text;
            // go through the component instead of the core text object to apply localization and force a layout refresh
            textComponent?.SetProperty("Text", value);

            if (value != before || Text != before)
            {
                PushValueToViewModel();
            }
        }
    }

    /// <summary>
    /// Sets the label text without applying localization/translation.
    /// </summary>
    /// <remarks>
    /// This is a method rather than a property because the "no translate" state is not preserved on
    /// the underlying text renderable — only the final string is stored.
    /// Use this for text that should not be localized.
    /// </remarks>
    public void SetTextNoTranslate(string? value)
    {
        _codeText.Record(value, translate: false);
        string? before = Text;
        textComponent?.SetProperty("TextNoTranslate", value);

        if (value != before || Text != before)
        {
            PushValueToViewModel();
        }
    }

    public Label() : base() { }

    public Label(InteractiveGue visual) : base(visual) { }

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

    internal override void RefreshNamedChildren()
    {
        GraphicalUiElement? found;
        if (base.Visual?.Name == "TextInstance")
        {
            found = base.Visual;
        }
        else if(base.Visual?.RenderableComponent is global::RenderingLibrary.Graphics.IText)
        {
            found = base.Visual;
        }
        else
        {
            found = base.Visual?.GetGraphicalUiElementByName("TextInstance");
        }
        _codeText.MoveTo(ref textComponent, found);

#if FULL_DIAGNOSTICS
        // If we do this, we prevent Label controls from instantiating and later setting their visuals...
        //ReportMissingTextInstance();
#endif

        coreTextObject = textComponent?.RenderableComponent as global::RenderingLibrary.Graphics.IText;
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

#if FULL_DIAGNOSTICS
    private void ReportMissingTextInstance()
    {
        if(Visual == null)
        {
            throw new Exception("Cannot set the Text on this label because it doesn't have a Visual assigned"); 
        }
        if (textComponent == null)
        {
            throw new Exception(
                $"This label was created with a Gum component ({Visual?.ElementSave}) " +
                "that does not have an instance called 'TextInstance'. A 'TextInstance' instance must be added to modify the button's Text property.");
        }
    }
#endif
}
