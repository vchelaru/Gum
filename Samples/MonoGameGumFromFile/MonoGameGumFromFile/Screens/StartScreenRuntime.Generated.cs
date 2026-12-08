//Code for StartScreen
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGumFromFile.Components;
using RenderingLibrary.Graphics;
using System.Linq;
namespace MonoGameGumFromFile.Screens;
[global::Gum.DataTypes.GumElement("StartScreen")]
partial class StartScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("StartScreen", typeof(StartScreenRuntime));
    }
    public TextRuntime TextInstance { get; protected set; }
    public TextRuntime TextInstance1 { get; protected set; }
    public TextRuntime TextInstance2 { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance { get; protected set; }
    public CircleRuntime CircleInstance { get; protected set; }
    public ContainerRuntime ContainerInstance { get; protected set; }
    public TextRuntime TextInstance3 { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance1 { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance2 { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance3 { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance4 { get; protected set; }
    public TextRuntime TextInstance7 { get; protected set; }
    public TextRuntime TextInstance11 { get; protected set; }
    public SpriteRuntime SpriteInstance1 { get; protected set; }
    public SpriteRuntime SpriteInstance2 { get; protected set; }
    public SpriteRuntime AnimatedSprite { get; protected set; }
    public TextRuntime TextInstance10 { get; protected set; }
    public TextRuntime TextInstance8 { get; protected set; }
    public NineSliceRuntime NineSliceInstance { get; protected set; }
    public TextRuntime TextInstance4 { get; protected set; }
    public PolygonRuntime PolygonInstance { get; protected set; }
    public TextRuntime TextInstance5 { get; protected set; }
    public RectangleRuntime RectangleInstance { get; protected set; }
    public TextRuntime TextInstance6 { get; protected set; }
    public SpriteRuntime SpriteInstance { get; protected set; }
    public ContainerRuntime ContainerInstance1 { get; protected set; }
    public TextRuntime TextInstance9 { get; protected set; }
    public ComponentWithExposedVariableRuntime ComponentWithExposedVariableInstance { get; protected set; }

    public StartScreenRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("StartScreen");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        TextInstance = this.GetGraphicalUiElementByName("TextInstance") as global::Gum.GueDeriving.TextRuntime;
        TextInstance1 = this.GetGraphicalUiElementByName("TextInstance1") as global::Gum.GueDeriving.TextRuntime;
        TextInstance2 = this.GetGraphicalUiElementByName("TextInstance2") as global::Gum.GueDeriving.TextRuntime;
        ColoredRectangleInstance = this.GetGraphicalUiElementByName("ColoredRectangleInstance") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        CircleInstance = this.GetGraphicalUiElementByName("CircleInstance") as global::Gum.GueDeriving.CircleRuntime;
        ContainerInstance = this.GetGraphicalUiElementByName("ContainerInstance") as global::Gum.GueDeriving.ContainerRuntime;
        TextInstance3 = this.GetGraphicalUiElementByName("TextInstance3") as global::Gum.GueDeriving.TextRuntime;
        ColoredRectangleInstance1 = this.GetGraphicalUiElementByName("ColoredRectangleInstance1") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        ColoredRectangleInstance2 = this.GetGraphicalUiElementByName("ColoredRectangleInstance2") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        ColoredRectangleInstance3 = this.GetGraphicalUiElementByName("ColoredRectangleInstance3") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        ColoredRectangleInstance4 = this.GetGraphicalUiElementByName("ColoredRectangleInstance4") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        TextInstance7 = this.GetGraphicalUiElementByName("TextInstance7") as global::Gum.GueDeriving.TextRuntime;
        TextInstance11 = this.GetGraphicalUiElementByName("TextInstance11") as global::Gum.GueDeriving.TextRuntime;
        SpriteInstance1 = this.GetGraphicalUiElementByName("SpriteInstance1") as global::Gum.GueDeriving.SpriteRuntime;
        SpriteInstance2 = this.GetGraphicalUiElementByName("SpriteInstance2") as global::Gum.GueDeriving.SpriteRuntime;
        AnimatedSprite = this.GetGraphicalUiElementByName("AnimatedSprite") as global::Gum.GueDeriving.SpriteRuntime;
        TextInstance10 = this.GetGraphicalUiElementByName("TextInstance10") as global::Gum.GueDeriving.TextRuntime;
        TextInstance8 = this.GetGraphicalUiElementByName("TextInstance8") as global::Gum.GueDeriving.TextRuntime;
        NineSliceInstance = this.GetGraphicalUiElementByName("NineSliceInstance") as global::Gum.GueDeriving.NineSliceRuntime;
        TextInstance4 = this.GetGraphicalUiElementByName("TextInstance4") as global::Gum.GueDeriving.TextRuntime;
        PolygonInstance = this.GetGraphicalUiElementByName("PolygonInstance") as global::Gum.GueDeriving.PolygonRuntime;
        TextInstance5 = this.GetGraphicalUiElementByName("TextInstance5") as global::Gum.GueDeriving.TextRuntime;
        RectangleInstance = this.GetGraphicalUiElementByName("RectangleInstance") as global::Gum.GueDeriving.RectangleRuntime;
        TextInstance6 = this.GetGraphicalUiElementByName("TextInstance6") as global::Gum.GueDeriving.TextRuntime;
        SpriteInstance = this.GetGraphicalUiElementByName("SpriteInstance") as global::Gum.GueDeriving.SpriteRuntime;
        ContainerInstance1 = this.GetGraphicalUiElementByName("ContainerInstance1") as global::Gum.GueDeriving.ContainerRuntime;
        TextInstance9 = this.GetGraphicalUiElementByName("TextInstance9") as global::Gum.GueDeriving.TextRuntime;
        ComponentWithExposedVariableInstance = this.GetGraphicalUiElementByName("ComponentWithExposedVariableInstance") as MonoGameGumFromFile.Components.ComponentWithExposedVariableRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
