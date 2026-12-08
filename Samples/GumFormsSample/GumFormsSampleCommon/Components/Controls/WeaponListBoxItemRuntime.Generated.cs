//Code for Controls/WeaponListBoxItem (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace GumFormsSample.Components;
[global::Gum.DataTypes.GumElement("Controls/WeaponListBoxItem")]
partial class WeaponListBoxItemRuntime : ContainerRuntime
{
    #if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE
    [global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    #else
    [global::System.Runtime.CompilerServices.ModuleInitializer]
    #endif
    public static void RegisterRuntimeType()
    {
        global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType("Controls/WeaponListBoxItem", typeof(WeaponListBoxItemRuntime));
    }
    public global::Gum.Forms.Controls.ListBoxItem FormsControl => FormsControlAsObject as global::Gum.Forms.Controls.ListBoxItem;
    private bool _tryCreateFormsObject = true;
    public enum ListBoxItemCategory
    {
        Enabled,
        Highlighted,
        Selected,
        Focused,
    }

    ListBoxItemCategory? _listBoxItemCategoryState;
    public ListBoxItemCategory? ListBoxItemCategoryState
    {
        get => _listBoxItemCategoryState;
        set
        {
            _listBoxItemCategoryState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case ListBoxItemCategory.Enabled: stateName = @"Enabled"; break;
                    case ListBoxItemCategory.Highlighted: stateName = @"Highlighted"; break;
                    case ListBoxItemCategory.Selected: stateName = @"Selected"; break;
                    case ListBoxItemCategory.Focused: stateName = @"Focused"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Categories.ContainsKey("ListBoxItemCategory"))
                {
                    this.ApplyState("ListBoxItemCategory", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Tag).Categories.FirstOrDefault(item => item.Name == "ListBoxItemCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.ApplyState(state);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime NameTextInstance { get; protected set; }
    public TextRuntime DamageTextInstance { get; protected set; }
    public TextRuntime DurabilityTextInstance { get; protected set; }
    public TextRuntime LevelTextInstance { get; protected set; }
    public NineSliceRuntime FocusedIndicator { get; protected set; }

    public string ListItemDisplayText
    {
        get => NameTextInstance.Text;
        set => NameTextInstance.Text = value;
    }

    public WeaponListBoxItemRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true)
    {
        _tryCreateFormsObject = tryCreateFormsObject;
        if(fullInstantiation)
        {
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/WeaponListBoxItem");
            element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);
        }



    }
    public override void AfterFullCreation()
    {
        if (FormsControl == null && _tryCreateFormsObject)
        {
            FormsControlAsObject = new global::Gum.Forms.Controls.ListBoxItem(this);
        }
        Background = this.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        NameTextInstance = this.GetGraphicalUiElementByName("NameTextInstance") as global::Gum.GueDeriving.TextRuntime;
        DamageTextInstance = this.GetGraphicalUiElementByName("DamageTextInstance") as global::Gum.GueDeriving.TextRuntime;
        DurabilityTextInstance = this.GetGraphicalUiElementByName("DurabilityTextInstance") as global::Gum.GueDeriving.TextRuntime;
        LevelTextInstance = this.GetGraphicalUiElementByName("LevelTextInstance") as global::Gum.GueDeriving.TextRuntime;
        FocusedIndicator = this.GetGraphicalUiElementByName("FocusedIndicator") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
