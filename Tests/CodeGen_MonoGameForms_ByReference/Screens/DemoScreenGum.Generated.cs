//Code for DemoScreenGum
using CodeGenProject.Components;
using CodeGenProject.Components.Controls;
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
namespace CodeGenProject.Screens;
[global::Gum.DataTypes.GumElement("DemoScreenGum")]
partial class DemoScreenGum : global::Gum.Forms.Controls.FrameworkElement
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
            visual.HasEvents = false;
            var element = ObjectFinder.Self.GetRequiredElementSave("DemoScreenGum");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new DemoScreenGum(visual);
            visual.Width = 0;
            visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            visual.Height = 0;
            visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(DemoScreenGum)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("DemoScreenGum", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum Spaced_Category
    {
        Spaced_State,
    }

    public Spaced_Category? Spaced_CategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("Spaced Category"))
            {
                case @"Spaced State": return Spaced_Category.Spaced_State;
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
                    case Spaced_Category.Spaced_State: stateName = @"Spaced State"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("Spaced Category"))
                {
                    this.Visual.ApplyState("Spaced Category", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Visual.Tag, @"Spaced Category");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            this.Visual.RecordAppliedState("Spaced Category", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public ContainerRuntime DemoSettingsMenu { get; protected set; }
    public NineSliceRuntime Background { get; protected set; }
    public ContainerRuntime MenuTitle { get; protected set; }
    public ContainerRuntime MenuTitle1 { get; protected set; }
    public ContainerRuntime MenuItems { get; protected set; }
    public TextRuntime TitleText { get; protected set; }
    public TextRuntime TitleText1 { get; protected set; }
    public ButtonClose ButtonCloseInstance1 { get; protected set; }
    public DividerHorizontal DividerInstance { get; protected set; }
    public DividerHorizontal DividerInstance4 { get; protected set; }
    public Label ResolutionLabel { get; protected set; }
    public ListBox ResolutionBox { get; protected set; }
    public ButtonStandard DetectResolutionsButton { get; protected set; }
    public ButtonStandard ShowDialogButton { get; protected set; }
    public ButtonStandard ShowToastButton { get; protected set; }
    public CheckBox FullScreenCheckbox { get; protected set; }
    public DividerHorizontal DividerInstance1 { get; protected set; }
    public Label MusicLabel { get; protected set; }
    public Slider MusicSlider { get; protected set; }
    public Label SoundLabel { get; protected set; }
    public Slider SoundSlider { get; protected set; }
    public DividerHorizontal DividerInstance2 { get; protected set; }
    public Label ControlLabel { get; protected set; }
    public RadioButton RadioButtonInstance { get; protected set; }
    public RadioButton RadioButtonInstance1 { get; protected set; }
    public RadioButton RadioButtonInstance2 { get; protected set; }
    public DividerHorizontal DividerInstance3 { get; protected set; }
    public Label DifficultyLabel { get; protected set; }
    public NineSliceRuntime Background1 { get; protected set; }
    public ComboBox ComboBoxInstance { get; protected set; }
    public ContainerRuntime ButtonContainer { get; protected set; }
    public ButtonConfirm ButtonConfirmInstance { get; protected set; }
    public ButtonConfirm WindowOkButton { get; protected set; }
    public ButtonDeny ButtonDenyInstance { get; protected set; }
    public ContainerRuntime DemoDialog { get; protected set; }
    public ContainerRuntime MarginContainer { get; protected set; }
    public Label LabelInstance { get; protected set; }
    public TextBox TextBoxInstance { get; protected set; }
    public PasswordBox TextBoxInstance1 { get; protected set; }
    public TextBox MultiLineTextBox { get; protected set; }
    public NineSliceRuntime DemoHud { get; protected set; }
    public TextRuntime TitleText2 { get; protected set; }
    public ContainerRuntime MenuTitle2 { get; protected set; }
    public PercentBar PercentBarInstance { get; protected set; }
    public PercentBar HitpointsBar1 { get; protected set; }
    public PercentBar HitpointsBar2 { get; protected set; }
    public PercentBar HitpointsBar3 { get; protected set; }
    public PercentBar PercentBarInstance1 { get; protected set; }
    public PercentBar PercentBarInstance2 { get; protected set; }
    public DividerHorizontal DividerInstance5 { get; protected set; }
    public ButtonClose ButtonCloseInstance2 { get; protected set; }
    public PercentBar PercentBarInstance3 { get; protected set; }
    public PercentBar PercentBarInstance4 { get; protected set; }
    public PercentBarIcon PercentBarInstance5 { get; protected set; }
    public ContainerRuntime ContainerInstance { get; protected set; }
    public TreeView TreeViewInstance { get; protected set; }
    public DialogBox DialogBoxInstance { get; protected set; }
    public WindowStandard WindowStandardInstance { get; protected set; }
    public Label LabelInstance1 { get; protected set; }
    public Spaced_Component Spaced_Component_Instance { get; protected set; }
    public _123Component _123Instance { get; protected set; }

    public DemoScreenGum(InteractiveGue visual) : base(visual)
    {
    }
    public DemoScreenGum()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        DemoSettingsMenu = this.Visual?.GetGraphicalUiElementByName("DemoSettingsMenu") as global::Gum.GueDeriving.ContainerRuntime;
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        MenuTitle = this.Visual?.GetGraphicalUiElementByName("MenuTitle") as global::Gum.GueDeriving.ContainerRuntime;
        MenuTitle1 = this.Visual?.GetGraphicalUiElementByName("MenuTitle1") as global::Gum.GueDeriving.ContainerRuntime;
        MenuItems = this.Visual?.GetGraphicalUiElementByName("MenuItems") as global::Gum.GueDeriving.ContainerRuntime;
        TitleText = this.Visual?.GetGraphicalUiElementByName("TitleText") as global::Gum.GueDeriving.TextRuntime;
        TitleText1 = this.Visual?.GetGraphicalUiElementByName("TitleText1") as global::Gum.GueDeriving.TextRuntime;
        ButtonCloseInstance1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonClose>(this.Visual,"ButtonCloseInstance1");
        DividerInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<DividerHorizontal>(this.Visual,"DividerInstance");
        DividerInstance4 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<DividerHorizontal>(this.Visual,"DividerInstance4");
        ResolutionLabel = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"ResolutionLabel");
        ResolutionBox = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ListBox>(this.Visual,"ResolutionBox");
        DetectResolutionsButton = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonStandard>(this.Visual,"DetectResolutionsButton");
        ShowDialogButton = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonStandard>(this.Visual,"ShowDialogButton");
        ShowToastButton = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonStandard>(this.Visual,"ShowToastButton");
        FullScreenCheckbox = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<CheckBox>(this.Visual,"FullScreenCheckbox");
        DividerInstance1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<DividerHorizontal>(this.Visual,"DividerInstance1");
        MusicLabel = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"MusicLabel");
        MusicSlider = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Slider>(this.Visual,"MusicSlider");
        SoundLabel = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"SoundLabel");
        SoundSlider = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Slider>(this.Visual,"SoundSlider");
        DividerInstance2 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<DividerHorizontal>(this.Visual,"DividerInstance2");
        ControlLabel = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"ControlLabel");
        RadioButtonInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<RadioButton>(this.Visual,"RadioButtonInstance");
        RadioButtonInstance1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<RadioButton>(this.Visual,"RadioButtonInstance1");
        RadioButtonInstance2 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<RadioButton>(this.Visual,"RadioButtonInstance2");
        DividerInstance3 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<DividerHorizontal>(this.Visual,"DividerInstance3");
        DifficultyLabel = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"DifficultyLabel");
        Background1 = this.Visual?.GetGraphicalUiElementByName("Background1") as global::Gum.GueDeriving.NineSliceRuntime;
        ComboBoxInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ComboBox>(this.Visual,"ComboBoxInstance");
        ButtonContainer = this.Visual?.GetGraphicalUiElementByName("ButtonContainer") as global::Gum.GueDeriving.ContainerRuntime;
        ButtonConfirmInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonConfirm>(this.Visual,"ButtonConfirmInstance");
        WindowOkButton = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonConfirm>(this.Visual,"WindowOkButton");
        ButtonDenyInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonDeny>(this.Visual,"ButtonDenyInstance");
        DemoDialog = this.Visual?.GetGraphicalUiElementByName("DemoDialog") as global::Gum.GueDeriving.ContainerRuntime;
        MarginContainer = this.Visual?.GetGraphicalUiElementByName("MarginContainer") as global::Gum.GueDeriving.ContainerRuntime;
        LabelInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"LabelInstance");
        TextBoxInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<TextBox>(this.Visual,"TextBoxInstance");
        TextBoxInstance1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PasswordBox>(this.Visual,"TextBoxInstance1");
        MultiLineTextBox = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<TextBox>(this.Visual,"MultiLineTextBox");
        DemoHud = this.Visual?.GetGraphicalUiElementByName("DemoHud") as global::Gum.GueDeriving.NineSliceRuntime;
        TitleText2 = this.Visual?.GetGraphicalUiElementByName("TitleText2") as global::Gum.GueDeriving.TextRuntime;
        MenuTitle2 = this.Visual?.GetGraphicalUiElementByName("MenuTitle2") as global::Gum.GueDeriving.ContainerRuntime;
        PercentBarInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBar>(this.Visual,"PercentBarInstance");
        HitpointsBar1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBar>(this.Visual,"HitpointsBar1");
        HitpointsBar2 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBar>(this.Visual,"HitpointsBar2");
        HitpointsBar3 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBar>(this.Visual,"HitpointsBar3");
        PercentBarInstance1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBar>(this.Visual,"PercentBarInstance1");
        PercentBarInstance2 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBar>(this.Visual,"PercentBarInstance2");
        DividerInstance5 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<DividerHorizontal>(this.Visual,"DividerInstance5");
        ButtonCloseInstance2 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<ButtonClose>(this.Visual,"ButtonCloseInstance2");
        PercentBarInstance3 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBar>(this.Visual,"PercentBarInstance3");
        PercentBarInstance4 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBar>(this.Visual,"PercentBarInstance4");
        PercentBarInstance5 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<PercentBarIcon>(this.Visual,"PercentBarInstance5");
        ContainerInstance = this.Visual?.GetGraphicalUiElementByName("ContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
        TreeViewInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<TreeView>(this.Visual,"TreeViewInstance");
        DialogBoxInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<DialogBox>(this.Visual,"DialogBoxInstance");
        WindowStandardInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<WindowStandard>(this.Visual,"WindowStandardInstance");
        LabelInstance1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Label>(this.Visual,"LabelInstance1");
        Spaced_Component_Instance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Spaced_Component>(this.Visual,"Spaced Component Instance");
        _123Instance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<_123Component>(this.Visual,"123Instance");
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
