//Code for Controls/ButtonStandardIcon (Container)
using CodeGenProject.Components.Elements;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGenProject.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/ButtonStandardIcon")]
partial class ButtonStandardIcon : global::Gum.Forms.Controls.Button
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        var template = new global::Gum.Forms.VisualTemplate((vm, createForms) =>
        {
            var visual = new global::Gum.GueDeriving.ContainerRuntime();
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/ButtonStandardIcon");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new ButtonStandardIcon(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(ButtonStandardIcon)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/ButtonStandardIcon", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum ButtonCategory
    {
        Enabled,
        Disabled,
        Highlighted,
        Pushed,
        HighlightedFocused,
        Focused,
        DisabledFocused,
    }

    public ButtonCategory? ButtonCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("ButtonCategory"))
            {
                case @"Enabled": return ButtonCategory.Enabled;
                case @"Disabled": return ButtonCategory.Disabled;
                case @"Highlighted": return ButtonCategory.Highlighted;
                case @"Pushed": return ButtonCategory.Pushed;
                case @"HighlightedFocused": return ButtonCategory.HighlightedFocused;
                case @"Focused": return ButtonCategory.Focused;
                case @"DisabledFocused": return ButtonCategory.DisabledFocused;
                default: return null;
            }
        }
        set
        {
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case ButtonCategory.Enabled: stateName = @"Enabled"; break;
                    case ButtonCategory.Disabled: stateName = @"Disabled"; break;
                    case ButtonCategory.Highlighted: stateName = @"Highlighted"; break;
                    case ButtonCategory.Pushed: stateName = @"Pushed"; break;
                    case ButtonCategory.HighlightedFocused: stateName = @"HighlightedFocused"; break;
                    case ButtonCategory.Focused: stateName = @"Focused"; break;
                    case ButtonCategory.DisabledFocused: stateName = @"DisabledFocused"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("ButtonCategory"))
                {
                    this.Visual.ApplyState("ButtonCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Visual.Tag, @"ButtonCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            this.Visual.RecordAppliedState("ButtonCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public Icon Icon { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public Icon.IconCategory? ButtonIcon
    {
        get => Icon.IconCategoryState;
        set => Icon.IconCategoryState = value;
    }

    public string ButtonDisplayText
    {
        get => TextInstance.Text;
        set => TextInstance.Text = value;
    }

    public ButtonStandardIcon(InteractiveGue visual) : base(visual)
    {
    }
    public ButtonStandardIcon()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        Icon = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"Icon");
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
