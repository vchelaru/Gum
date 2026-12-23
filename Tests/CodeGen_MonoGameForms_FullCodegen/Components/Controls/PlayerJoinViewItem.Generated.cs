//Code for Controls/PlayerJoinViewItem (Container)
using CodeGen_MonoGameForms_FullCodegen.Components.Elements;
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGameForms_FullCodegen.Components.Controls;
[global::Gum.DataTypes.GumElement("Controls/PlayerJoinViewItem")]
partial class PlayerJoinViewItem : global::Gum.Forms.Controls.FrameworkElement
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
            var element = ObjectFinder.Self.GetRequiredElementSave("Controls/PlayerJoinViewItem");
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new PlayerJoinViewItem(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(PlayerJoinViewItem)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Controls/PlayerJoinViewItem", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public enum PlayerJoinCategory
    {
        NotConnected,
        Connected,
        ConnectedAndJoined,
    }
    public enum PlayerIndexCategory
    {
        Player1,
        Player2,
        Player3,
        Player4,
    }
    public enum GamepadLayoutCategory
    {
        Unknown,
        Keyboard,
        NES,
        SuperNintendo,
        Nintendo64,
        GameCube,
        SwitchPro,
        Genesis,
        Xbox360,
        PlayStationDualShock,
    }

    public PlayerJoinCategory? PlayerJoinCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("PlayerJoinCategory"))
            {
                case @"NotConnected": return PlayerJoinCategory.NotConnected;
                case @"Connected": return PlayerJoinCategory.Connected;
                case @"ConnectedAndJoined": return PlayerJoinCategory.ConnectedAndJoined;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case PlayerJoinCategory.NotConnected:
                    this.Visual.RecordAppliedState("PlayerJoinCategory", @"NotConnected");
                    this.Background.SetProperty("ColorCategoryState", "Gray");
                    this.ControllerDisplayNameTextInstance.Visible = false;
                    break;
                case PlayerJoinCategory.Connected:
                    this.Visual.RecordAppliedState("PlayerJoinCategory", @"Connected");
                    this.Background.SetProperty("ColorCategoryState", "Primary");
                    this.ControllerDisplayNameTextInstance.Visible = true;
                    break;
                case PlayerJoinCategory.ConnectedAndJoined:
                    this.Visual.RecordAppliedState("PlayerJoinCategory", @"ConnectedAndJoined");
                    this.Background.SetProperty("ColorCategoryState", "Success");
                    this.ControllerDisplayNameTextInstance.Visible = true;
                    break;
            }
        }
    }

    public PlayerIndexCategory? PlayerIndexCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("PlayerIndexCategory"))
            {
                case @"Player1": return PlayerIndexCategory.Player1;
                case @"Player2": return PlayerIndexCategory.Player2;
                case @"Player3": return PlayerIndexCategory.Player3;
                case @"Player4": return PlayerIndexCategory.Player4;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case PlayerIndexCategory.Player1:
                    this.Visual.RecordAppliedState("PlayerIndexCategory", @"Player1");
                    break;
                case PlayerIndexCategory.Player2:
                    this.Visual.RecordAppliedState("PlayerIndexCategory", @"Player2");
                    break;
                case PlayerIndexCategory.Player3:
                    this.Visual.RecordAppliedState("PlayerIndexCategory", @"Player3");
                    break;
                case PlayerIndexCategory.Player4:
                    this.Visual.RecordAppliedState("PlayerIndexCategory", @"Player4");
                    break;
            }
        }
    }

    public GamepadLayoutCategory? GamepadLayoutCategoryState
    {
        get
        {
            switch (this.Visual.GetAppliedState("GamepadLayoutCategory"))
            {
                case @"Unknown": return GamepadLayoutCategory.Unknown;
                case @"Keyboard": return GamepadLayoutCategory.Keyboard;
                case @"NES": return GamepadLayoutCategory.NES;
                case @"SuperNintendo": return GamepadLayoutCategory.SuperNintendo;
                case @"Nintendo64": return GamepadLayoutCategory.Nintendo64;
                case @"GameCube": return GamepadLayoutCategory.GameCube;
                case @"SwitchPro": return GamepadLayoutCategory.SwitchPro;
                case @"Genesis": return GamepadLayoutCategory.Genesis;
                case @"Xbox360": return GamepadLayoutCategory.Xbox360;
                case @"PlayStationDualShock": return GamepadLayoutCategory.PlayStationDualShock;
                default: return null;
            }
        }
        set
        {
            switch (value)
            {
                case GamepadLayoutCategory.Unknown:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"Unknown");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadXbox;
                    this.InputDeviceIcon.Visual.Visible = false;
                    break;
                case GamepadLayoutCategory.Keyboard:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"Keyboard");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.Keyboard;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
                case GamepadLayoutCategory.NES:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"NES");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadNES;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
                case GamepadLayoutCategory.SuperNintendo:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"SuperNintendo");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadSNES;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
                case GamepadLayoutCategory.Nintendo64:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"Nintendo64");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadNintendo64;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
                case GamepadLayoutCategory.GameCube:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"GameCube");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadGamecube;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
                case GamepadLayoutCategory.SwitchPro:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"SwitchPro");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadSwitchPro;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
                case GamepadLayoutCategory.Genesis:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"Genesis");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadSegaGenesis;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
                case GamepadLayoutCategory.Xbox360:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"Xbox360");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadXbox;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
                case GamepadLayoutCategory.PlayStationDualShock:
                    this.Visual.RecordAppliedState("GamepadLayoutCategory", @"PlayStationDualShock");
                    this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadPlaystationDualShock;
                    this.InputDeviceIcon.Visual.Visible = true;
                    break;
            }
        }
    }
    public NineSliceRuntime Background { get; protected set; }
    public TextRuntime ControllerDisplayNameTextInstance { get; protected set; }
    public Icon InputDeviceIcon { get; protected set; }

    public PlayerJoinViewItem(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    private static ContainerRuntime CreateRootVisual()
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            return new ContainerRuntime();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
    }
    public PlayerJoinViewItem() : base(CreateRootVisual())
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {

            var elementSave = GetGumElementSave();
            if (elementSave != null)
            {
                this.Visual.Tag = elementSave;
                this.Visual.ElementSave = elementSave;
                global::GumRuntime.ElementSaveExtensions.AddStatesAndCategoriesRecursivelyToGue(this.Visual, elementSave);
            }
            if (this.Visual.ElementSave != null)
            {
                ((global::Gum.GueDeriving.ContainerRuntime)this.Visual).IsRenderTarget = false;
            }
            this.Visual.Height = 80f;
             

            InitializeInstances();

            ApplyDefaultVariables();
            AssignParents();
            if (elementSave != null)
            {
                var referenceGraph = global::GumRuntime.VariableReferenceGraph.GetFor(elementSave);
                if (referenceGraph.HasRows) referenceGraph.ApplyAll(elementSave, this.Visual);
            }
            this.Visual.AfterFullCreation();
            ReactToGeneratedVisual();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
        if (!wasSuspended)
        {
            this.Visual.UpdateFontRecursive();
            this.Visual.UpdateLayout();
            this.Visual.ReevaluateLiveLayoutReferences();
        }
        CustomInitialize();
    }
    protected virtual void InitializeInstances()
    {
        Background = new global::Gum.GueDeriving.NineSliceRuntime();
        Background.ElementSave = ObjectFinder.Self.GetStandardElement("NineSlice");
        if (Background.ElementSave != null) Background.AddStatesAndCategoriesRecursivelyToGue(Background.ElementSave);
        if (Background.ElementSave != null)
        {
            this.Background.ExposeChildrenEvents = false;
            this.Background.Animate = false;
            this.Background.Blend = global::Gum.RenderingLibrary.Blend.Normal;
            this.Background.Height = 0f;
            this.Background.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.Background.SourceFileName = @"UISpriteSheet.png";
            this.Background.TextureAddress = global::Gum.Managers.TextureAddress.Custom;
            this.Background.TextureHeight = 24;
            this.Background.TextureTop = 48;
            this.Background.TextureWidth = 24;
            this.Background.Width = 0f;
            this.Background.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.Background.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.Background.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.Background.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
            this.Background.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        }
        Background.AfterFullCreation();
        Background.Tag = this.Visual.ElementSave?.GetInstance("Background");
        Background.ElementGueContainingThis = this.Visual;
        Background.Name = "Background";
        ControllerDisplayNameTextInstance = new global::Gum.GueDeriving.TextRuntime();
        ControllerDisplayNameTextInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (ControllerDisplayNameTextInstance.ElementSave != null) ControllerDisplayNameTextInstance.AddStatesAndCategoriesRecursivelyToGue(ControllerDisplayNameTextInstance.ElementSave);
        if (ControllerDisplayNameTextInstance.ElementSave != null)
        {
            this.ControllerDisplayNameTextInstance.ExposeChildrenEvents = false;
            this.ControllerDisplayNameTextInstance.SetProperty("State", "Default");
            this.ControllerDisplayNameTextInstance.CustomFontFile = @"";
            this.ControllerDisplayNameTextInstance.Font = @"Arial";
            this.ControllerDisplayNameTextInstance.FontScale = 1f;
            this.ControllerDisplayNameTextInstance.FontSize = 14;
            this.ControllerDisplayNameTextInstance.Height = 0f;
            this.ControllerDisplayNameTextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.ControllerDisplayNameTextInstance.IsBold = false;
            this.ControllerDisplayNameTextInstance.IsItalic = false;
            this.ControllerDisplayNameTextInstance.LineHeightMultiplier = 1f;
            this.ControllerDisplayNameTextInstance.OutlineThickness = 0;
            this.ControllerDisplayNameTextInstance.Text = @"Hello";
            this.ControllerDisplayNameTextInstance.UseCustomFont = false;
            this.ControllerDisplayNameTextInstance.UseFontSmoothing = true;
            this.ControllerDisplayNameTextInstance.Width = 0f;
            this.ControllerDisplayNameTextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        ControllerDisplayNameTextInstance.AfterFullCreation();
        ControllerDisplayNameTextInstance.Tag = this.Visual.ElementSave?.GetInstance("ControllerDisplayNameTextInstance");
        ControllerDisplayNameTextInstance.ElementGueContainingThis = this.Visual;
        ControllerDisplayNameTextInstance.Name = "ControllerDisplayNameTextInstance";
        InputDeviceIcon = new global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon();
        InputDeviceIcon.Visual.Tag = this.Visual.ElementSave?.GetInstance("InputDeviceIcon");
        InputDeviceIcon.Visual.ElementGueContainingThis = this.Visual;
        InputDeviceIcon.Name = "InputDeviceIcon";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Background = this.Visual?.GetGraphicalUiElementByName("Background") as global::Gum.GueDeriving.NineSliceRuntime;
        ControllerDisplayNameTextInstance = this.Visual?.GetGraphicalUiElementByName("ControllerDisplayNameTextInstance") as global::Gum.GueDeriving.TextRuntime;
        InputDeviceIcon = global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<Icon>(this.Visual,"InputDeviceIcon");
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Controls/PlayerJoinViewItem");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Background);
        this.Visual.AddChild(this.ControllerDisplayNameTextInstance);
        this.Visual.AddChild(this.InputDeviceIcon.Visual);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Background.SetProperty("ColorCategoryState", "Black");
        this.Background.SetProperty("StyleCategoryState", "Panel");
        this.Background.Height = 0f;
        this.Background.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Background.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Bottom;
        this.Background.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

        this.ControllerDisplayNameTextInstance.SetProperty("ColorCategoryState", "White");
        this.ControllerDisplayNameTextInstance.SetProperty("StyleCategoryState", "Tiny");
        this.ControllerDisplayNameTextInstance.Height = 0f;
        this.ControllerDisplayNameTextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        ((TextRuntime)this.ControllerDisplayNameTextInstance).HorizontalAlignment = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.ControllerDisplayNameTextInstance.Text = @"<Controller Type>";
        ((TextRuntime)this.ControllerDisplayNameTextInstance).VerticalAlignment = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.ControllerDisplayNameTextInstance.Width = -16f;
        this.ControllerDisplayNameTextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ControllerDisplayNameTextInstance.X = 0f;
        this.ControllerDisplayNameTextInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.ControllerDisplayNameTextInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.ControllerDisplayNameTextInstance.Y = -29f;
        this.ControllerDisplayNameTextInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.ControllerDisplayNameTextInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromLarge;

        this.InputDeviceIcon.IconCategoryState = global::CodeGen_MonoGameForms_FullCodegen.Components.Elements.Icon.IconCategory.GamepadXbox;
        this.InputDeviceIcon.Visual.X = 0f;
        this.InputDeviceIcon.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.InputDeviceIcon.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.InputDeviceIcon.Visual.Y = 0f;
        this.InputDeviceIcon.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.InputDeviceIcon.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;

    }
    private bool _isGeneratedVisualBuilt;
    protected override void ReactToVisualChanged()
    {
        if (_isGeneratedVisualBuilt) base.ReactToVisualChanged();
    }
    private void ReactToGeneratedVisual()
    {
        _isGeneratedVisualBuilt = true;
        ReactToVisualChanged();
    }
    partial void CustomInitialize();
}
