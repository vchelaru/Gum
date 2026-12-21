//Code for Controls/CheckBox (Container)
using CodeGen_MonoGame_ByReference.Components.Elements;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGame_ByReference.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/CheckBox", FormsType = typeof(global::Gum.Forms.Controls.CheckBox))]
partial class CheckBoxRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/CheckBox", typeof(CheckBoxRuntime));
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.CheckBox)] = new global::Gum.Forms.VisualTemplate((vm, createForms) => new CheckBoxRuntime(fullInstantiation: true, tryCreateFormsObject: createForms));
    }
    public global::Gum.Forms.Controls.CheckBox FormsControl => FormsControlAsObject as global::Gum.Forms.Controls.CheckBox;
    private bool _tryCreateFormsObject = true;
    public enum CheckBoxCategory
    {
        EnabledOn,
        EnabledOff,
        EnabledIndeterminate,
        DisabledOn,
        DisabledOff,
        DisabledIndeterminate,
        HighlightedOn,
        HighlightedOff,
        HighlightedIndeterminate,
        PushedOn,
        PushedOff,
        PushedIndeterminate,
        FocusedOn,
        FocusedOff,
        FocusedIndeterminate,
        HighlightedFocusedOn,
        HighlightedFocusedOff,
        HighlightedFocusedIndeterminate,
        DisabledFocusedOn,
        DisabledFocusedOff,
        DisabledFocusedIndeterminate,
    }

    public CheckBoxCategory? CheckBoxCategoryState
    {
        get
        {
            switch (this.GetAppliedState("CheckBoxCategory"))
            {
                case @"EnabledOn": return CheckBoxCategory.EnabledOn;
                case @"EnabledOff": return CheckBoxCategory.EnabledOff;
                case @"EnabledIndeterminate": return CheckBoxCategory.EnabledIndeterminate;
                case @"DisabledOn": return CheckBoxCategory.DisabledOn;
                case @"DisabledOff": return CheckBoxCategory.DisabledOff;
                case @"DisabledIndeterminate": return CheckBoxCategory.DisabledIndeterminate;
                case @"HighlightedOn": return CheckBoxCategory.HighlightedOn;
                case @"HighlightedOff": return CheckBoxCategory.HighlightedOff;
                case @"HighlightedIndeterminate": return CheckBoxCategory.HighlightedIndeterminate;
                case @"PushedOn": return CheckBoxCategory.PushedOn;
                case @"PushedOff": return CheckBoxCategory.PushedOff;
                case @"PushedIndeterminate": return CheckBoxCategory.PushedIndeterminate;
                case @"FocusedOn": return CheckBoxCategory.FocusedOn;
                case @"FocusedOff": return CheckBoxCategory.FocusedOff;
                case @"FocusedIndeterminate": return CheckBoxCategory.FocusedIndeterminate;
                case @"HighlightedFocusedOn": return CheckBoxCategory.HighlightedFocusedOn;
                case @"HighlightedFocusedOff": return CheckBoxCategory.HighlightedFocusedOff;
                case @"HighlightedFocusedIndeterminate": return CheckBoxCategory.HighlightedFocusedIndeterminate;
                case @"DisabledFocusedOn": return CheckBoxCategory.DisabledFocusedOn;
                case @"DisabledFocusedOff": return CheckBoxCategory.DisabledFocusedOff;
                case @"DisabledFocusedIndeterminate": return CheckBoxCategory.DisabledFocusedIndeterminate;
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
                    case CheckBoxCategory.EnabledOn: stateName = @"EnabledOn"; break;
                    case CheckBoxCategory.EnabledOff: stateName = @"EnabledOff"; break;
                    case CheckBoxCategory.EnabledIndeterminate: stateName = @"EnabledIndeterminate"; break;
                    case CheckBoxCategory.DisabledOn: stateName = @"DisabledOn"; break;
                    case CheckBoxCategory.DisabledOff: stateName = @"DisabledOff"; break;
                    case CheckBoxCategory.DisabledIndeterminate: stateName = @"DisabledIndeterminate"; break;
                    case CheckBoxCategory.HighlightedOn: stateName = @"HighlightedOn"; break;
                    case CheckBoxCategory.HighlightedOff: stateName = @"HighlightedOff"; break;
                    case CheckBoxCategory.HighlightedIndeterminate: stateName = @"HighlightedIndeterminate"; break;
                    case CheckBoxCategory.PushedOn: stateName = @"PushedOn"; break;
                    case CheckBoxCategory.PushedOff: stateName = @"PushedOff"; break;
                    case CheckBoxCategory.PushedIndeterminate: stateName = @"PushedIndeterminate"; break;
                    case CheckBoxCategory.FocusedOn: stateName = @"FocusedOn"; break;
                    case CheckBoxCategory.FocusedOff: stateName = @"FocusedOff"; break;
                    case CheckBoxCategory.FocusedIndeterminate: stateName = @"FocusedIndeterminate"; break;
                    case CheckBoxCategory.HighlightedFocusedOn: stateName = @"HighlightedFocusedOn"; break;
                    case CheckBoxCategory.HighlightedFocusedOff: stateName = @"HighlightedFocusedOff"; break;
                    case CheckBoxCategory.HighlightedFocusedIndeterminate: stateName = @"HighlightedFocusedIndeterminate"; break;
                    case CheckBoxCategory.DisabledFocusedOn: stateName = @"DisabledFocusedOn"; break;
                    case CheckBoxCategory.DisabledFocusedOff: stateName = @"DisabledFocusedOff"; break;
                    case CheckBoxCategory.DisabledFocusedIndeterminate: stateName = @"DisabledFocusedIndeterminate"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("CheckBoxCategory"))
                {
                    this.ApplyState("CheckBoxCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Tag, @"CheckBoxCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            this.RecordAppliedState("CheckBoxCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime CheckboxBackground { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public IconRuntime Check { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public string Text
    {
        get => TextInstance.Text;
        set => TextInstance.Text = value;
    }

    public CheckBoxRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        _tryCreateFormsObject = tryCreateFormsObject;
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/CheckBox");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        if (FormsControl == null && _tryCreateFormsObject)
        {
            FormsControlAsObject = new global::Gum.Forms.Controls.CheckBox(this);
        }
        CheckboxBackground = this.GetGraphicalUiElementByName("CheckboxBackground") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        Check = this.GetGraphicalUiElementByName("Check") as global::CodeGen_MonoGame_ByReference.Components.Elements.IconRuntime;
        FocusedIndicator = this.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
