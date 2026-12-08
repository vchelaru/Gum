//Code for ParentChildScreen
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
[global::Gum.DataTypes.GumElement("ParentChildScreen")]
partial class ParentChildScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("ParentChildScreen", typeof(ParentChildScreenRuntime));
    }
    public ColoredRectangleRuntime OuterRectangle { get; protected set; }
    public ColoredRectangleRuntime TopLeft { get; protected set; }

    public ParentChildScreenRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("ParentChildScreen");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        OuterRectangle = this.GetGraphicalUiElementByName("OuterRectangle") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        TopLeft = this.GetGraphicalUiElementByName("TopLeft") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
