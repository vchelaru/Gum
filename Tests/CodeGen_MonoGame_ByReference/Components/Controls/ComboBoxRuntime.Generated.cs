//Code for Controls/ComboBox (Container)
using CodeGen_MonoGame_ByReference.Components.Controls;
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
[global::Gum.DataTypes.GumElement("Controls/ComboBox", FormsType = typeof(global::Gum.Forms.Controls.ComboBox))]
partial class ComboBoxRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/ComboBox", typeof(ComboBoxRuntime));
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.ComboBox)] = new global::Gum.Forms.VisualTemplate((vm, createForms) => new ComboBoxRuntime(fullInstantiation: true, tryCreateFormsObject: createForms));
    }
    public global::Gum.Forms.Controls.ComboBox FormsControl => FormsControlAsObject as global::Gum.Forms.Controls.ComboBox;
    private bool _tryCreateFormsObject = true;
    public enum ComboBoxCategory
    {
        Enabled,
        Disabled,
        Highlighted,
        Pushed,
        HighlightedFocused,
        Focused,
        DisabledFocused,
    }

    public ComboBoxCategory? ComboBoxCategoryState
    {
        get
        {
            switch (this.GetAppliedState("ComboBoxCategory"))
            {
                case @"Enabled": return ComboBoxCategory.Enabled;
                case @"Disabled": return ComboBoxCategory.Disabled;
                case @"Highlighted": return ComboBoxCategory.Highlighted;
                case @"Pushed": return ComboBoxCategory.Pushed;
                case @"HighlightedFocused": return ComboBoxCategory.HighlightedFocused;
                case @"Focused": return ComboBoxCategory.Focused;
                case @"DisabledFocused": return ComboBoxCategory.DisabledFocused;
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
                    case ComboBoxCategory.Enabled: stateName = @"Enabled"; break;
                    case ComboBoxCategory.Disabled: stateName = @"Disabled"; break;
                    case ComboBoxCategory.Highlighted: stateName = @"Highlighted"; break;
                    case ComboBoxCategory.Pushed: stateName = @"Pushed"; break;
                    case ComboBoxCategory.HighlightedFocused: stateName = @"HighlightedFocused"; break;
                    case ComboBoxCategory.Focused: stateName = @"Focused"; break;
                    case ComboBoxCategory.DisabledFocused: stateName = @"DisabledFocused"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("ComboBoxCategory"))
                {
                    this.ApplyState("ComboBoxCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Tag, @"ComboBoxCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            this.RecordAppliedState("ComboBoxCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public ListBoxRuntime ListBoxInstance { get; protected set; }
    public IconRuntime IconInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public ComboBoxRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        _tryCreateFormsObject = tryCreateFormsObject;
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/ComboBox");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        if (FormsControl == null && _tryCreateFormsObject)
        {
            FormsControlAsObject = new global::Gum.Forms.Controls.ComboBox(this);
        }
        Background = this.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        ListBoxInstance = this.GetGraphicalUiElementByName("ListBoxInstance") as global::CodeGen_MonoGame_ByReference.Components.Controls.ListBoxRuntime;
        IconInstance = this.GetGraphicalUiElementByName("IconInstance") as global::CodeGen_MonoGame_ByReference.Components.Elements.IconRuntime;
        FocusedIndicator = this.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
