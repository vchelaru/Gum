//Code for Styles (Container)
using Gum;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_MonoGameForms_FullCodegen.Components;
[global::Gum.DataTypes.GumElement("Styles")]
partial class Styles : global::Gum.Forms.Controls.FrameworkElement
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
            global::Gum.GueDeriving.ContainerRuntime visual;
            global::Gum.DataTypes.ElementSave element;
            var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
            try
            {
                visual = new global::Gum.GueDeriving.ContainerRuntime();
                element = ObjectFinder.Self.GetRequiredElementSave("Styles");
            }
            finally
            {
                global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
            }
            element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);
            if(createForms) visual.FormsControlAsObject = new Styles(visual);
            return visual;
        });
        global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof(Styles)] = template;
        ElementSaveExtensions.RegisterGueInstantiation("Styles", () => 
        {
            var gue = template.CreateContent(null, true) as InteractiveGue;
            return gue;
        });
    }
    public ContainerRuntime Colors { get; protected set; }
    public RectangleRuntime Black { get; protected set; }
    public RectangleRuntime DarkGray { get; protected set; }
    public RectangleRuntime Gray { get; protected set; }
    public RectangleRuntime LightGray { get; protected set; }
    public RectangleRuntime White { get; protected set; }
    public RectangleRuntime PrimaryDark { get; protected set; }
    public RectangleRuntime Primary { get; protected set; }
    public RectangleRuntime PrimaryLight { get; protected set; }
    public RectangleRuntime Success { get; protected set; }
    public RectangleRuntime Warning { get; protected set; }
    public RectangleRuntime Danger { get; protected set; }
    public RectangleRuntime Accent { get; protected set; }
    public TextRuntime Tiny { get; protected set; }
    public TextRuntime Small { get; protected set; }
    public TextRuntime Normal { get; protected set; }
    public TextRuntime Emphasis { get; protected set; }
    public TextRuntime Strong { get; protected set; }
    public TextRuntime H3 { get; protected set; }
    public TextRuntime H2 { get; protected set; }
    public TextRuntime H1 { get; protected set; }
    public ContainerRuntime TextStyles { get; protected set; }
    public TextRuntime Title { get; protected set; }

    public Styles(InteractiveGue visual) : base(visual)
    {
        InitializeInstancesFromVisual();
        ReactToGeneratedVisual();
        CustomInitialize();
    }
    public Styles() : base(new ContainerRuntime())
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
            this.Visual.Height = -0f;
            this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.Visual.Width = -0f;
            this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
            this.Visual.X = 0f;
            this.Visual.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
            this.Visual.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
            this.Visual.Y = 0f;
            this.Visual.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
            this.Visual.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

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
        Colors = new global::Gum.GueDeriving.ContainerRuntime();
        Colors.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (Colors.ElementSave != null) Colors.AddStatesAndCategoriesRecursivelyToGue(Colors.ElementSave);
        if (Colors.ElementSave != null)
        {
            this.Colors.IsRenderTarget = false;
        }
        Colors.AfterFullCreation();
        Colors.Tag = this.Visual.ElementSave?.GetInstance("Colors");
        Colors.ElementGueContainingThis = this.Visual;
        Colors.Name = "Colors";
        Black = new global::Gum.GueDeriving.RectangleRuntime();
        Black.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (Black.ElementSave != null) Black.AddStatesAndCategoriesRecursivelyToGue(Black.ElementSave);
        if (Black.ElementSave != null) Black.SetInitialState();
        Black.IsFilled = true;
        Black.StrokeWidth = 0f;
        Black.AfterFullCreation();
        Black.Tag = this.Visual.ElementSave?.GetInstance("Black");
        Black.ElementGueContainingThis = this.Visual;
        Black.Name = "Black";
        DarkGray = new global::Gum.GueDeriving.RectangleRuntime();
        DarkGray.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (DarkGray.ElementSave != null) DarkGray.AddStatesAndCategoriesRecursivelyToGue(DarkGray.ElementSave);
        if (DarkGray.ElementSave != null) DarkGray.SetInitialState();
        DarkGray.IsFilled = true;
        DarkGray.StrokeWidth = 0f;
        DarkGray.AfterFullCreation();
        DarkGray.Tag = this.Visual.ElementSave?.GetInstance("DarkGray");
        DarkGray.ElementGueContainingThis = this.Visual;
        DarkGray.Name = "DarkGray";
        Gray = new global::Gum.GueDeriving.RectangleRuntime();
        Gray.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (Gray.ElementSave != null) Gray.AddStatesAndCategoriesRecursivelyToGue(Gray.ElementSave);
        if (Gray.ElementSave != null) Gray.SetInitialState();
        Gray.IsFilled = true;
        Gray.StrokeWidth = 0f;
        Gray.AfterFullCreation();
        Gray.Tag = this.Visual.ElementSave?.GetInstance("Gray");
        Gray.ElementGueContainingThis = this.Visual;
        Gray.Name = "Gray";
        LightGray = new global::Gum.GueDeriving.RectangleRuntime();
        LightGray.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (LightGray.ElementSave != null) LightGray.AddStatesAndCategoriesRecursivelyToGue(LightGray.ElementSave);
        if (LightGray.ElementSave != null) LightGray.SetInitialState();
        LightGray.IsFilled = true;
        LightGray.StrokeWidth = 0f;
        LightGray.AfterFullCreation();
        LightGray.Tag = this.Visual.ElementSave?.GetInstance("LightGray");
        LightGray.ElementGueContainingThis = this.Visual;
        LightGray.Name = "LightGray";
        White = new global::Gum.GueDeriving.RectangleRuntime();
        White.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (White.ElementSave != null) White.AddStatesAndCategoriesRecursivelyToGue(White.ElementSave);
        if (White.ElementSave != null) White.SetInitialState();
        White.IsFilled = true;
        White.StrokeWidth = 0f;
        White.AfterFullCreation();
        White.Tag = this.Visual.ElementSave?.GetInstance("White");
        White.ElementGueContainingThis = this.Visual;
        White.Name = "White";
        PrimaryDark = new global::Gum.GueDeriving.RectangleRuntime();
        PrimaryDark.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (PrimaryDark.ElementSave != null) PrimaryDark.AddStatesAndCategoriesRecursivelyToGue(PrimaryDark.ElementSave);
        if (PrimaryDark.ElementSave != null) PrimaryDark.SetInitialState();
        PrimaryDark.IsFilled = true;
        PrimaryDark.StrokeWidth = 0f;
        PrimaryDark.AfterFullCreation();
        PrimaryDark.Tag = this.Visual.ElementSave?.GetInstance("PrimaryDark");
        PrimaryDark.ElementGueContainingThis = this.Visual;
        PrimaryDark.Name = "PrimaryDark";
        Primary = new global::Gum.GueDeriving.RectangleRuntime();
        Primary.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (Primary.ElementSave != null) Primary.AddStatesAndCategoriesRecursivelyToGue(Primary.ElementSave);
        if (Primary.ElementSave != null) Primary.SetInitialState();
        Primary.IsFilled = true;
        Primary.StrokeWidth = 0f;
        Primary.AfterFullCreation();
        Primary.Tag = this.Visual.ElementSave?.GetInstance("Primary");
        Primary.ElementGueContainingThis = this.Visual;
        Primary.Name = "Primary";
        PrimaryLight = new global::Gum.GueDeriving.RectangleRuntime();
        PrimaryLight.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (PrimaryLight.ElementSave != null) PrimaryLight.AddStatesAndCategoriesRecursivelyToGue(PrimaryLight.ElementSave);
        if (PrimaryLight.ElementSave != null) PrimaryLight.SetInitialState();
        PrimaryLight.IsFilled = true;
        PrimaryLight.StrokeWidth = 0f;
        PrimaryLight.AfterFullCreation();
        PrimaryLight.Tag = this.Visual.ElementSave?.GetInstance("PrimaryLight");
        PrimaryLight.ElementGueContainingThis = this.Visual;
        PrimaryLight.Name = "PrimaryLight";
        Success = new global::Gum.GueDeriving.RectangleRuntime();
        Success.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (Success.ElementSave != null) Success.AddStatesAndCategoriesRecursivelyToGue(Success.ElementSave);
        if (Success.ElementSave != null) Success.SetInitialState();
        Success.IsFilled = true;
        Success.StrokeWidth = 0f;
        Success.AfterFullCreation();
        Success.Tag = this.Visual.ElementSave?.GetInstance("Success");
        Success.ElementGueContainingThis = this.Visual;
        Success.Name = "Success";
        Warning = new global::Gum.GueDeriving.RectangleRuntime();
        Warning.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (Warning.ElementSave != null) Warning.AddStatesAndCategoriesRecursivelyToGue(Warning.ElementSave);
        if (Warning.ElementSave != null) Warning.SetInitialState();
        Warning.IsFilled = true;
        Warning.StrokeWidth = 0f;
        Warning.AfterFullCreation();
        Warning.Tag = this.Visual.ElementSave?.GetInstance("Warning");
        Warning.ElementGueContainingThis = this.Visual;
        Warning.Name = "Warning";
        Danger = new global::Gum.GueDeriving.RectangleRuntime();
        Danger.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (Danger.ElementSave != null) Danger.AddStatesAndCategoriesRecursivelyToGue(Danger.ElementSave);
        if (Danger.ElementSave != null) Danger.SetInitialState();
        Danger.IsFilled = true;
        Danger.StrokeWidth = 0f;
        Danger.AfterFullCreation();
        Danger.Tag = this.Visual.ElementSave?.GetInstance("Danger");
        Danger.ElementGueContainingThis = this.Visual;
        Danger.Name = "Danger";
        Accent = new global::Gum.GueDeriving.RectangleRuntime();
        Accent.ElementSave = ObjectFinder.Self.GetStandardElement("ColoredRectangle");
        if (Accent.ElementSave != null) Accent.AddStatesAndCategoriesRecursivelyToGue(Accent.ElementSave);
        if (Accent.ElementSave != null) Accent.SetInitialState();
        Accent.IsFilled = true;
        Accent.StrokeWidth = 0f;
        Accent.AfterFullCreation();
        Accent.Tag = this.Visual.ElementSave?.GetInstance("Accent");
        Accent.ElementGueContainingThis = this.Visual;
        Accent.Name = "Accent";
        Tiny = new global::Gum.GueDeriving.TextRuntime();
        Tiny.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (Tiny.ElementSave != null) Tiny.AddStatesAndCategoriesRecursivelyToGue(Tiny.ElementSave);
        if (Tiny.ElementSave != null)
        {
            this.Tiny.ExposeChildrenEvents = false;
            this.Tiny.SetProperty("State", "Default");
            this.Tiny.CustomFontFile = @"";
            this.Tiny.Font = @"Arial";
            this.Tiny.FontScale = 1f;
            this.Tiny.FontSize = 14;
            this.Tiny.Height = 0f;
            this.Tiny.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Tiny.IsBold = false;
            this.Tiny.IsItalic = false;
            this.Tiny.LineHeightMultiplier = 1f;
            this.Tiny.OutlineThickness = 0;
            this.Tiny.Text = @"Hello";
            this.Tiny.UseCustomFont = false;
            this.Tiny.UseFontSmoothing = true;
            this.Tiny.Width = 0f;
            this.Tiny.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        Tiny.AfterFullCreation();
        Tiny.Tag = this.Visual.ElementSave?.GetInstance("Tiny");
        Tiny.ElementGueContainingThis = this.Visual;
        Tiny.Name = "Tiny";
        Small = new global::Gum.GueDeriving.TextRuntime();
        Small.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (Small.ElementSave != null) Small.AddStatesAndCategoriesRecursivelyToGue(Small.ElementSave);
        if (Small.ElementSave != null)
        {
            this.Small.ExposeChildrenEvents = false;
            this.Small.SetProperty("State", "Default");
            this.Small.CustomFontFile = @"";
            this.Small.Font = @"Arial";
            this.Small.FontScale = 1f;
            this.Small.FontSize = 14;
            this.Small.Height = 0f;
            this.Small.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Small.IsBold = false;
            this.Small.IsItalic = false;
            this.Small.LineHeightMultiplier = 1f;
            this.Small.OutlineThickness = 0;
            this.Small.Text = @"Hello";
            this.Small.UseCustomFont = false;
            this.Small.UseFontSmoothing = true;
            this.Small.Width = 0f;
            this.Small.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        Small.AfterFullCreation();
        Small.Tag = this.Visual.ElementSave?.GetInstance("Small");
        Small.ElementGueContainingThis = this.Visual;
        Small.Name = "Small";
        Normal = new global::Gum.GueDeriving.TextRuntime();
        Normal.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (Normal.ElementSave != null) Normal.AddStatesAndCategoriesRecursivelyToGue(Normal.ElementSave);
        if (Normal.ElementSave != null)
        {
            this.Normal.ExposeChildrenEvents = false;
            this.Normal.SetProperty("State", "Default");
            this.Normal.CustomFontFile = @"";
            this.Normal.Font = @"Arial";
            this.Normal.FontScale = 1f;
            this.Normal.FontSize = 14;
            this.Normal.Height = 0f;
            this.Normal.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Normal.IsBold = false;
            this.Normal.IsItalic = false;
            this.Normal.LineHeightMultiplier = 1f;
            this.Normal.OutlineThickness = 0;
            this.Normal.Text = @"Hello";
            this.Normal.UseCustomFont = false;
            this.Normal.UseFontSmoothing = true;
            this.Normal.Width = 0f;
            this.Normal.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        Normal.AfterFullCreation();
        Normal.Tag = this.Visual.ElementSave?.GetInstance("Normal");
        Normal.ElementGueContainingThis = this.Visual;
        Normal.Name = "Normal";
        Emphasis = new global::Gum.GueDeriving.TextRuntime();
        Emphasis.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (Emphasis.ElementSave != null) Emphasis.AddStatesAndCategoriesRecursivelyToGue(Emphasis.ElementSave);
        if (Emphasis.ElementSave != null)
        {
            this.Emphasis.ExposeChildrenEvents = false;
            this.Emphasis.SetProperty("State", "Default");
            this.Emphasis.CustomFontFile = @"";
            this.Emphasis.Font = @"Arial";
            this.Emphasis.FontScale = 1f;
            this.Emphasis.FontSize = 14;
            this.Emphasis.Height = 0f;
            this.Emphasis.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Emphasis.IsBold = false;
            this.Emphasis.IsItalic = false;
            this.Emphasis.LineHeightMultiplier = 1f;
            this.Emphasis.OutlineThickness = 0;
            this.Emphasis.Text = @"Hello";
            this.Emphasis.UseCustomFont = false;
            this.Emphasis.UseFontSmoothing = true;
            this.Emphasis.Width = 0f;
            this.Emphasis.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        Emphasis.AfterFullCreation();
        Emphasis.Tag = this.Visual.ElementSave?.GetInstance("Emphasis");
        Emphasis.ElementGueContainingThis = this.Visual;
        Emphasis.Name = "Emphasis";
        Strong = new global::Gum.GueDeriving.TextRuntime();
        Strong.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (Strong.ElementSave != null) Strong.AddStatesAndCategoriesRecursivelyToGue(Strong.ElementSave);
        if (Strong.ElementSave != null)
        {
            this.Strong.ExposeChildrenEvents = false;
            this.Strong.SetProperty("State", "Default");
            this.Strong.CustomFontFile = @"";
            this.Strong.Font = @"Arial";
            this.Strong.FontScale = 1f;
            this.Strong.FontSize = 14;
            this.Strong.Height = 0f;
            this.Strong.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Strong.IsBold = false;
            this.Strong.IsItalic = false;
            this.Strong.LineHeightMultiplier = 1f;
            this.Strong.OutlineThickness = 0;
            this.Strong.Text = @"Hello";
            this.Strong.UseCustomFont = false;
            this.Strong.UseFontSmoothing = true;
            this.Strong.Width = 0f;
            this.Strong.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        Strong.AfterFullCreation();
        Strong.Tag = this.Visual.ElementSave?.GetInstance("Strong");
        Strong.ElementGueContainingThis = this.Visual;
        Strong.Name = "Strong";
        H3 = new global::Gum.GueDeriving.TextRuntime();
        H3.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (H3.ElementSave != null) H3.AddStatesAndCategoriesRecursivelyToGue(H3.ElementSave);
        if (H3.ElementSave != null)
        {
            this.H3.ExposeChildrenEvents = false;
            this.H3.SetProperty("State", "Default");
            this.H3.CustomFontFile = @"";
            this.H3.Font = @"Arial";
            this.H3.FontScale = 1f;
            this.H3.FontSize = 14;
            this.H3.Height = 0f;
            this.H3.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.H3.IsBold = false;
            this.H3.IsItalic = false;
            this.H3.LineHeightMultiplier = 1f;
            this.H3.OutlineThickness = 0;
            this.H3.Text = @"Hello";
            this.H3.UseCustomFont = false;
            this.H3.UseFontSmoothing = true;
            this.H3.Width = 0f;
            this.H3.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        H3.AfterFullCreation();
        H3.Tag = this.Visual.ElementSave?.GetInstance("H3");
        H3.ElementGueContainingThis = this.Visual;
        H3.Name = "H3";
        H2 = new global::Gum.GueDeriving.TextRuntime();
        H2.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (H2.ElementSave != null) H2.AddStatesAndCategoriesRecursivelyToGue(H2.ElementSave);
        if (H2.ElementSave != null)
        {
            this.H2.ExposeChildrenEvents = false;
            this.H2.SetProperty("State", "Default");
            this.H2.CustomFontFile = @"";
            this.H2.Font = @"Arial";
            this.H2.FontScale = 1f;
            this.H2.FontSize = 14;
            this.H2.Height = 0f;
            this.H2.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.H2.IsBold = false;
            this.H2.IsItalic = false;
            this.H2.LineHeightMultiplier = 1f;
            this.H2.OutlineThickness = 0;
            this.H2.Text = @"Hello";
            this.H2.UseCustomFont = false;
            this.H2.UseFontSmoothing = true;
            this.H2.Width = 0f;
            this.H2.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        H2.AfterFullCreation();
        H2.Tag = this.Visual.ElementSave?.GetInstance("H2");
        H2.ElementGueContainingThis = this.Visual;
        H2.Name = "H2";
        H1 = new global::Gum.GueDeriving.TextRuntime();
        H1.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (H1.ElementSave != null) H1.AddStatesAndCategoriesRecursivelyToGue(H1.ElementSave);
        if (H1.ElementSave != null)
        {
            this.H1.ExposeChildrenEvents = false;
            this.H1.SetProperty("State", "Default");
            this.H1.CustomFontFile = @"";
            this.H1.Font = @"Arial";
            this.H1.FontScale = 1f;
            this.H1.FontSize = 14;
            this.H1.Height = 0f;
            this.H1.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.H1.IsBold = false;
            this.H1.IsItalic = false;
            this.H1.LineHeightMultiplier = 1f;
            this.H1.OutlineThickness = 0;
            this.H1.Text = @"Hello";
            this.H1.UseCustomFont = false;
            this.H1.UseFontSmoothing = true;
            this.H1.Width = 0f;
            this.H1.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        H1.AfterFullCreation();
        H1.Tag = this.Visual.ElementSave?.GetInstance("H1");
        H1.ElementGueContainingThis = this.Visual;
        H1.Name = "H1";
        TextStyles = new global::Gum.GueDeriving.ContainerRuntime();
        TextStyles.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (TextStyles.ElementSave != null) TextStyles.AddStatesAndCategoriesRecursivelyToGue(TextStyles.ElementSave);
        if (TextStyles.ElementSave != null)
        {
            this.TextStyles.IsRenderTarget = false;
        }
        TextStyles.AfterFullCreation();
        TextStyles.Tag = this.Visual.ElementSave?.GetInstance("TextStyles");
        TextStyles.ElementGueContainingThis = this.Visual;
        TextStyles.Name = "TextStyles";
        Title = new global::Gum.GueDeriving.TextRuntime();
        Title.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (Title.ElementSave != null) Title.AddStatesAndCategoriesRecursivelyToGue(Title.ElementSave);
        if (Title.ElementSave != null)
        {
            this.Title.ExposeChildrenEvents = false;
            this.Title.SetProperty("State", "Default");
            this.Title.CustomFontFile = @"";
            this.Title.Font = @"Arial";
            this.Title.FontScale = 1f;
            this.Title.FontSize = 14;
            this.Title.Height = 0f;
            this.Title.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            this.Title.IsBold = false;
            this.Title.IsItalic = false;
            this.Title.LineHeightMultiplier = 1f;
            this.Title.OutlineThickness = 0;
            this.Title.Text = @"Hello";
            this.Title.UseCustomFont = false;
            this.Title.UseFontSmoothing = true;
            this.Title.Width = 0f;
            this.Title.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        }
        Title.AfterFullCreation();
        Title.Tag = this.Visual.ElementSave?.GetInstance("Title");
        Title.ElementGueContainingThis = this.Visual;
        Title.Name = "Title";
    }
    protected virtual void InitializeInstancesFromVisual()
    {
        Colors = this.Visual?.GetGraphicalUiElementByName("Colors") as global::Gum.GueDeriving.ContainerRuntime;
        Black = this.Visual?.GetGraphicalUiElementByName("Black") as global::Gum.GueDeriving.RectangleRuntime;
        DarkGray = this.Visual?.GetGraphicalUiElementByName("DarkGray") as global::Gum.GueDeriving.RectangleRuntime;
        Gray = this.Visual?.GetGraphicalUiElementByName("Gray") as global::Gum.GueDeriving.RectangleRuntime;
        LightGray = this.Visual?.GetGraphicalUiElementByName("LightGray") as global::Gum.GueDeriving.RectangleRuntime;
        White = this.Visual?.GetGraphicalUiElementByName("White") as global::Gum.GueDeriving.RectangleRuntime;
        PrimaryDark = this.Visual?.GetGraphicalUiElementByName("PrimaryDark") as global::Gum.GueDeriving.RectangleRuntime;
        Primary = this.Visual?.GetGraphicalUiElementByName("Primary") as global::Gum.GueDeriving.RectangleRuntime;
        PrimaryLight = this.Visual?.GetGraphicalUiElementByName("PrimaryLight") as global::Gum.GueDeriving.RectangleRuntime;
        Success = this.Visual?.GetGraphicalUiElementByName("Success") as global::Gum.GueDeriving.RectangleRuntime;
        Warning = this.Visual?.GetGraphicalUiElementByName("Warning") as global::Gum.GueDeriving.RectangleRuntime;
        Danger = this.Visual?.GetGraphicalUiElementByName("Danger") as global::Gum.GueDeriving.RectangleRuntime;
        Accent = this.Visual?.GetGraphicalUiElementByName("Accent") as global::Gum.GueDeriving.RectangleRuntime;
        Tiny = this.Visual?.GetGraphicalUiElementByName("Tiny") as global::Gum.GueDeriving.TextRuntime;
        Small = this.Visual?.GetGraphicalUiElementByName("Small") as global::Gum.GueDeriving.TextRuntime;
        Normal = this.Visual?.GetGraphicalUiElementByName("Normal") as global::Gum.GueDeriving.TextRuntime;
        Emphasis = this.Visual?.GetGraphicalUiElementByName("Emphasis") as global::Gum.GueDeriving.TextRuntime;
        Strong = this.Visual?.GetGraphicalUiElementByName("Strong") as global::Gum.GueDeriving.TextRuntime;
        H3 = this.Visual?.GetGraphicalUiElementByName("H3") as global::Gum.GueDeriving.TextRuntime;
        H2 = this.Visual?.GetGraphicalUiElementByName("H2") as global::Gum.GueDeriving.TextRuntime;
        H1 = this.Visual?.GetGraphicalUiElementByName("H1") as global::Gum.GueDeriving.TextRuntime;
        TextStyles = this.Visual?.GetGraphicalUiElementByName("TextStyles") as global::Gum.GueDeriving.ContainerRuntime;
        Title = this.Visual?.GetGraphicalUiElementByName("Title") as global::Gum.GueDeriving.TextRuntime;
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("Styles");
    protected virtual void AssignParents()
    {
        this.Visual.AddChild(this.Colors);
        Colors.AddChild(Black);
        Colors.AddChild(DarkGray);
        Colors.AddChild(Gray);
        Colors.AddChild(LightGray);
        Colors.AddChild(White);
        Colors.AddChild(PrimaryDark);
        Colors.AddChild(Primary);
        Colors.AddChild(PrimaryLight);
        Colors.AddChild(Success);
        Colors.AddChild(Warning);
        Colors.AddChild(Danger);
        Colors.AddChild(Accent);
        TextStyles.AddChild(Tiny);
        TextStyles.AddChild(Small);
        TextStyles.AddChild(Normal);
        TextStyles.AddChild(Emphasis);
        TextStyles.AddChild(Strong);
        TextStyles.AddChild(H3);
        TextStyles.AddChild(H2);
        TextStyles.AddChild(H1);
        this.Visual.AddChild(this.TextStyles);
        TextStyles.AddChild(Title);
    }
    protected virtual void ApplyDefaultVariables()
    {
        this.Colors.ChildrenLayout = global::Gum.Managers.ChildrenLayout.LeftToRightStack;
        this.Colors.Height = 69f;
        this.Colors.StackSpacing = 4f;
        this.Colors.Width = -0f;
        this.Colors.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Colors.X = 0f;
        this.Colors.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.Colors.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.Colors.Y = 0f;
        this.Colors.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Top;
        this.Colors.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromSmall;

        this.Black.FillBlue = 0;
        this.Black.FillGreen = 0;
        this.Black.FillRed = 0;

        this.DarkGray.FillBlue = 80;
        this.DarkGray.FillGreen = 70;
        this.DarkGray.FillRed = 70;

        this.Gray.FillBlue = 130;
        this.Gray.FillGreen = 130;
        this.Gray.FillRed = 130;

        this.LightGray.FillBlue = 170;
        this.LightGray.FillGreen = 170;
        this.LightGray.FillRed = 170;


        this.PrimaryDark.FillBlue = 137;
        this.PrimaryDark.FillGreen = 120;
        this.PrimaryDark.FillRed = 4;

        this.Primary.FillBlue = 177;
        this.Primary.FillGreen = 159;
        this.Primary.FillRed = 6;

        this.PrimaryLight.FillBlue = 193;
        this.PrimaryLight.FillGreen = 180;
        this.PrimaryLight.FillRed = 74;

        this.Success.FillBlue = 48;
        this.Success.FillGreen = 167;
        this.Success.FillRed = 62;

        this.Warning.FillBlue = 25;
        this.Warning.FillGreen = 171;
        this.Warning.FillRed = 232;

        this.Danger.FillBlue = 41;
        this.Danger.FillGreen = 18;
        this.Danger.FillRed = 212;

        this.Accent.FillBlue = 138;
        this.Accent.FillGreen = 48;
        this.Accent.FillRed = 140;

        this.Tiny.FontSize = 10;
        this.Tiny.Text = @"Tiny";

        this.Small.FontSize = 12;
        this.Small.Text = @"Small";

        this.Normal.FontSize = 14;
        this.Normal.Text = @"Normal";

        this.Emphasis.FontSize = 14;
        this.Emphasis.IsItalic = true;
        this.Emphasis.Text = @"Emphasis";

        this.Strong.FontSize = 14;
        this.Strong.IsBold = true;
        this.Strong.Text = @"Strong";

        this.H3.FontSize = 16;
        this.H3.IsBold = true;
        this.H3.Text = @"H3";

        this.H2.FontSize = 18;
        this.H2.IsBold = true;
        this.H2.Text = @"H2";

        this.H1.FontSize = 22;
        this.H1.IsBold = true;
        this.H1.Text = @"H1";

        this.TextStyles.ChildrenLayout = global::Gum.Managers.ChildrenLayout.TopToBottomStack;
        this.TextStyles.Height = 20f;
        this.TextStyles.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        this.TextStyles.Width = 308f;
        this.TextStyles.Y = 81f;

        this.Title.FontSize = 28;
        this.Title.IsBold = true;
        this.Title.Text = @"Title";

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
