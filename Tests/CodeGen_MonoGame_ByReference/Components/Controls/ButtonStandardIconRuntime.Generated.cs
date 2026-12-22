//Code for Controls/ButtonStandardIcon (Container)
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
[global::Gum.DataTypes.GumElement("Controls/ButtonStandardIcon")]
partial class ButtonStandardIconRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/ButtonStandardIcon", typeof(ButtonStandardIconRuntime));
    }
    public global::Gum.Forms.Controls.Button FormsControl => FormsControlAsObject as global::Gum.Forms.Controls.Button;
    private bool _tryCreateFormsObject = true;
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
            switch (this.GetAppliedState("ButtonCategory"))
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
                if(Categories.ContainsKey("ButtonCategory"))
                {
                    this.ApplyState("ButtonCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Tag, @"ButtonCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            this.RecordAppliedState("ButtonCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public IconRuntime Icon { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public IconRuntime.IconCategory? ButtonIcon
    {
        set => Icon.IconCategoryState = value;
    }

    public string ButtonDisplayText
    {
        get => TextInstance.Text;
        set => TextInstance.Text = value;
    }

    public ButtonStandardIconRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        _tryCreateFormsObject = tryCreateFormsObject;
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/ButtonStandardIcon");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        if (FormsControl == null && _tryCreateFormsObject)
        {
            FormsControlAsObject = new global::Gum.Forms.Controls.Button(this);
        }
        Background = this.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        Icon = this.GetGraphicalUiElementByName("Icon") as global::CodeGen_MonoGame_ByReference.Components.Elements.IconRuntime;
        FocusedIndicator = this.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
