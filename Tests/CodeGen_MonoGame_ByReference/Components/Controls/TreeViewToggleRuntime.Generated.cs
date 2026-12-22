//Code for Controls/TreeViewToggle (Container)
using CodeGen_MonoGame_ByReference.Components.Elements;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGame_ByReference.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/TreeViewToggle", FormsType = typeof(global::Gum.Forms.Controls.ToggleButton))]
partial class TreeViewToggleRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/TreeViewToggle", typeof(TreeViewToggleRuntime));
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.ToggleButton)] = new global::Gum.Forms.VisualTemplate((vm, createForms) => new TreeViewToggleRuntime(fullInstantiation: true, tryCreateFormsObject: createForms));
    }
    public global::Gum.Forms.Controls.ToggleButton FormsControl => FormsControlAsObject as global::Gum.Forms.Controls.ToggleButton;
    private bool _tryCreateFormsObject = true;
    public enum ToggleCategory
    {
        EnabledOn,
        EnabledOff,
        DisabledOn,
        DisabledOff,
        HighlightedOn,
        HighlightedOff,
        PushedOn,
        PushedOff,
    }

    public ToggleCategory? ToggleCategoryState
    {
        get
        {
            switch (this.GetAppliedState("ToggleCategory"))
            {
                case @"EnabledOn": return ToggleCategory.EnabledOn;
                case @"EnabledOff": return ToggleCategory.EnabledOff;
                case @"DisabledOn": return ToggleCategory.DisabledOn;
                case @"DisabledOff": return ToggleCategory.DisabledOff;
                case @"HighlightedOn": return ToggleCategory.HighlightedOn;
                case @"HighlightedOff": return ToggleCategory.HighlightedOff;
                case @"PushedOn": return ToggleCategory.PushedOn;
                case @"PushedOff": return ToggleCategory.PushedOff;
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
                    case ToggleCategory.EnabledOn: stateName = @"EnabledOn"; break;
                    case ToggleCategory.EnabledOff: stateName = @"EnabledOff"; break;
                    case ToggleCategory.DisabledOn: stateName = @"DisabledOn"; break;
                    case ToggleCategory.DisabledOff: stateName = @"DisabledOff"; break;
                    case ToggleCategory.HighlightedOn: stateName = @"HighlightedOn"; break;
                    case ToggleCategory.HighlightedOff: stateName = @"HighlightedOff"; break;
                    case ToggleCategory.PushedOn: stateName = @"PushedOn"; break;
                    case ToggleCategory.PushedOff: stateName = @"PushedOff"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("ToggleCategory"))
                {
                    this.ApplyState("ToggleCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Tag, @"ToggleCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            this.RecordAppliedState("ToggleCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime NineSliceInstance { get; protected set; }
    public IconRuntime IconInstance { get; protected set; }

    public TreeViewToggleRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        _tryCreateFormsObject = tryCreateFormsObject;
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/TreeViewToggle");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        if (FormsControl == null && _tryCreateFormsObject)
        {
            FormsControlAsObject = new global::Gum.Forms.Controls.ToggleButton(this);
        }
        NineSliceInstance = this.GetGraphicalUiElementByName("NineSliceInstance") as global::Gum.GueDeriving.NineSliceRuntime;
        IconInstance = this.GetGraphicalUiElementByName("IconInstance") as global::CodeGen_MonoGame_ByReference.Components.Elements.IconRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
