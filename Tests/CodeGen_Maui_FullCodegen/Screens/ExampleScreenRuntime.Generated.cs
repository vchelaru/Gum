//Code for ExampleScreen
using CodeGen_Maui_FullCodegen.Components;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using System.Linq;
namespace CodeGen_Maui_FullCodegen.Screens;
partial class ExampleScreenRuntime : global::Gum.Wireframe.GraphicalUiElement
{
    public ContainerRuntime ContainerInstance { get; protected set; }
    public TextRuntime TextInstance { get; protected set; }
    public TextRuntime TextInstance1 { get; protected set; }
    public TextRuntime TextInstance2 { get; protected set; }
    public TextRuntime TextInstance3 { get; protected set; }
    public TextRuntime TextInstance4 { get; protected set; }
    public EmptyComponentRuntime EmptyComponentInstance { get; protected set; }

    private static bool SuspendLayoutForBuild()
    {
        var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;
        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;
        return wasSuspended;
    }
    public ExampleScreenRuntime(bool fullInstantiation = true) : this(fullInstantiation, SuspendLayoutForBuild())
    {
    }
    private ExampleScreenRuntime(bool fullInstantiation, bool wasSuspended)
    {
        if(fullInstantiation)
        {
        }

        try
        {
            var elementSave = GetGumElementSave();
            if (elementSave != null)
            {
                this.Tag = elementSave;
                this.ElementSave = elementSave;
                global::GumRuntime.ElementSaveExtensions.AddStatesAndCategoriesRecursivelyToGue(this, elementSave);
            }

            InitializeInstances();

            ApplyDefaultVariables();
            AssignParents();
            if (elementSave != null)
            {
                var referenceGraph = global::GumRuntime.VariableReferenceGraph.GetFor(elementSave);
                if (referenceGraph.HasRows) referenceGraph.ApplyAll(elementSave, this);
            }
            this.AfterFullCreation();
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;
        }
        if (!wasSuspended)
        {
            this.UpdateFontRecursive();
            this.UpdateLayout();
            this.ReevaluateLiveLayoutReferences();
        }
        CustomInitialize();
    }
    protected virtual void InitializeInstances()
    {
        ContainerInstance = new global::Gum.GueDeriving.ContainerRuntime();
        ContainerInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Container");
        if (ContainerInstance.ElementSave != null) ContainerInstance.AddStatesAndCategoriesRecursivelyToGue(ContainerInstance.ElementSave);
        if (ContainerInstance.ElementSave != null)
        {
            this.ContainerInstance.IsRenderTarget = false;
        }
        ContainerInstance.AfterFullCreation();
        ContainerInstance.Tag = this.ElementSave?.GetInstance("ContainerInstance");
        ContainerInstance.ElementGueContainingThis = this;
        ContainerInstance.Name = "ContainerInstance";
        TextInstance = new global::Gum.GueDeriving.TextRuntime();
        TextInstance.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance.ElementSave != null) TextInstance.AddStatesAndCategoriesRecursivelyToGue(TextInstance.ElementSave);
        if (TextInstance.ElementSave != null)
        {
            this.TextInstance.ExposeChildrenEvents = false;
            this.TextInstance.CustomFontFile = @"";
            this.TextInstance.Font = @"Arial";
            this.TextInstance.FontScale = 1f;
            this.TextInstance.FontSize = 18;
            this.TextInstance.Height = 50f;
            this.TextInstance.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            this.TextInstance.IsBold = false;
            this.TextInstance.IsItalic = false;
            this.TextInstance.LineHeightMultiplier = 1f;
            this.TextInstance.OutlineThickness = 0;
            this.TextInstance.Text = @"Hello";
            this.TextInstance.UseCustomFont = false;
            this.TextInstance.UseFontSmoothing = true;
            this.TextInstance.Width = 100f;
            this.TextInstance.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        }
        TextInstance.AfterFullCreation();
        TextInstance.Tag = this.ElementSave?.GetInstance("TextInstance");
        TextInstance.ElementGueContainingThis = this;
        TextInstance.Name = "TextInstance";
        TextInstance1 = new global::Gum.GueDeriving.TextRuntime();
        TextInstance1.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance1.ElementSave != null) TextInstance1.AddStatesAndCategoriesRecursivelyToGue(TextInstance1.ElementSave);
        if (TextInstance1.ElementSave != null)
        {
            this.TextInstance1.ExposeChildrenEvents = false;
            this.TextInstance1.CustomFontFile = @"";
            this.TextInstance1.Font = @"Arial";
            this.TextInstance1.FontScale = 1f;
            this.TextInstance1.FontSize = 18;
            this.TextInstance1.Height = 50f;
            this.TextInstance1.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            this.TextInstance1.IsBold = false;
            this.TextInstance1.IsItalic = false;
            this.TextInstance1.LineHeightMultiplier = 1f;
            this.TextInstance1.OutlineThickness = 0;
            this.TextInstance1.Text = @"Hello";
            this.TextInstance1.UseCustomFont = false;
            this.TextInstance1.UseFontSmoothing = true;
            this.TextInstance1.Width = 100f;
            this.TextInstance1.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        }
        TextInstance1.AfterFullCreation();
        TextInstance1.Tag = this.ElementSave?.GetInstance("TextInstance1");
        TextInstance1.ElementGueContainingThis = this;
        TextInstance1.Name = "TextInstance1";
        TextInstance2 = new global::Gum.GueDeriving.TextRuntime();
        TextInstance2.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance2.ElementSave != null) TextInstance2.AddStatesAndCategoriesRecursivelyToGue(TextInstance2.ElementSave);
        if (TextInstance2.ElementSave != null)
        {
            this.TextInstance2.ExposeChildrenEvents = false;
            this.TextInstance2.CustomFontFile = @"";
            this.TextInstance2.Font = @"Arial";
            this.TextInstance2.FontScale = 1f;
            this.TextInstance2.FontSize = 18;
            this.TextInstance2.Height = 50f;
            this.TextInstance2.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            this.TextInstance2.IsBold = false;
            this.TextInstance2.IsItalic = false;
            this.TextInstance2.LineHeightMultiplier = 1f;
            this.TextInstance2.OutlineThickness = 0;
            this.TextInstance2.Text = @"Hello";
            this.TextInstance2.UseCustomFont = false;
            this.TextInstance2.UseFontSmoothing = true;
            this.TextInstance2.Width = 100f;
            this.TextInstance2.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        }
        TextInstance2.AfterFullCreation();
        TextInstance2.Tag = this.ElementSave?.GetInstance("TextInstance2");
        TextInstance2.ElementGueContainingThis = this;
        TextInstance2.Name = "TextInstance2";
        TextInstance3 = new global::Gum.GueDeriving.TextRuntime();
        TextInstance3.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance3.ElementSave != null) TextInstance3.AddStatesAndCategoriesRecursivelyToGue(TextInstance3.ElementSave);
        if (TextInstance3.ElementSave != null)
        {
            this.TextInstance3.ExposeChildrenEvents = false;
            this.TextInstance3.CustomFontFile = @"";
            this.TextInstance3.Font = @"Arial";
            this.TextInstance3.FontScale = 1f;
            this.TextInstance3.FontSize = 18;
            this.TextInstance3.Height = 50f;
            this.TextInstance3.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            this.TextInstance3.IsBold = false;
            this.TextInstance3.IsItalic = false;
            this.TextInstance3.LineHeightMultiplier = 1f;
            this.TextInstance3.OutlineThickness = 0;
            this.TextInstance3.Text = @"Hello";
            this.TextInstance3.UseCustomFont = false;
            this.TextInstance3.UseFontSmoothing = true;
            this.TextInstance3.Width = 100f;
            this.TextInstance3.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        }
        TextInstance3.AfterFullCreation();
        TextInstance3.Tag = this.ElementSave?.GetInstance("TextInstance3");
        TextInstance3.ElementGueContainingThis = this;
        TextInstance3.Name = "TextInstance3";
        TextInstance4 = new global::Gum.GueDeriving.TextRuntime();
        TextInstance4.ElementSave = ObjectFinder.Self.GetStandardElement("Text");
        if (TextInstance4.ElementSave != null) TextInstance4.AddStatesAndCategoriesRecursivelyToGue(TextInstance4.ElementSave);
        if (TextInstance4.ElementSave != null)
        {
            this.TextInstance4.ExposeChildrenEvents = false;
            this.TextInstance4.CustomFontFile = @"";
            this.TextInstance4.Font = @"Arial";
            this.TextInstance4.FontScale = 1f;
            this.TextInstance4.FontSize = 18;
            this.TextInstance4.Height = 50f;
            this.TextInstance4.HeightUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
            this.TextInstance4.IsBold = false;
            this.TextInstance4.IsItalic = false;
            this.TextInstance4.LineHeightMultiplier = 1f;
            this.TextInstance4.OutlineThickness = 0;
            this.TextInstance4.Text = @"Hello";
            this.TextInstance4.UseCustomFont = false;
            this.TextInstance4.UseFontSmoothing = true;
            this.TextInstance4.Width = 100f;
            this.TextInstance4.WidthUnits = global::Gum.DataTypes.DimensionUnitType.Absolute;
        }
        TextInstance4.AfterFullCreation();
        TextInstance4.Tag = this.ElementSave?.GetInstance("TextInstance4");
        TextInstance4.ElementGueContainingThis = this;
        TextInstance4.Name = "TextInstance4";
        EmptyComponentInstance = new CodeGen_Maui_FullCodegen.Components.EmptyComponentRuntime();
        EmptyComponentInstance.Tag = this.ElementSave?.GetInstance("EmptyComponentInstance");
        EmptyComponentInstance.ElementGueContainingThis = this;
        EmptyComponentInstance.Name = "EmptyComponentInstance";
    }
    protected virtual global::Gum.DataTypes.ElementSave GetGumElementSave() => global::Gum.Managers.ObjectFinder.Self.GetElementSave("ExampleScreen");
    protected virtual void AssignParents()
    {
        this.WhatThisContains.Add(ContainerInstance);
        ContainerInstance.Children.Add(TextInstance);
        ContainerInstance.Children.Add(TextInstance1);
        ContainerInstance.Children.Add(TextInstance2);
        ContainerInstance.Children.Add(TextInstance3);
        ContainerInstance.Children.Add(TextInstance4);
        this.WhatThisContains.Add(EmptyComponentInstance);
    }
    private void ApplyDefaultVariables()
    {
        this.Width = 0f;
        this.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.Height = 0f;
        this.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;
        this.ContainerInstance.ChildrenLayout = global::Gum.Managers.ChildrenLayout.TopToBottomStack;
        this.ContainerInstance.Height = 358f;
        this.ContainerInstance.Width = 256f;
        this.ContainerInstance.X = 0f;
        this.ContainerInstance.XOrigin = global::RenderingLibrary.Graphics.HorizontalAlignment.Center;
        this.ContainerInstance.XUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;
        this.ContainerInstance.Y = 0f;
        this.ContainerInstance.YOrigin = global::RenderingLibrary.Graphics.VerticalAlignment.Center;
        this.ContainerInstance.YUnits = global::Gum.Converters.GeneralUnitType.PixelsFromMiddle;







    }
    partial void CustomInitialize();
}
