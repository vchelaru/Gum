//Code for TextScreen
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
[global::Gum.DataTypes.GumElement("TextScreen")]
partial class TextScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("TextScreen", typeof(TextScreenRuntime));
    }
    public TextRuntime NormalText { get; protected set; }
    public TextRuntime NormalText3 { get; protected set; }
    public TextRuntime NormalText2 { get; protected set; }
    public TextRuntime DifferentFontAndSize { get; protected set; }
    public TextRuntime ToggleFontSizes { get; protected set; }
    public TextRuntime NormalText1 { get; protected set; }
    public ContainerRuntime ContainerInstance { get; protected set; }

    public TextScreenRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("TextScreen");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        NormalText = this.GetGraphicalUiElementByName("NormalText") as global::Gum.GueDeriving.TextRuntime;
        NormalText3 = this.GetGraphicalUiElementByName("NormalText3") as global::Gum.GueDeriving.TextRuntime;
        NormalText2 = this.GetGraphicalUiElementByName("NormalText2") as global::Gum.GueDeriving.TextRuntime;
        DifferentFontAndSize = this.GetGraphicalUiElementByName("DifferentFontAndSize") as global::Gum.GueDeriving.TextRuntime;
        ToggleFontSizes = this.GetGraphicalUiElementByName("ToggleFontSizes") as global::Gum.GueDeriving.TextRuntime;
        NormalText1 = this.GetGraphicalUiElementByName("NormalText1") as global::Gum.GueDeriving.TextRuntime;
        ContainerInstance = this.GetGraphicalUiElementByName("ContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
