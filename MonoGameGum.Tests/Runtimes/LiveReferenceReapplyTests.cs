using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Gum.GueDeriving;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A reference that reads a live value (Absolute*, Index) re-applies by itself whenever that value changes, at
/// runtime, with no explicit call (#8890).
/// </summary>
public class LiveReferenceReapplyTests : BaseTestClass
{
    private readonly float _oldCanvasHeight = GraphicalUiElement.CanvasHeight;

    public override void Dispose()
    {
        GraphicalUiElement.CanvasHeight = _oldCanvasHeight;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static void AddRow(StateSave state, string listName, string row)
    {
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = listName };
        list.Value.Add(row);
        state.VariableLists.Add(list);
    }

    // Inner: RelativeToParent width; Target.Width = AbsoluteWidth (Inner's own).
    private static GraphicalUiElement BuildInner()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave inner = VariableReferenceLiveReadTests.NewComponent(project, "Inner", "Container", true, "Width = AbsoluteWidth");
        StateSave state = inner.DefaultState!;
        state.Variables.Add(new VariableSave { Name = "WidthUnits", Type = "DimensionUnitType", Value = DimensionUnitType.RelativeToParent, SetsValue = true });
        VariableReferenceLiveReadTests.Store(state, "Width", 0f);
        return inner.ToGraphicalUiElement();
    }

    [Fact]
    public void ParentResized_RowReadingOwnerAbsoluteWidth_Reapplies()
    {
        GraphicalUiElement inner = BuildInner();
        ContainerRuntime holder = new ContainerRuntime { Width = 100, WidthUnits = DimensionUnitType.Absolute };
        holder.Children.Add(inner);
        inner.ReevaluateLiveLayoutReferences();
        GraphicalUiElement target = inner.GetGraphicalUiElementByName("Target")!;
        target.Width.ShouldBe(100f);

        holder.Width = 250;

        inner.AbsoluteWidth.ShouldBe(250f);
        target.Width.ShouldBe(250f);
    }

    [Fact]
    public void BuiltWhileAllLayoutSuspended_ParentResizedAfterResume_RowReapplies()
    {
        Gum.GumService service = Gum.GumService.Default;
        service.SuspendLayout();
        GraphicalUiElement inner;
        ContainerRuntime holder = new ContainerRuntime { Width = 100, WidthUnits = DimensionUnitType.Absolute };
        try
        {
            inner = BuildInner();
            holder.Children.Add(inner);
        }
        finally
        {
            service.ResumeLayout();
        }
        holder.UpdateLayout();

        holder.Width = 250;

        inner.GetGraphicalUiElementByName("Target")!.Width.ShouldBe(250f);
    }

    [Fact]
    public void Reparented_RowReadingOwnerAbsoluteWidth_ReadsTheNewParent()
    {
        GraphicalUiElement inner = BuildInner();
        ContainerRuntime first = new ContainerRuntime { Width = 100, WidthUnits = DimensionUnitType.Absolute };
        ContainerRuntime second = new ContainerRuntime { Width = 300, WidthUnits = DimensionUnitType.Absolute };
        first.Children.Add(inner);

        second.Children.Add(inner);

        inner.GetGraphicalUiElementByName("Target")!.Width.ShouldBe(300f);
    }

    // Screenish fills its parent's height; Window.MaxHeight = AbsoluteHeight - 50 reads Screenish's height.
    private static GraphicalUiElement BuildScreenWithCappedWindow()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Screenish", "Container", false, null);
        component.Instances.Add(new InstanceSave { Name = "Window", BaseType = "Container", ParentContainer = component });
        StateSave state = component.DefaultState!;
        state.Variables.Add(new VariableSave { Name = "HeightUnits", Type = "DimensionUnitType", Value = DimensionUnitType.RelativeToParent, SetsValue = true });
        VariableReferenceLiveReadTests.Store(state, "Height", 0f);
        VariableReferenceLiveReadTests.Store(state, "Window.Height", 300f);
        AddRow(state, "Window.VariableReferences", "MaxHeight = AbsoluteHeight - 50");
        return component.ToGraphicalUiElement();
    }

    [Fact]
    public void CanvasResized_ThroughGumServiceRoot_RowReapplies()
    {
        Gum.GumService service = Gum.GumService.Default;
        service.CanvasHeight = 360;
        service.Root.UpdateLayout();
        GraphicalUiElement screen = BuildScreenWithCappedWindow();
        service.Root.Children.Add(screen);
        GraphicalUiElement window = screen.GetGraphicalUiElementByName("Window")!;
        window.MaxHeight.ShouldBe(310f);

        // What GumService's window fit does on a resize.
        service.CanvasHeight = 200;
        service.Root.UpdateLayout();

        screen.AbsoluteHeight.ShouldBe(200f);
        window.MaxHeight.ShouldBe(150f);
        window.AbsoluteHeight.ShouldBe(150f);
        service.Root.Children.Remove(screen);
    }

    // Card: TitleText sized to its text; Card.Width = TitleText.AbsoluteWidth + 20.
    private static GraphicalUiElement BuildCard()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave card = VariableReferenceLiveReadTests.NewComponent(project, "Card", "Container", false, null);
        card.Instances.Add(new InstanceSave { Name = "TitleText", BaseType = "Text", ParentContainer = card });
        StateSave state = card.DefaultState!;
        state.Variables.Add(new VariableSave { Name = "TitleText.WidthUnits", Type = "DimensionUnitType", Value = DimensionUnitType.RelativeToChildren, SetsValue = true });
        VariableReferenceLiveReadTests.Store(state, "TitleText.Width", 0f);
        state.Variables.Add(new VariableSave { Name = "TitleText.Text", Type = "string", Value = "Hi", SetsValue = true });
        AddRow(state, "VariableReferences", "Width = TitleText.AbsoluteWidth + 20");
        return card.ToGraphicalUiElement();
    }

    [Fact]
    public void InstanceTextChanged_RowReadingItsAbsoluteWidth_Reapplies()
    {
        GraphicalUiElement card = BuildCard();
        Gum.GueDeriving.TextRuntime title = (Gum.GueDeriving.TextRuntime)card.GetGraphicalUiElementByName("TitleText")!;
        card.Width.ShouldBe(title.AbsoluteWidth + 20);

        title.Text = "A much longer title here";

        card.Width.ShouldBe(title.AbsoluteWidth + 20);
    }

    // Grow: Target.Width = Target.AbsoluteWidth + 1, so each run of the row adds one.
    private static GraphicalUiElement BuildGrowingTarget()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Grow", "Container", true, "Width = Target.AbsoluteWidth + 1");
        VariableReferenceLiveReadTests.Store(component.DefaultState!, "Target.Width", 10f);
        return component.ToGraphicalUiElement();
    }

    [Fact]
    public void RowWritingTheSizeItReads_OneLayout_RunsOnce()
    {
        GraphicalUiElement grow = BuildGrowingTarget();
        GraphicalUiElement target = grow.GetGraphicalUiElementByName("Target")!;
        float afterBuild = target.Width;

        grow.UpdateLayout();

        target.Width.ShouldBe(afterBuild + 1);
    }

    [Fact]
    public void UnrelatedVariableSetOnTheOwner_DoesNotRerunALiveLayoutRow()
    {
        GraphicalUiElement grow = BuildGrowingTarget();
        GraphicalUiElement target = grow.GetGraphicalUiElementByName("Target")!;
        float afterBuild = target.Width;

        // A custom variable no row reads; setting it lays nothing out.
        grow.SetProperty("Progress", 5f);

        target.Width.ShouldBe(afterBuild);
    }

    // Without Gum.Expressions nothing resolves a laid-out value, Index or the canvas size, so layouts skip these rows.
    // Initializing the package later makes the next layout apply them.
    [Theory]
    [InlineData("X = Source.AbsoluteX", 40f)]
    [InlineData("X = @Index", 1f)]
    [InlineData("X = GraphicalUiElement.CanvasWidth", 500f)]
    public void LiveLayoutRow_WithoutGumExpressions_NeverAppliesUntilThePackageIsInitialized(string row, float withPackage)
    {
        float oldCanvasWidth = GraphicalUiElement.CanvasWidth;
        try
        {
            GumProjectSave project = VariableReferenceLiveReadTests.NewProject(false);
            ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Lay", "Container", true, row);
            VariableReferenceLiveReadTests.Store(component.DefaultState!, "Source.X", 30f);
            VariableReferenceLiveReadTests.Store(component.DefaultState!, "Target.X", 7f);
            GraphicalUiElement lay = component.ToGraphicalUiElement();
            GraphicalUiElement target = lay.GetGraphicalUiElementByName("Target")!;
            lay.GetGraphicalUiElementByName("Source")!.X = 40;
            GraphicalUiElement.CanvasWidth = 500;

            lay.UpdateLayout();
            target.X.ShouldBe(7f);

            Gum.Expressions.GumExpressionService.Initialize();
            lay.UpdateLayout();
            target.X.ShouldBe(withPackage);
        }
        finally
        {
            GraphicalUiElement.CanvasWidth = oldCanvasWidth;
        }
    }

    // Item: X = Index * 10, its own position among its parent's children.
    private static ComponentSave NewIndexedItem(GumProjectSave project)
    {
        ComponentSave item = VariableReferenceLiveReadTests.NewComponent(project, "Item", "Container", false, null);
        AddRow(item.DefaultState!, "VariableReferences", "X = Index * 10");
        return item;
    }

    [Fact]
    public void SiblingInsertedRemovedOrMoved_RowReadingOwnIndex_Reapplies()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave itemSave = NewIndexedItem(project);
        ContainerRuntime holder = new ContainerRuntime();
        GraphicalUiElement a = itemSave.ToGraphicalUiElement();
        GraphicalUiElement b = itemSave.ToGraphicalUiElement();
        holder.Children.Add(a);
        holder.Children.Add(b);
        a.X.ShouldBe(0f);
        b.X.ShouldBe(10f);

        holder.Children.Insert(0, new ContainerRuntime());
        a.X.ShouldBe(10f);
        b.X.ShouldBe(20f);

        holder.Children.RemoveAt(0);
        a.X.ShouldBe(0f);
        b.X.ShouldBe(10f);

        holder.Children.Move(1, 0);
        b.X.ShouldBe(0f);
        a.X.ShouldBe(10f);
    }

    [Fact]
    public void Reparented_RowReadingOwnIndex_ReadsTheNewPosition()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave itemSave = NewIndexedItem(project);
        ContainerRuntime first = new ContainerRuntime();
        ContainerRuntime second = new ContainerRuntime();
        second.Children.Add(new ContainerRuntime());
        second.Children.Add(new ContainerRuntime());
        GraphicalUiElement item = itemSave.ToGraphicalUiElement();
        first.Children.Add(item);
        item.X.ShouldBe(0f);

        item.Parent = second;

        item.X.ShouldBe(20f);
    }

    [Fact]
    public void SiblingInsertedBeforeAnInstance_ContainerRowReadingItsIndex_Reapplies()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave list = VariableReferenceLiveReadTests.NewComponent(project, "List", "Container", true, null);
        AddRow(list.DefaultState!, "Target.VariableReferences", "X = @Index * 10");
        GraphicalUiElement listGue = list.ToGraphicalUiElement();
        GraphicalUiElement target = listGue.GetGraphicalUiElementByName("Target")!;
        target.X.ShouldBe(10f);

        listGue.Children.Insert(0, new ContainerRuntime());

        target.X.ShouldBe(20f);
    }

    // A window sized to its 500-tall content, capped to the canvas: Window.MaxHeight = GraphicalUiElement.CanvasHeight - 50.
    private static GraphicalUiElement BuildScreenWithWindowCappedToCanvas()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave screen = VariableReferenceLiveReadTests.NewComponent(project, "Screenish", "Container", false, null);
        screen.Instances.Add(new InstanceSave { Name = "Window", BaseType = "Container", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Content", BaseType = "Container", ParentContainer = screen });
        StateSave state = screen.DefaultState!;
        state.Variables.Add(new VariableSave { Name = "Window.HeightUnits", Type = "DimensionUnitType", Value = DimensionUnitType.RelativeToChildren, SetsValue = true });
        VariableReferenceLiveReadTests.Store(state, "Window.Height", 0f);
        state.Variables.Add(new VariableSave { Name = "Content.Parent", Type = "string", Value = "Window", SetsValue = true });
        VariableReferenceLiveReadTests.Store(state, "Content.Height", 500f);
        AddRow(state, "Window.VariableReferences", "MaxHeight = GraphicalUiElement.CanvasHeight - 50");
        return screen.ToGraphicalUiElement();
    }

    // The same cap on a component's own row, with the component placed in a screen.
    private static GraphicalUiElement BuildScreenWithDialogCappedToCanvas()
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(true);
        ComponentSave dialog = VariableReferenceLiveReadTests.NewComponent(project, "Dialog", "Container", false, null);
        dialog.Instances.Add(new InstanceSave { Name = "Content", BaseType = "Container", ParentContainer = dialog });
        StateSave dialogState = dialog.DefaultState!;
        dialogState.Variables.Add(new VariableSave { Name = "HeightUnits", Type = "DimensionUnitType", Value = DimensionUnitType.RelativeToChildren, SetsValue = true });
        VariableReferenceLiveReadTests.Store(dialogState, "Height", 0f);
        VariableReferenceLiveReadTests.Store(dialogState, "Content.Height", 500f);
        AddRow(dialogState, "VariableReferences", "MaxHeight = GraphicalUiElement.CanvasHeight - 50");

        ComponentSave screen = VariableReferenceLiveReadTests.NewComponent(project, "Screenish", "Container", false, null);
        screen.Instances.Add(new InstanceSave { Name = "Dialog", BaseType = "Dialog", ParentContainer = screen });
        return screen.ToGraphicalUiElement();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CanvasResized_ThroughGumServiceRoot_MaxHeightReadingCanvasHeightFollows(bool rowOnComponent)
    {
        Gum.GumService service = Gum.GumService.Default;
        service.CanvasHeight = 360;
        service.Root.UpdateLayout();
        GraphicalUiElement screen = rowOnComponent ? BuildScreenWithDialogCappedToCanvas() : BuildScreenWithWindowCappedToCanvas();
        GraphicalUiElement window = screen.GetGraphicalUiElementByName(rowOnComponent ? "Dialog" : "Window")!;
        service.Root.Children.Add(screen);
        window.MaxHeight.ShouldBe(310f);
        window.AbsoluteHeight.ShouldBe(310f);

        // What GumService's window fit does on a resize.
        service.CanvasHeight = 200;
        service.Root.UpdateLayout();

        window.MaxHeight.ShouldBe(150f);
        window.AbsoluteHeight.ShouldBe(150f);
        service.Root.Children.Remove(screen);
    }
}
