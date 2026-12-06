using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Gum.GueDeriving;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// On the right side of a variable reference, Parent is the parent object: @Parent.X reads the owning instance's
/// parent, a bare Parent.X reads the containing element's own parent (the canvas when it has none), and Parent
/// without a member is reported, never read as a name.
/// </summary>
public class ParentReferenceObjectTests : BaseTestClass
{
    private readonly List<string> _errors = new();

    public ParentReferenceObjectTests()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError += Record;
    }

    private void Record(string message) => _errors.Add(message);

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= Record;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private sealed class Built
    {
        public GumProjectSave Project = null!;
        public ComponentSave Component = null!;
        public StateSave State = null!;
    }

    // Comp (X 7, Width 200) holds Holder (X 30, Width 100), Holder2 (X 60), InTxt (Parent = Holder) and Lbl (no Parent).
    private static Built Build(bool useExpressions, string owner, string row)
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        if (useExpressions)
        {
            GumExpressionService.Initialize();
        }

        GumProjectSave project = new GumProjectSave();
        foreach (string name in new[] { "Container", "Text" })
        {
            StandardElementSave element = new StandardElementSave { Name = name };
            element.States.Add(StandardElementsManager.Self.GetDefaultStateFor(name)!);
            element.DefaultState!.ParentContainer = element;
            project.StandardElements.Add(element);
        }
        StandardRuntimeRegistrations.Register();
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave component = new ComponentSave { Name = "Comp", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Holder", BaseType = "Container", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Holder2", BaseType = "Container", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Lbl", BaseType = "Text", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "InTxt", BaseType = "Text", ParentContainer = component });
        Add(state, "X", "float", 7f);
        Add(state, "Width", "float", 200f);
        Add(state, "WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
        Add(state, "Holder.X", "float", 30f);
        Add(state, "Holder.Width", "float", 100f);
        Add(state, "Holder.WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
        Add(state, "Holder2.X", "float", 60f);
        Add(state, "Lbl.Text", "string", "orig");
        Add(state, "Lbl.X", "float", 1f);
        Add(state, "Lbl.Width", "float", 1f);
        Add(state, "Lbl.WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
        Add(state, "InTxt.Parent", "string", "Holder");
        Add(state, "InTxt.Text", "string", "orig");
        Add(state, "InTxt.X", "float", 1f);
        Add(state, "InTxt.Width", "float", 1f);
        Add(state, "InTxt.WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);

        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = owner + ".VariableReferences" };
        list.Value.Add(row);
        state.VariableLists.Add(list);
        project.Components.Add(component);
        return new Built { Project = project, Component = component, State = state };
    }

    private static void Add(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static GraphicalUiElement Child(GraphicalUiElement root, string name) => root.GetGraphicalUiElementByName(name)!;

    #region @Parent: the owning instance's parent

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentX_OwnerWithParent_RuntimeReadsParentX(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "X = @Parent.X");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();

        Child(root, "InTxt").X.ShouldBe(30f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentX_OwnerWithParent_ToolPathWritesParentX(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "X = @Parent.X");

        built.Component.ApplyVariableReferences(built.State);

        built.State.GetValue("InTxt.X").ShouldBe(30f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentAbsoluteWidth_OwnerWithParent_ReadsParentAbsoluteWidth(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "Width = @Parent.AbsoluteWidth");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        Child(root, "InTxt").Width.ShouldBe(100f);

        built.Component.ApplyVariableReferences(built.State, root);
        built.State.GetValue("InTxt.Width").ShouldBe(100f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentX_ParentXChangesLive_Reruns(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "X = @Parent.X");
        GraphicalUiElement root = built.Component.ToGraphicalUiElement();

        Child(root, "Holder").X = 45f;

        Child(root, "InTxt").X.ShouldBe(45f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentX_OwnerParentChangesLive_ReadsNewParent(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "X = @Parent.X");
        GraphicalUiElement root = built.Component.ToGraphicalUiElement();

        root.SetProperty("InTxt.Parent", "Holder2");

        Child(root, "InTxt").X.ShouldBe(60f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentX_AfterLiveReparent_FollowsNewParentOnly(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "X = @Parent.X");
        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        root.SetProperty("InTxt.Parent", "Holder2");

        Child(root, "Holder2").X = 80f;
        Child(root, "InTxt").X.ShouldBe(80f);

        Child(root, "Holder").X = 5f;
        Child(root, "InTxt").X.ShouldBe(80f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentXMinusNumber_OwnerWithParent_AppliesTheArithmetic(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "X = @Parent.X - 10");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        Child(root, "InTxt").X.ShouldBe(20f);

        Child(root, "Holder").X = 45f;
        Child(root, "InTxt").X.ShouldBe(35f);

        built.Component.ApplyVariableReferences(built.State);
        built.State.GetValue("InTxt.X").ShouldBe(20f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentX_OwnerWithoutParent_ReadsContainingComponent(bool useExpressions)
    {
        Built built = Build(useExpressions, "Lbl", "X = @Parent.X");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        Child(root, "Lbl").X.ShouldBe(7f);

        built.Component.ApplyVariableReferences(built.State);
        built.State.GetValue("Lbl.X").ShouldBe(7f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentName_OwnerWithParent_GivesParentName(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "Text = @Parent.Name");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        ((TextRuntime)Child(root, "InTxt")).Text.ShouldBe("Holder");

        built.Component.ApplyVariableReferences(built.State);
        built.State.GetValue("InTxt.Text").ShouldBe("Holder");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InstanceName_ReadThroughName_GivesInstanceName(bool useExpressions)
    {
        Built built = Build(useExpressions, "Lbl", "Text = Holder.Name");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        ((TextRuntime)Child(root, "Lbl")).Text.ShouldBe("Holder");

        built.Component.ApplyVariableReferences(built.State);
        built.State.GetValue("Lbl.Text").ShouldBe("Holder");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParent_WithoutMember_IsReportedAndNotApplied(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "Text = @Parent");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        ((TextRuntime)Child(root, "InTxt")).Text.ShouldBe("orig");
        _errors.ShouldContain(message => message.Contains("Parent.Name"));

        _errors.Clear();
        built.Component.ApplyVariableReferences(built.State);
        built.State.GetValue("InTxt.Text").ShouldBe("orig");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentX_ParentIsSlotInsideComponentInstance_ReadsNestedInstance(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "X = @Parent.X");
        ComponentSave inner = new ComponentSave { Name = "Inner", BaseType = "Container" };
        StateSave innerState = new StateSave { Name = "Default", ParentContainer = inner };
        inner.States.Add(innerState);
        inner.Instances.Add(new InstanceSave { Name = "InnerPanel", BaseType = "Container", ParentContainer = inner });
        Add(innerState, "InnerPanel.X", "float", 22f);
        built.Project.Components.Add(inner);
        built.Component.Instances.Add(new InstanceSave { Name = "Slot", BaseType = "Inner", ParentContainer = built.Component });
        built.State.SetValue("InTxt.Parent", "Slot.InnerPanel", "string");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        Child(root, "InTxt").X.ShouldBe(22f);

        built.Component.ApplyVariableReferences(built.State);
        built.State.GetValue("InTxt.X").ShouldBe(22f);
    }

    #endregion

    #region Bare Parent: the containing element's own parent

    private static ScreenSave AddScreenWithComponentUnderBox(Built built)
    {
        ScreenSave screen = new ScreenSave { Name = "Scr" };
        StateSave screenState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(screenState);
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "CompInst", BaseType = "Comp", ParentContainer = screen });
        Add(screenState, "Box.X", "float", 12f);
        Add(screenState, "Box.Width", "float", 50f);
        Add(screenState, "Box.WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute);
        Add(screenState, "CompInst.Parent", "string", "Box");
        built.Project.Screens.Add(screen);
        return screen;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ParentX_ComponentPlacedUnderBox_ReadsBoxX(bool useExpressions)
    {
        Built built = Build(useExpressions, "Lbl", "X = Parent.X");
        ScreenSave screen = AddScreenWithComponentUnderBox(built);

        GraphicalUiElement screenGue = screen.ToGraphicalUiElement();

        Child(Child(screenGue, "CompInst"), "Lbl").X.ShouldBe(12f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ParentName_ComponentPlacedUnderBox_GivesBox(bool useExpressions)
    {
        Built built = Build(useExpressions, "Lbl", "Text = Parent.Name");
        ScreenSave screen = AddScreenWithComponentUnderBox(built);

        GraphicalUiElement screenGue = screen.ToGraphicalUiElement();

        ((TextRuntime)Child(Child(screenGue, "CompInst"), "Lbl")).Text.ShouldBe("Box");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ParentMembers_ComponentWithoutParent_ReadTheCanvas(bool useExpressions)
    {
        Built built = Build(useExpressions, "Lbl", "Width = Parent.Width");
        built.State.VariableLists[0].ValueAsIList.Add("X = Parent.AbsoluteX");
        built.State.VariableLists[0].ValueAsIList.Add("Text = Parent.Name");

        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        TextRuntime label = (TextRuntime)Child(root, "Lbl");
        label.Width.ShouldBe(GraphicalUiElement.CanvasWidth);
        label.X.ShouldBe(0f);
        label.Text.ShouldBe("");

        built.Component.ApplyVariableReferences(built.State);
        built.State.GetValue("Lbl.Width").ShouldBe(GraphicalUiElement.CanvasWidth);
        built.State.GetValue("Lbl.Text").ShouldBe("");
    }

    [Theory]
    [InlineData("Text = \"Parent.X\"")]
    [InlineData("Text = \"Parent\"")]
    public void ParentInsideStringLiteral_IsNotAParentRead(string row)
    {
        Built built = Build(useExpressions: true, "Lbl", row);

        ReferenceRow referenceRow = VariableReferenceGraph.Create(built.Component, new[] { built.State }).OrderedRows[0];

        referenceRow.ReadsLiveLayout.ShouldBeFalse();
        GraphicalUiElement root = built.Component.ToGraphicalUiElement();
        ((TextRuntime)Child(root, "Lbl")).Text.ShouldBe(row.Substring(row.IndexOf('"') + 1).TrimEnd('"'));
        _errors.ShouldNotContain(message => message.Contains("parent object"));
    }

    // FullyInCode generated code builds visuals with no ElementSave and applies each instance's rows once, through
    // ElementSaveExtensions.ApplyVariableReferences(instance, ComponentSave.DefaultState).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AtParentX_FullyInCodeInstanceApply_ReadsSavedParent(bool useExpressions)
    {
        Built built = Build(useExpressions, "InTxt", "X = @Parent.X");
        ContainerRuntime holder = new ContainerRuntime { Name = "Holder", X = 30 };
        TextRuntime inTxt = new TextRuntime { Name = "InTxt", Tag = built.Component.GetInstance("InTxt") };
        holder.AddChild(inTxt);

        ElementSaveExtensions.ApplyVariableReferences(inTxt, built.State);

        inTxt.X.ShouldBe(30f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ParentWidth_ComponentAddedToContainer_ReadsContainerThenCanvasWhenRemoved(bool useExpressions)
    {
        Built built = Build(useExpressions, "Lbl", "Width = Parent.Width");
        GraphicalUiElement component = built.Component.ToGraphicalUiElement();
        ContainerRuntime container = new ContainerRuntime { Width = 50, WidthUnits = DimensionUnitType.Absolute };

        container.AddChild(component);
        Child(component, "Lbl").Width.ShouldBe(50f);

        container.Width = 70;
        Child(component, "Lbl").Width.ShouldBe(70f);

        component.Parent = null;
        Child(component, "Lbl").Width.ShouldBe(GraphicalUiElement.CanvasWidth);

        container.Children.Add(component);
        Child(component, "Lbl").Width.ShouldBe(70f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ParentWidth_GeneratedStyleConstructionThenAddChild_ReadsContainer(bool useExpressions)
    {
        Built built = Build(useExpressions, "Lbl", "Width = Parent.Width");
        ContainerRuntime component = new ContainerRuntime();
        built.Component.SetGraphicalUiElement(component, SystemManagers.Default);
        ContainerRuntime container = new ContainerRuntime { Width = 50, WidthUnits = DimensionUnitType.Absolute };

        container.AddChild(component);

        Child(component, "Lbl").Width.ShouldBe(50f);
    }

    #endregion
}
