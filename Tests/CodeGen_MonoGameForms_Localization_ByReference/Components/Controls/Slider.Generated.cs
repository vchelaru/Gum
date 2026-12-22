//Code for Controls/Slider (Container)
using CodeGen_MonoGameForms_Localization_ByReference.Components.Controls;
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
[global::Gum.DataTypes.GumElement("Controls/Slider", FormsType = typeof(global::Gum.Forms.Controls.Slider))]
partial class Slider : global::Gum.Forms.Controls.Slider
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/Slider");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new Slider(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(Slider)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.Slider)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/Slider", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum SliderCategory
    {
        Enabled,
        Disabled,
        DisabledFocused,
        Focused,
        Highlighted,
        HighlightedFocused,
        Pushed,
    }

    public SliderCategory? SliderCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("SliderCategory"))
            {
                case @"Enabled": return SliderCategory.Enabled;
                case @"Disabled": return SliderCategory.Disabled;
                case @"DisabledFocused": return SliderCategory.DisabledFocused;
                case @"Focused": return SliderCategory.Focused;
                case @"Highlighted": return SliderCategory.Highlighted;
                case @"HighlightedFocused": return SliderCategory.HighlightedFocused;
                case @"Pushed": return SliderCategory.Pushed;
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
                    case SliderCategory.Enabled: stateName = @"Enabled"; break;
                    case SliderCategory.Disabled: stateName = @"Disabled"; break;
                    case SliderCategory.DisabledFocused: stateName = @"DisabledFocused"; break;
                    case SliderCategory.Focused: stateName = @"Focused"; break;
                    case SliderCategory.Highlighted: stateName = @"Highlighted"; break;
                    case SliderCategory.HighlightedFocused: stateName = @"HighlightedFocused"; break;
                    case SliderCategory.Pushed: stateName = @"Pushed"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("SliderCategory"))
                {
                    this.Visual.ApplyState("SliderCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Visual.Tag, @"SliderCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            this.Visual.RecordAppliedState("SliderCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public ContainerRuntime TrackInstance { get; protected set; }
    public NineSliceRuntime TrackBackground { get; protected set; }
    public ButtonStandard ThumbInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public float SliderPercent
    {
        get => ThumbInstance.Visual.X;
        set => ThumbInstance.Visual.X = value;
    }

    public Slider(InteractiveGue visual) : base(visual)
    {
    }
    public Slider()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        TrackInstance = this.Visual?.GetGraphicalUiElementByName("TrackInstance") as global::Gum.GueDeriving.ContainerRuntime;
        TrackBackground = this.Visual?.GetGraphicalUiElementByName("TrackBackground") as global::Gum.GueDeriving.NineSliceRuntime;
        ThumbInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonStandard>(this.Visual,"ThumbInstance");
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    public void ApplyLocalization()
    {
    }
    partial void CustomInitialize();
}
