//Code for Controls/ComboBox (Container)
using CodeGen_MonoGameForms_Localization_ByReference.Components.Controls;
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
[global::Gum.DataTypes.GumElement("Controls/ComboBox", FormsType = typeof(global::Gum.Forms.Controls.ComboBox))]
partial class ComboBox : global::Gum.Forms.Controls.ComboBox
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/ComboBox");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new ComboBox(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(ComboBox)] = template;
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(global::Gum.Forms.Controls.ComboBox)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/ComboBox", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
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
            switch (this.Visual.GetAppliedState("ComboBoxCategory"))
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
                if(Visual.Categories.ContainsKey("ComboBoxCategory"))
                {
                    this.Visual.ApplyState("ComboBoxCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Visual.Tag, @"ComboBoxCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            this.Visual.RecordAppliedState("ComboBoxCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public ListBox ListBoxInstance { get; protected set; }
    public Icon IconInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public ComboBox(InteractiveGue visual) : base(visual)
    {
    }
    public ComboBox()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance = this.Visual?.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        ListBoxInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ListBox>(this.Visual,"ListBoxInstance");
        IconInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"IconInstance");
        FocusedIndicator = this.Visual?.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    public void ApplyLocalization()
    {
    }
    partial void CustomInitialize();
}
