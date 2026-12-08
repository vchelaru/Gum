//Code for HyTaleComponents/HyTaleItemSlot (Container)
using GameUiSamples.Components;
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
namespace GameUiSamples.Components;
[global::Gum.DataTypes.GumElement("HyTaleComponents/HyTaleItemSlot")]
partial class HyTaleItemSlot : global::Gum.Forms.Controls.FrameworkElement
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
            var element = ObjectFinder.Self.GetRequiredElementSave("HyTaleComponents/HyTaleItemSlot");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new HyTaleItemSlot(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(HyTaleItemSlot)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("HyTaleComponents/HyTaleItemSlot", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum HasItem
    {
        True,
        False,
    }
    public enum HasDamage
    {
        True,
        False,
    }
    public enum HasMoreThanOne
    {
        True,
        False,
    }
    public enum IsHotBarItem
    {
        True,
        False,
    }

    HasItem? _hasItemState;
    public HasItem? HasItemState
    {
        get => _hasItemState;
        set
        {
            _hasItemState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case HasItem.True: stateName = @"True"; break;
                    case HasItem.False: stateName = @"False"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("HasItem"))
                {
                    this.Visual.ApplyState("HasItem", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Visual.Tag).Categories.FirstOrDefault(item => item.Name == "HasItem");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            break;
                        }
                    }
                }
            }
        }
    }

    HasDamage? _hasDamageState;
    public HasDamage? HasDamageState
    {
        get => _hasDamageState;
        set
        {
            _hasDamageState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case HasDamage.True: stateName = @"True"; break;
                    case HasDamage.False: stateName = @"False"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("HasDamage"))
                {
                    this.Visual.ApplyState("HasDamage", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Visual.Tag).Categories.FirstOrDefault(item => item.Name == "HasDamage");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            break;
                        }
                    }
                }
            }
        }
    }

    HasMoreThanOne? _hasMoreThanOneState;
    public HasMoreThanOne? HasMoreThanOneState
    {
        get => _hasMoreThanOneState;
        set
        {
            _hasMoreThanOneState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case HasMoreThanOne.True: stateName = @"True"; break;
                    case HasMoreThanOne.False: stateName = @"False"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("HasMoreThanOne"))
                {
                    this.Visual.ApplyState("HasMoreThanOne", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Visual.Tag).Categories.FirstOrDefault(item => item.Name == "HasMoreThanOne");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            break;
                        }
                    }
                }
            }
        }
    }

    IsHotBarItem? _isHotBarItemState;
    public IsHotBarItem? IsHotBarItemState
    {
        get => _isHotBarItemState;
        set
        {
            _isHotBarItemState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case IsHotBarItem.True: stateName = @"True"; break;
                    case IsHotBarItem.False: stateName = @"False"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("IsHotBarItem"))
                {
                    this.Visual.ApplyState("IsHotBarItem", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Visual.Tag).Categories.FirstOrDefault(item => item.Name == "IsHotBarItem");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            break;
                        }
                    }
                }
            }
        }
    }
    public NineSliceRuntime HyTaleItemSlotBackground { get; protected set; }
    public HyTaleItemIcon HyTaleItemIconInstance { get; protected set; }
    public HyTaleSlotNumber HotBarSlotNumberInstance { get; protected set; }
    public HyTaleDurabilityBar HyTaleDurabilityBarInstance { get; protected set; }
    public TextRuntime QuantityValueText { get; protected set; }
    public NineSliceRuntime HighlightNineSlice { get; protected set; }

    private string _itemName;
    public string ItemName
    {
        get => _itemName;
        set
        {
            _itemName = value;
            OnPropertyChanged();
        }
    }
    public bool IsHighlighted
    {
        get => HighlightNineSlice.Visible;
        set => HighlightNineSlice.Visible = value;
    }

    public string HotBarSlotNumber
    {
        get => HotBarSlotNumberInstance.Text;
        set => HotBarSlotNumberInstance.Text = value;
    }

    public float DurabilityRatio
    {
        get => HyTaleDurabilityBarInstance.DurabilityRatioValue;
        set => HyTaleDurabilityBarInstance.DurabilityRatioValue = value;
    }

    public int ItemStartX
    {
        get => HyTaleItemIconInstance.ItemStartX;
        set => HyTaleItemIconInstance.ItemStartX = value;
    }

    public int ItemStartY
    {
        get => HyTaleItemIconInstance.ItemStartY;
        set => HyTaleItemIconInstance.ItemStartY = value;
    }

    public string Quantity
    {
        get => QuantityValueText.Text;
        set => QuantityValueText.Text = value;
    }

    public HyTaleItemSlot(InteractiveGue visual) : base(visual)
    {
    }
    public HyTaleItemSlot()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        HyTaleItemSlotBackground = this.Visual?.GetGraphicalUiElementByName("HyTaleItemSlotBackground") as global::Gum.GueDeriving.NineSliceRuntime;
        HyTaleItemIconInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<HyTaleItemIcon>(this.Visual,"HyTaleItemIconInstance");
        HotBarSlotNumberInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<HyTaleSlotNumber>(this.Visual,"HotBarSlotNumberInstance");
        HyTaleDurabilityBarInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<HyTaleDurabilityBar>(this.Visual,"HyTaleDurabilityBarInstance");
        QuantityValueText = this.Visual?.GetGraphicalUiElementByName("QuantityValueText") as global::Gum.GueDeriving.TextRuntime;
        HighlightNineSlice = this.Visual?.GetGraphicalUiElementByName("HighlightNineSlice") as global::Gum.GueDeriving.NineSliceRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
