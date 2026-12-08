//Code for MainMenu
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
[global::Gum.DataTypes.GumElement("MainMenu")]
partial class MainMenuRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("MainMenu", typeof(MainMenuRuntime));
    }
    public ListBoxRuntime ListBoxInstance { get; protected set; }
    public LabelRuntime InventoryLabel { get; protected set; }
    public LabelRuntime NotEnoughMoney { get; protected set; }
    public ButtonStandardRuntime BuyButton { get; protected set; }
    public LabelRuntime MoneyDisplay { get; protected set; }
    public ButtonStandardRuntime AddMoneyButton { get; protected set; }

    public MainMenuRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("MainMenu");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        ListBoxInstance = this.GetGraphicalUiElementByName("ListBoxInstance") as ListBoxRuntime;
        InventoryLabel = this.GetGraphicalUiElementByName("InventoryLabel") as LabelRuntime;
        NotEnoughMoney = this.GetGraphicalUiElementByName("NotEnoughMoney") as LabelRuntime;
        BuyButton = this.GetGraphicalUiElementByName("BuyButton") as ButtonStandardRuntime;
        MoneyDisplay = this.GetGraphicalUiElementByName("MoneyDisplay") as LabelRuntime;
        AddMoneyButton = this.GetGraphicalUiElementByName("AddMoneyButton") as ButtonStandardRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
