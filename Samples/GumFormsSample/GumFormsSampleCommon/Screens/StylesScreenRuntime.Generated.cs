//Code for StylesScreen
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
namespace GumFormsSample.Screens;
[global::Gum.DataTypes.GumElement("StylesScreen")]
partial class StylesScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("StylesScreen", typeof(StylesScreenRuntime));
    }
    public ContainerRuntime TextStyleContainer { get; protected set; }
    public TextRuntime TextTitle { get; protected set; }
    public TextRuntime TextH1 { get; protected set; }
    public TextRuntime TextH2 { get; protected set; }
    public TextRuntime TextH3 { get; protected set; }
    public TextRuntime TextNormal { get; protected set; }
    public TextRuntime TextStrong { get; protected set; }
    public TextRuntime TextEmphasis { get; protected set; }
    public TextRuntime TextSmall { get; protected set; }
    public TextRuntime TextTiny { get; protected set; }
    public NineSliceRuntime Solid { get; protected set; }
    public NineSliceRuntime Bordered { get; protected set; }
    public NineSliceRuntime BracketHorizontal { get; protected set; }
    public NineSliceRuntime BracketVertical { get; protected set; }
    public NineSliceRuntime Tab { get; protected set; }
    public NineSliceRuntime TabBordered { get; protected set; }
    public NineSliceRuntime Outlined { get; protected set; }
    public NineSliceRuntime OutlinedHeavy { get; protected set; }
    public NineSliceRuntime Panel { get; protected set; }
    public ContainerRuntime NineSliceStyleContainer { get; protected set; }
    public ContainerRuntime ButtonsContainer { get; protected set; }
    public ButtonStandardRuntime ButtonStandardInstance { get; protected set; }
    public ButtonStandardIconRuntime ButtonStandardIconInstance { get; protected set; }
    public ButtonTabRuntime ButtonTabInstance { get; protected set; }
    public ButtonIconRuntime ButtonIconInstance { get; protected set; }
    public ButtonConfirmRuntime ButtonConfirmInstance { get; protected set; }
    public ButtonDenyRuntime ButtonDenyInstance { get; protected set; }
    public ButtonCloseRuntime ButtonCloseInstance { get; protected set; }
    public ContainerRuntime ElementsContainer { get; protected set; }
    public PercentBarRuntime PercentBarPrimary { get; protected set; }
    public PercentBarRuntime PercentBarLinesDecor { get; protected set; }
    public PercentBarRuntime PercentBarCautionDecor { get; protected set; }
    public PercentBarIconRuntime PercentBarIconPrimary { get; protected set; }
    public PercentBarIconRuntime PercentBarIconLinesDecor { get; protected set; }
    public PercentBarIconRuntime PercentBarIconCautionDecor { get; protected set; }
    public ContainerRuntime ControlsContainer { get; protected set; }
    public LabelRuntime LabelInstance { get; protected set; }
    public CheckBoxRuntime CheckBoxInstance { get; protected set; }
    public RadioButtonRuntime RadioButtonInstance { get; protected set; }
    public ComboBoxRuntime ComboBoxInstance { get; protected set; }
    public ListBoxRuntime ListBoxInstance { get; protected set; }
    public SliderRuntime SliderInstance { get; protected set; }
    public TextBoxRuntime TextBoxInstance { get; protected set; }
    public PasswordBoxRuntime PasswordBoxInstance { get; protected set; }
    public DividerVerticalRuntime DividerVerticalInstance { get; protected set; }
    public DividerHorizontalRuntime DividerHorizontalInstance { get; protected set; }
    public IconRuntime IconInstance { get; protected set; }
    public CautionLinesRuntime CautionLinesInstance { get; protected set; }
    public VerticalLinesRuntime VerticalLinesInstance { get; protected set; }
    public ContainerRuntime ColorContainer { get; protected set; }
    public TextRuntime TextBlack { get; protected set; }
    public TextRuntime TextDarkGray { get; protected set; }
    public TextRuntime TextGray { get; protected set; }
    public TextRuntime TextLightGray { get; protected set; }
    public TextRuntime TextWhite { get; protected set; }
    public TextRuntime TextPrimaryDark { get; protected set; }
    public TextRuntime TextPrimary { get; protected set; }
    public TextRuntime TextPrimaryLight { get; protected set; }
    public TextRuntime TextAccent { get; protected set; }
    public TextRuntime TextSuccess { get; protected set; }
    public TextRuntime TextWarning { get; protected set; }
    public TextRuntime TextWarning1 { get; protected set; }
    public KeyboardRuntime KeyboardInstance { get; protected set; }
    public ContainerRuntime KeyboardContainer { get; protected set; }
    public TreeViewRuntime TreeViewInstance { get; protected set; }
    public DialogBoxRuntime DialogBoxInstance { get; protected set; }

    public StylesScreenRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("StylesScreen");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        TextStyleContainer = this.GetGraphicalUiElementByName("TextStyleContainer") as global::Gum.GueDeriving.ContainerRuntime;
        TextTitle = this.GetGraphicalUiElementByName("TextTitle") as global::Gum.GueDeriving.TextRuntime;
        TextH1 = this.GetGraphicalUiElementByName("TextH1") as global::Gum.GueDeriving.TextRuntime;
        TextH2 = this.GetGraphicalUiElementByName("TextH2") as global::Gum.GueDeriving.TextRuntime;
        TextH3 = this.GetGraphicalUiElementByName("TextH3") as global::Gum.GueDeriving.TextRuntime;
        TextNormal = this.GetGraphicalUiElementByName("TextNormal") as global::Gum.GueDeriving.TextRuntime;
        TextStrong = this.GetGraphicalUiElementByName("TextStrong") as global::Gum.GueDeriving.TextRuntime;
        TextEmphasis = this.GetGraphicalUiElementByName("TextEmphasis") as global::Gum.GueDeriving.TextRuntime;
        TextSmall = this.GetGraphicalUiElementByName("TextSmall") as global::Gum.GueDeriving.TextRuntime;
        TextTiny = this.GetGraphicalUiElementByName("TextTiny") as global::Gum.GueDeriving.TextRuntime;
        Solid = this.GetGraphicalUiElementByName("Solid") as global::Gum.GueDeriving.NineSliceRuntime;
        Bordered = this.GetGraphicalUiElementByName("Bordered") as global::Gum.GueDeriving.NineSliceRuntime;
        BracketHorizontal = this.GetGraphicalUiElementByName("BracketHorizontal") as global::Gum.GueDeriving.NineSliceRuntime;
        BracketVertical = this.GetGraphicalUiElementByName("BracketVertical") as global::Gum.GueDeriving.NineSliceRuntime;
        Tab = this.GetGraphicalUiElementByName("Tab") as global::Gum.GueDeriving.NineSliceRuntime;
        TabBordered = this.GetGraphicalUiElementByName("TabBordered") as global::Gum.GueDeriving.NineSliceRuntime;
        Outlined = this.GetGraphicalUiElementByName("Outlined") as global::Gum.GueDeriving.NineSliceRuntime;
        OutlinedHeavy = this.GetGraphicalUiElementByName("OutlinedHeavy") as global::Gum.GueDeriving.NineSliceRuntime;
        Panel = this.GetGraphicalUiElementByName("Panel") as global::Gum.GueDeriving.NineSliceRuntime;
        NineSliceStyleContainer = this.GetGraphicalUiElementByName("NineSliceStyleContainer") as global::Gum.GueDeriving.ContainerRuntime;
        ButtonsContainer = this.GetGraphicalUiElementByName("ButtonsContainer") as global::Gum.GueDeriving.ContainerRuntime;
        ButtonStandardInstance = this.GetGraphicalUiElementByName("ButtonStandardInstance") as GumFormsSample.Components.ButtonStandardRuntime;
        ButtonStandardIconInstance = this.GetGraphicalUiElementByName("ButtonStandardIconInstance") as GumFormsSample.Components.ButtonStandardIconRuntime;
        ButtonTabInstance = this.GetGraphicalUiElementByName("ButtonTabInstance") as GumFormsSample.Components.ButtonTabRuntime;
        ButtonIconInstance = this.GetGraphicalUiElementByName("ButtonIconInstance") as GumFormsSample.Components.ButtonIconRuntime;
        ButtonConfirmInstance = this.GetGraphicalUiElementByName("ButtonConfirmInstance") as GumFormsSample.Components.ButtonConfirmRuntime;
        ButtonDenyInstance = this.GetGraphicalUiElementByName("ButtonDenyInstance") as GumFormsSample.Components.ButtonDenyRuntime;
        ButtonCloseInstance = this.GetGraphicalUiElementByName("ButtonCloseInstance") as GumFormsSample.Components.ButtonCloseRuntime;
        ElementsContainer = this.GetGraphicalUiElementByName("ElementsContainer") as global::Gum.GueDeriving.ContainerRuntime;
        PercentBarPrimary = this.GetGraphicalUiElementByName("PercentBarPrimary") as GumFormsSample.Components.PercentBarRuntime;
        PercentBarLinesDecor = this.GetGraphicalUiElementByName("PercentBarLinesDecor") as GumFormsSample.Components.PercentBarRuntime;
        PercentBarCautionDecor = this.GetGraphicalUiElementByName("PercentBarCautionDecor") as GumFormsSample.Components.PercentBarRuntime;
        PercentBarIconPrimary = this.GetGraphicalUiElementByName("PercentBarIconPrimary") as GumFormsSample.Components.PercentBarIconRuntime;
        PercentBarIconLinesDecor = this.GetGraphicalUiElementByName("PercentBarIconLinesDecor") as GumFormsSample.Components.PercentBarIconRuntime;
        PercentBarIconCautionDecor = this.GetGraphicalUiElementByName("PercentBarIconCautionDecor") as GumFormsSample.Components.PercentBarIconRuntime;
        ControlsContainer = this.GetGraphicalUiElementByName("ControlsContainer") as global::Gum.GueDeriving.ContainerRuntime;
        LabelInstance = this.GetGraphicalUiElementByName("LabelInstance") as GumFormsSample.Components.LabelRuntime;
        CheckBoxInstance = this.GetGraphicalUiElementByName("CheckBoxInstance") as GumFormsSample.Components.CheckBoxRuntime;
        RadioButtonInstance = this.GetGraphicalUiElementByName("RadioButtonInstance") as GumFormsSample.Components.RadioButtonRuntime;
        ComboBoxInstance = this.GetGraphicalUiElementByName("ComboBoxInstance") as GumFormsSample.Components.ComboBoxRuntime;
        ListBoxInstance = this.GetGraphicalUiElementByName("ListBoxInstance") as GumFormsSample.Components.ListBoxRuntime;
        SliderInstance = this.GetGraphicalUiElementByName("SliderInstance") as GumFormsSample.Components.SliderRuntime;
        TextBoxInstance = this.GetGraphicalUiElementByName("TextBoxInstance") as GumFormsSample.Components.TextBoxRuntime;
        PasswordBoxInstance = this.GetGraphicalUiElementByName("PasswordBoxInstance") as GumFormsSample.Components.PasswordBoxRuntime;
        DividerVerticalInstance = this.GetGraphicalUiElementByName("DividerVerticalInstance") as GumFormsSample.Components.DividerVerticalRuntime;
        DividerHorizontalInstance = this.GetGraphicalUiElementByName("DividerHorizontalInstance") as GumFormsSample.Components.DividerHorizontalRuntime;
        IconInstance = this.GetGraphicalUiElementByName("IconInstance") as GumFormsSample.Components.IconRuntime;
        CautionLinesInstance = this.GetGraphicalUiElementByName("CautionLinesInstance") as GumFormsSample.Components.CautionLinesRuntime;
        VerticalLinesInstance = this.GetGraphicalUiElementByName("VerticalLinesInstance") as GumFormsSample.Components.VerticalLinesRuntime;
        ColorContainer = this.GetGraphicalUiElementByName("ColorContainer") as global::Gum.GueDeriving.ContainerRuntime;
        TextBlack = this.GetGraphicalUiElementByName("TextBlack") as global::Gum.GueDeriving.TextRuntime;
        TextDarkGray = this.GetGraphicalUiElementByName("TextDarkGray") as global::Gum.GueDeriving.TextRuntime;
        TextGray = this.GetGraphicalUiElementByName("TextGray") as global::Gum.GueDeriving.TextRuntime;
        TextLightGray = this.GetGraphicalUiElementByName("TextLightGray") as global::Gum.GueDeriving.TextRuntime;
        TextWhite = this.GetGraphicalUiElementByName("TextWhite") as global::Gum.GueDeriving.TextRuntime;
        TextPrimaryDark = this.GetGraphicalUiElementByName("TextPrimaryDark") as global::Gum.GueDeriving.TextRuntime;
        TextPrimary = this.GetGraphicalUiElementByName("TextPrimary") as global::Gum.GueDeriving.TextRuntime;
        TextPrimaryLight = this.GetGraphicalUiElementByName("TextPrimaryLight") as global::Gum.GueDeriving.TextRuntime;
        TextAccent = this.GetGraphicalUiElementByName("TextAccent") as global::Gum.GueDeriving.TextRuntime;
        TextSuccess = this.GetGraphicalUiElementByName("TextSuccess") as global::Gum.GueDeriving.TextRuntime;
        TextWarning = this.GetGraphicalUiElementByName("TextWarning") as global::Gum.GueDeriving.TextRuntime;
        TextWarning1 = this.GetGraphicalUiElementByName("TextWarning1") as global::Gum.GueDeriving.TextRuntime;
        KeyboardInstance = this.GetGraphicalUiElementByName("KeyboardInstance") as GumFormsSample.Components.KeyboardRuntime;
        KeyboardContainer = this.GetGraphicalUiElementByName("KeyboardContainer") as global::Gum.GueDeriving.ContainerRuntime;
        TreeViewInstance = this.GetGraphicalUiElementByName("TreeViewInstance") as GumFormsSample.Components.TreeViewRuntime;
        DialogBoxInstance = this.GetGraphicalUiElementByName("DialogBoxInstance") as GumFormsSample.Components.DialogBoxRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
