//Code for Controls/CheckBox (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumFormsSample.Components;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace GumFormsSample.Components;
[global::Gum.DataTypes.GumElement("Controls/CheckBox")]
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
    }
    public global::Gum.Forms.Controls.CheckBox FormsControl => FormsControlAsObject as global::Gum.Forms.Controls.CheckBox;
    private bool _tryCreateFormsObject = true;
    public enum CheckBoxCategory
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

    CheckBoxCategory? _checkBoxCategoryState;
    public CheckBoxCategory? CheckBoxCategoryState
    {
        get => _checkBoxCategoryState;
        set
        {
            _checkBoxCategoryState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case CheckBoxCategory.EnabledOn: stateName = @"EnabledOn"; break;
                    case CheckBoxCategory.EnabledOff: stateName = @"EnabledOff"; break;
                    case CheckBoxCategory.DisabledOn: stateName = @"DisabledOn"; break;
                    case CheckBoxCategory.DisabledOff: stateName = @"DisabledOff"; break;
                    case CheckBoxCategory.HighlightedOn: stateName = @"HighlightedOn"; break;
                    case CheckBoxCategory.HighlightedOff: stateName = @"HighlightedOff"; break;
                    case CheckBoxCategory.PushedOn: stateName = @"PushedOn"; break;
                    case CheckBoxCategory.PushedOff: stateName = @"PushedOff"; break;
                    case CheckBoxCategory.FocusedOn: stateName = @"FocusedOn"; break;
                    case CheckBoxCategory.FocusedOff: stateName = @"FocusedOff"; break;
                    case CheckBoxCategory.HighlightedFocusedOn: stateName = @"HighlightedFocusedOn"; break;
                    case CheckBoxCategory.HighlightedFocusedOff: stateName = @"HighlightedFocusedOff"; break;
                    case CheckBoxCategory.DisabledFocusedOn: stateName = @"DisabledFocusedOn"; break;
                    case CheckBoxCategory.DisabledFocusedOff: stateName = @"DisabledFocusedOff"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("CheckBoxCategory"))
                {
                    this.ApplyState("CheckBoxCategory", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "CheckBoxCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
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

    public string CheckboxDisplayText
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
        Check = this.GetGraphicalUiElementByName("Check") as GumFormsSample.Components.IconRuntime;
        FocusedIndicator = this.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
