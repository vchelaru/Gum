//Code for ZoomLayerScreen
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
[global::Gum.DataTypes.GumElement("ZoomLayerScreen")]
partial class ZoomLayerScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("ZoomLayerScreen", typeof(ZoomLayerScreenRuntime));
    }
    public ColoredRectangleRuntime Unlayered { get; protected set; }
    public ColoredRectangleRuntime Layered { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public TextRuntime TextInstance1 { get; protected set; }
    public CircleRuntime CircleInstance { get; protected set; }
    public CircleRuntime CircleInstance1 { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance1 { get; protected set; }
    public NineSliceRuntime NineSliceInstance { get; protected set; }
    public NineSliceRuntime NineSliceInstance1 { get; protected set; }
    public PolygonRuntime PolygonInstance { get; protected set; }
    public PolygonRuntime PolygonInstance1 { get; protected set; }
    public SpriteRuntime SpriteInstance { get; protected set; }
    public SpriteRuntime SpriteInstance1 { get; protected set; }

    public ZoomLayerScreenRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("ZoomLayerScreen");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        Unlayered = this.GetGraphicalUiElementByName("Unlayered") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        Layered = this.GetGraphicalUiElementByName("Layered") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        TextInstance = this.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        TextInstance1 = this.GetGraphicalUiElementByName("TextInstance1") as global::Gum.GueDeriving.TextRuntime;
        CircleInstance = this.GetGraphicalUiElementByName("CircleInstance") as global::Gum.GueDeriving.CircleRuntime;
        CircleInstance1 = this.GetGraphicalUiElementByName("CircleInstance1") as global::Gum.GueDeriving.CircleRuntime;
        ColoredRectangleInstance = this.GetGraphicalUiElementByName("ColoredRectangleInstance") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        ColoredRectangleInstance1 = this.GetGraphicalUiElementByName("ColoredRectangleInstance1") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        NineSliceInstance = this.GetGraphicalUiElementByName("NineSliceInstance") as global::Gum.GueDeriving.NineSliceRuntime;
        NineSliceInstance1 = this.GetGraphicalUiElementByName("NineSliceInstance1") as global::Gum.GueDeriving.NineSliceRuntime;
        PolygonInstance = this.GetGraphicalUiElementByName("PolygonInstance") as global::Gum.GueDeriving.PolygonRuntime;
        PolygonInstance1 = this.GetGraphicalUiElementByName("PolygonInstance1") as global::Gum.GueDeriving.PolygonRuntime;
        SpriteInstance = this.GetGraphicalUiElementByName("SpriteInstance") as global::Gum.GueDeriving.SpriteRuntime;
        SpriteInstance1 = this.GetGraphicalUiElementByName("SpriteInstance1") as global::Gum.GueDeriving.SpriteRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
