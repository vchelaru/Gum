//Code for OffsetLayerScreen
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
[global::Gum.DataTypes.GumElement("OffsetLayerScreen")]
partial class OffsetLayerScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("OffsetLayerScreen", typeof(OffsetLayerScreenRuntime));
    }
    public TextRuntime UnlayeredText { get; protected set; }
    public TextRuntime LayeredText { get; protected set; }

    public OffsetLayerScreenRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("OffsetLayerScreen");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        UnlayeredText = this.GetGraphicalUiElementByName("UnlayeredText") as global::Gum.GueDeriving.TextRuntime;
        LayeredText = this.GetGraphicalUiElementByName("LayeredText") as global::Gum.GueDeriving.TextRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
