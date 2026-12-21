//Code for Controls/RadioButton (Container)
using CodeGen_MonoGameForms_Localization_ByReference.Components.Elements;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGameForms_Localization_ByReference.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/RadioButton", FormsType = typeof(global::Gum.Forms.Controls.RadioButton))]
partial class RadioButton : global::Gum.Forms.Controls.RadioButton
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/RadioButton");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new RadioButton(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(RadioButton)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.RadioButton)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/RadioButton", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum RadioButtonCategory
    {
        EnabledOn,
        EnabledOff,
        DisabledOn,
        DisabledOff,
        HighlightedOn,
        HighlightedOff,
        PushedOn,
        PushedOff,
        FocusedOn,
        FocusedOff,
        HighlightedFocusedOn,
        HighlightedFocusedOff,
        DisabledFocusedOn,
        DisabledFocusedOff,
    }

    public RadioButtonCategory? RadioButtonCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("RadioButtonCategory"))
            {
                case @"EnabledOn": return RadioButtonCategory.EnabledOn;
                case @"EnabledOff": return RadioButtonCategory.EnabledOff;
                case @"DisabledOn": return RadioButtonCategory.DisabledOn;
                case @"DisabledOff": return RadioButtonCategory.DisabledOff;
                case @"HighlightedOn": return RadioButtonCategory.HighlightedOn;
                case @"HighlightedOff": return RadioButtonCategory.HighlightedOff;
                case @"PushedOn": return RadioButtonCategory.PushedOn;
                case @"PushedOff": return RadioButtonCategory.PushedOff;
                case @"FocusedOn": return RadioButtonCategory.FocusedOn;
                case @"FocusedOff": return RadioButtonCategory.FocusedOff;
                case @"HighlightedFocusedOn": return RadioButtonCategory.HighlightedFocusedOn;
                case @"HighlightedFocusedOff": return RadioButtonCategory.HighlightedFocusedOff;
                case @"DisabledFocusedOn": return RadioButtonCategory.DisabledFocusedOn;
                case @"DisabledFocusedOff": return RadioButtonCategory.DisabledFocusedOff;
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
                    case RadioButtonCategory.EnabledOn: stateName = @"EnabledOn"; break;
                    case RadioButtonCategory.EnabledOff: stateName = @"EnabledOff"; break;
                    case RadioButtonCategory.DisabledOn: stateName = @"DisabledOn"; break;
                    case RadioButtonCategory.DisabledOff: stateName = @"DisabledOff"; break;
                    case RadioButtonCategory.HighlightedOn: stateName = @"HighlightedOn"; break;
                    case RadioButtonCategory.HighlightedOff: stateName = @"HighlightedOff"; break;
                    case RadioButtonCategory.PushedOn: stateName = @"PushedOn"; break;
                    case RadioButtonCategory.PushedOff: stateName = @"PushedOff"; break;
                    case RadioButtonCategory.FocusedOn: stateName = @"FocusedOn"; break;
                    case RadioButtonCategory.FocusedOff: stateName = @"FocusedOff"; break;
                    case RadioButtonCategory.HighlightedFocusedOn: stateName = @"HighlightedFocusedOn"; break;
                    case RadioButtonCategory.HighlightedFocusedOff: stateName = @"HighlightedFocusedOff"; break;
                    case RadioButtonCategory.DisabledFocusedOn: stateName = @"DisabledFocusedOn"; break;
                    case RadioButtonCategory.DisabledFocusedOff: stateName = @"DisabledFocusedOff"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("RadioButtonCategory"))
                {
                    this.Visual.ApplyState("RadioButtonCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Visual.Tag, @"RadioButtonCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            this.Visual.RecordAppliedState("RadioButtonCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime RadioBackground { get; protected set; }
    public Icon Radio { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }


    public RadioButton(InteractiveGue visual) : base(visual)
    {
    }
    public RadioButton()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        RadioBackground = this.Visual?.GetGraphicalUiElementByName("RadioBackground") as global::Gum.GueDeriving.NineSliceRuntime;
        Radio = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"Radio");
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    public void ApplyLocalization()
    {
    }
    partial void CustomInitialize();
}
