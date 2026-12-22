//Code for Controls/Keyboard (Container)
using CodeGen_MonoGameForms_Localization_ByReference.Components.Controls;
using CodeGen_MonoGameForms_Localization_ByReference.Components.Elements;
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
namespace CodeGen_MonoGameForms_Localization_ByReference.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/Keyboard")]
partial class Keyboard : global::Gum.Forms.Controls.FrameworkElement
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/Keyboard");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new Keyboard(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(Keyboard)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/Keyboard", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum CursorMoveCategory
    {
        LeftRightMoveSupported,
        NoMovement,
    }

    public CursorMoveCategory? CursorMoveCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("CursorMoveCategory"))
            {
                case @"LeftRightMoveSupported": return CursorMoveCategory.LeftRightMoveSupported;
                case @"NoMovement": return CursorMoveCategory.NoMovement;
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
                    case CursorMoveCategory.LeftRightMoveSupported: stateName = @"LeftRightMoveSupported"; break;
                    case CursorMoveCategory.NoMovement: stateName = @"NoMovement"; break;
                    default: throw new global::System.ArgumentOutOfRangeException(nameof(value));
                }
                if(Visual.Categories.ContainsKey("CursorMoveCategory"))
                {
                    this.Visual.ApplyState("CursorMoveCategory", stateName);
                }
                else
                {
                    var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively((global::Gum.DataTypes.ElementSave)this.Visual.Tag, @"CursorMoveCategory");
                    foreach (var state in category.States)
                    {
                        if (state.Name == stateName)
                        {
                            this.Visual.ApplyState(state);
                            this.Visual.RecordAppliedState("CursorMoveCategory", stateName);
                            break;
                        }
                    }
                }
            }
        }
    }
    public ContainerRuntime Row1Keys { get; protected set; }
    public ContainerRuntime AllRows { get; protected set; }
    public KeyboardKey Key1 { get; protected set; }
    public KeyboardKey KeyQ { get; protected set; }
    public KeyboardKey KeyA { get; protected set; }
    public KeyboardKey KeyZ { get; protected set; }
    public KeyboardKey KeyParenLeft { get; protected set; }
    public KeyboardKey KeyW { get; protected set; }
    public KeyboardKey KeyS { get; protected set; }
    public KeyboardKey KeyX { get; protected set; }
    public KeyboardKey KeyParenRight { get; protected set; }
    public KeyboardKey KeyE { get; protected set; }
    public KeyboardKey KeyD { get; protected set; }
    public KeyboardKey KeyC { get; protected set; }
    public KeyboardKey KeySpace { get; protected set; }
    public KeyboardKey KeyR { get; protected set; }
    public KeyboardKey KeyF { get; protected set; }
    public KeyboardKey KeyV { get; protected set; }
    public KeyboardKey KeyT { get; protected set; }
    public KeyboardKey KeyG { get; protected set; }
    public KeyboardKey KeyB { get; protected set; }
    public KeyboardKey KeyY { get; protected set; }
    public KeyboardKey KeyH { get; protected set; }
    public KeyboardKey KeyN { get; protected set; }
    public KeyboardKey KeyU { get; protected set; }
    public KeyboardKey KeyJ { get; protected set; }
    public KeyboardKey KeyM { get; protected set; }
    public KeyboardKey KeyI { get; protected set; }
    public KeyboardKey KeyK { get; protected set; }
    public KeyboardKey KeyComma { get; protected set; }
    public KeyboardKey KeyQuestion { get; protected set; }
    public KeyboardKey KeyO { get; protected set; }
    public KeyboardKey KeyL { get; protected set; }
    public KeyboardKey KeyPeriod { get; protected set; }
    public KeyboardKey KeyBang { get; protected set; }
    public KeyboardKey KeyP { get; protected set; }
    public KeyboardKey KeyUnderscore { get; protected set; }
    public KeyboardKey KeyHyphen { get; protected set; }
    public KeyboardKey KeyAmpersand { get; protected set; }
    public KeyboardKey Key2 { get; protected set; }
    public KeyboardKey Key3 { get; protected set; }
    public KeyboardKey Key4 { get; protected set; }
    public KeyboardKey Key5 { get; protected set; }
    public KeyboardKey Key6 { get; protected set; }
    public KeyboardKey Key7 { get; protected set; }
    public KeyboardKey Key8 { get; protected set; }
    public KeyboardKey Key9 { get; protected set; }
    public KeyboardKey Key0 { get; protected set; }
    public ContainerRuntime Row2Keys { get; protected set; }
    public ContainerRuntime Row3Keys { get; protected set; }
    public ContainerRuntime Row4Keys { get; protected set; }
    public ContainerRuntime Row5Keys { get; protected set; }
    public KeyboardKey KeyBackspace { get; protected set; }
    public KeyboardKey KeyReturn { get; protected set; }
    public KeyboardKey KeyLeft { get; protected set; }
    public KeyboardKey KeyRight { get; protected set; }
    public RectangleRuntime HighlightRectangle { get; protected set; }
    public Icon IconInstance { get; protected set; }
    public Icon IconInstance1 { get; protected set; }
    public Icon IconInstance2 { get; protected set; }
    public Icon IconInstance3 { get; protected set; }

    public Keyboard(InteractiveGue visual) : base(visual)
    {
    }
    public Keyboard()
    {



    }
    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();
        Row1Keys = this.Visual?.GetGraphicalUiElementByName("Row1Keys") as global::Gum.GueDeriving.ContainerRuntime;
        AllRows = this.Visual?.GetGraphicalUiElementByName("AllRows") as global::Gum.GueDeriving.ContainerRuntime;
        Key1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key1");
        KeyQ = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyQ");
        KeyA = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyA");
        KeyZ = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyZ");
        KeyParenLeft = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyParenLeft");
        KeyW = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyW");
        KeyS = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyS");
        KeyX = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyX");
        KeyParenRight = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyParenRight");
        KeyE = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyE");
        KeyD = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyD");
        KeyC = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyC");
        KeySpace = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeySpace");
        KeyR = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyR");
        KeyF = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyF");
        KeyV = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyV");
        KeyT = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyT");
        KeyG = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyG");
        KeyB = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyB");
        KeyY = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyY");
        KeyH = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyH");
        KeyN = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyN");
        KeyU = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyU");
        KeyJ = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyJ");
        KeyM = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyM");
        KeyI = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyI");
        KeyK = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyK");
        KeyComma = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyComma");
        KeyQuestion = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyQuestion");
        KeyO = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyO");
        KeyL = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyL");
        KeyPeriod = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyPeriod");
        KeyBang = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyBang");
        KeyP = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyP");
        KeyUnderscore = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyUnderscore");
        KeyHyphen = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyHyphen");
        KeyAmpersand = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyAmpersand");
        Key2 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key2");
        Key3 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key3");
        Key4 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key4");
        Key5 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key5");
        Key6 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key6");
        Key7 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key7");
        Key8 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key8");
        Key9 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key9");
        Key0 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"Key0");
        Row2Keys = this.Visual?.GetGraphicalUiElementByName("Row2Keys") as global::Gum.GueDeriving.ContainerRuntime;
        Row3Keys = this.Visual?.GetGraphicalUiElementByName("Row3Keys") as global::Gum.GueDeriving.ContainerRuntime;
        Row4Keys = this.Visual?.GetGraphicalUiElementByName("Row4Keys") as global::Gum.GueDeriving.ContainerRuntime;
        Row5Keys = this.Visual?.GetGraphicalUiElementByName("Row5Keys") as global::Gum.GueDeriving.ContainerRuntime;
        KeyBackspace = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyBackspace");
        KeyReturn = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyReturn");
        KeyLeft = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyLeft");
        KeyRight = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<KeyboardKey>(this.Visual,"KeyRight");
        HighlightRectangle = this.Visual?.GetGraphicalUiElementByName("HighlightRectangle") as global::Gum.GueDeriving.RectangleRuntime;
        IconInstance = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"IconInstance");
        IconInstance1 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"IconInstance1");
        IconInstance2 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"IconInstance2");
        IconInstance3 = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"IconInstance3");
        CustomInitialize();
    }
    //Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code
    public void ApplyLocalization()
    {
    }
    partial void CustomInitialize();
}
