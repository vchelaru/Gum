//Code for AnimatedComponent (Container)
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
namespace CodeGenProject.Components;
[global::Gum.DataTypes.GumElement("AnimatedComponent")]
partial class AnimatedComponent : global::Gum.Forms.Controls.FrameworkElement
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
            var element = ObjectFinder.Self.GetRequiredElementSave("AnimatedComponent");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new AnimatedComponent(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(AnimatedComponent)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("AnimatedComponent", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum AnimationCategory
    {
        State1,
        State2,
    }

    public AnimationCategory? AnimationCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("AnimationCategory"))
            {
                case @"State1": return AnimationCategory.State1;
                case @"State2": return AnimationCategory.State2;
                default: return null;
            }
        }
        set
        {
            if(value != null)
            {
                string stateName;
                switch (value.Value)
                {
                    case AnimationCategory.State1: stateName = @"State1"; break;
                    case AnimationCategory.State2: stateName = @"State2"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("AnimationCategory"))
                {
                    this.Visual.ApplyState("AnimationCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Visual.Tag, @"AnimationCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            this.Visual.RecordAppliedState("AnimationCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }


    #region Animation Fields
    public AnimationRuntime Animation1 {get; protected set;}
    #endregion
    public AnimatedComponent(InteractiveGue visual) : base(visual)
    {
    }
    public AnimatedComponent()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        Animation1 = this.Visual.GetAnimation("Animation1");
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    partial void CustomInitialize();
}
