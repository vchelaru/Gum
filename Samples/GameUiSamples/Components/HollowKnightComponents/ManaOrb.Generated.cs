//Code for HollowKnightComponents/ManaOrb (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace GameUiSamples.Components;
[global::Gum.DataTypes.GumElement("HollowKnightComponents/ManaOrb")]
partial class ManaOrb : global::Gum.Forms.Controls.FrameworkElement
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
            var element = ObjectFinder.Self.GetRequiredElementSave("HollowKnightComponents/ManaOrb");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new ManaOrb(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(ManaOrb)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("HollowKnightComponents/ManaOrb", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum FullEmptyCategory
    {
        Full,
        Empty,
    }

    FullEmptyCategory? _fullEmptyCategoryState;
    public FullEmptyCategory? FullEmptyCategoryState
    {
        get => _fullEmptyCategoryState;
        set
        {
            _fullEmptyCategoryState = value;
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case FullEmptyCategory.Full: stateName = @"Full"; break;
                    case FullEmptyCategory.Empty: stateName = @"Empty"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("FullEmptyCategory"))
                {
                    this.Visual.ApplyState("FullEmptyCategory", stateName);
                }
                else
                {
                    var category = ((global::Gum.DataTypes.ElementSave)this.Visual.Tag).Categories.FirstOrDefault(item => item.Name == "FullEmptyCategory");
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
    public SpriteRuntime OrbBackground { get; protected set; }
    public ContainerRuntime RenderTargetContainer { get; protected set; }
    public SpriteRuntime WaveTop { get; protected set; }
    public SpriteRuntime WaveMaskSprite { get; protected set; }
    public ColoredRectangleRuntime ColoredRectangleInstance { get; protected set; }

    public ManaOrb(InteractiveGue visual) : base(visual)
    {
    }
    public ManaOrb()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        OrbBackground = this.Visual?.GetGraphicalUiElementByName("OrbBackground") as global::Gum.GueDeriving.SpriteRuntime;
        RenderTargetContainer = this.Visual?.GetGraphicalUiElementByName("RenderTargetContainer") as global::Gum.GueDeriving.ContainerRuntime;
        WaveTop = this.Visual?.GetGraphicalUiElementByName("WaveTop") as global::Gum.GueDeriving.SpriteRuntime;
        WaveMaskSprite = this.Visual?.GetGraphicalUiElementByName("WaveMaskSprite") as global::Gum.GueDeriving.SpriteRuntime;
        ColoredRectangleInstance = this.Visual?.GetGraphicalUiElementByName("ColoredRectangleInstance") as global::Gum.GueDeriving.ColoredRectangleRuntime;
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
