using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.TestsCommon;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Performance;

/// <summary>
/// Setting a variable that no reference reads must cost nothing, even on a component that has references
/// (ADR 0022): SetProperty runs on every state change of every element.
/// </summary>
public class ReferenceReevaluationAllocationTests : BaseTestClass
{
    public ReferenceReevaluationAllocationTests()
    {
        StandardElementsManager.Self.Initialize();
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Fact]
    public void SetProperty_VariableNoReferenceReads_IsZeroAllocation()
    {
        ComponentSave element = new ComponentSave { Name = "Wave", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        element.States.Add(state);
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        list.Value.Add("Y = Progress * 10");
        state.VariableLists.Add(list);
        element.Instances.Add(new InstanceSave { Name = "Child", BaseType = "Container", ParentContainer = element });
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(element);
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(StandardElementsManager.Self.GetDefaultStateFor("Container"));
        container.DefaultState!.ParentContainer = container;
        project.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave = project;
        GraphicalUiElement gue = element.ToGraphicalUiElement();
        GraphicalUiElement child = gue.GetGraphicalUiElementByName("Child")!;
        object rotation = 15f;
        bool toggle = false;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                gue.SetProperty("Rotation", rotation);
                child.SetProperty("Rotation", rotation);
                // Typed properties report without boxing when nothing reads them.
                gue.Width = toggle ? 10 : 20;
                child.Rotation = toggle ? 10 : 20;
                toggle = !toggle;
            },
            warmupIterations: 50,
            measuredIterations: 500);

        result.TotalBytes.ShouldBe(0);
    }

    // Bytes per frame the two valid rows below allocate on a live update, which reads and writes the live objects
    // directly. A game runs this every time a read variable changes, so a change here must not grow it. The change
    // report is rented and its name is the one the row reads, so what remains is boxing the float.
    private const long ValidRowBytesPerFrame = 72;

    [Fact]
    public void SetProperty_VariableAValidPlainReferenceReads_AllocatesNoMoreThanTheRowsDid()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ComponentSave element = new ComponentSave { Name = "Pair", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        element.States.Add(state);
        element.Instances.Add(new InstanceSave { Name = "Source", BaseType = "Container", ParentContainer = element });
        element.Instances.Add(new InstanceSave { Name = "Target", BaseType = "Container", ParentContainer = element });
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Target.VariableReferences" };
        list.Value.Add("Width = Source.Width");
        list.Value.Add("MinWidth = Source.Width");
        state.VariableLists.Add(list);
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(element);
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(StandardElementsManager.Self.GetDefaultStateFor("Container")!);
        container.DefaultState!.ParentContainer = container;
        project.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave = project;
        GraphicalUiElement gue = element.ToGraphicalUiElement();
        GraphicalUiElement source = gue.GetGraphicalUiElementByName("Source")!;
        GraphicalUiElement target = gue.GetGraphicalUiElementByName("Target")!;
        bool toggle = false;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                source.Width = toggle ? 10 : 20;
                toggle = !toggle;
            },
            warmupIterations: 50,
            measuredIterations: 500);

        target.Width.ShouldBe(toggle ? 20f : 10f);
        result.BytesPerIteration.ShouldBeLessThanOrEqualTo(ValidRowBytesPerFrame, $"measured {result.BytesPerIteration} bytes per frame");
    }

    // The re-run after layout of rows reading a laid-out value or Index (#8890) costs nothing on an element whose
    // rows read neither, however often it lays out.
    [Fact]
    public void UpdateLayout_RowsReadNoLayoutValue_IsZeroAllocation()
    {
        ComponentSave element = new ComponentSave { Name = "Wave", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        element.States.Add(state);
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Child.VariableReferences" };
        list.Value.Add("Y = Progress * 10");
        state.VariableLists.Add(list);
        element.Instances.Add(new InstanceSave { Name = "Child", BaseType = "Container", ParentContainer = element });
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(element);
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(StandardElementsManager.Self.GetDefaultStateFor("Container")!);
        container.DefaultState!.ParentContainer = container;
        project.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave = project;
        GraphicalUiElement gue = element.ToGraphicalUiElement();
        GraphicalUiElement child = gue.GetGraphicalUiElementByName("Child")!;
        bool toggle = false;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                gue.Width = toggle ? 10 : 20;
                child.Height = toggle ? 10 : 20;
                gue.UpdateLayout();
                toggle = !toggle;
            },
            warmupIterations: 50,
            measuredIterations: 500);

        result.TotalBytes.ShouldBe(0);
    }

    // Bytes per layout a row reading only a laid-out value (X = Source.AbsoluteX) costs without Gum.Expressions. It
    // re-runs after every layout of its owner and reads and writes the live objects directly.
    private const long PlainLiveLayoutRowBytesPerLayout = 88;

    [Fact]
    public void UpdateLayout_RowReadsOnlyAnAbsoluteValueWithoutGumExpressions_AllocatesNoMoreThanTheRowDid()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ComponentSave element = NewPair("Lay", "X = Source.AbsoluteX");
        GraphicalUiElement gue = element.ToGraphicalUiElement();
        GraphicalUiElement target = gue.GetGraphicalUiElementByName("Target")!;
        bool toggle = false;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                gue.X = toggle ? 10 : 20;
                gue.UpdateLayout();
                toggle = !toggle;
            },
            warmupIterations: 50,
            measuredIterations: 500);

        // The row applies: Target follows where the moved element puts Source.
        target.X.ShouldBe(gue.X);
        gue.X.ShouldNotBe(0f);
        result.BytesPerIteration.ShouldBeLessThanOrEqualTo(PlainLiveLayoutRowBytesPerLayout, $"measured {result.BytesPerIteration} bytes per layout");
    }


    // Bytes per layout a row reading only the target's own Index costs without Gum.Expressions, however many elements
    // the project holds. The authored-value lookup runs only when something declares Index.
    private const long PlainIndexRowBytesPerLayout = 176;

    [Fact]
    public void UpdateLayout_RowReadsOnlyIndexWithoutGumExpressions_AllocatesNoMoreThanTheRowDid()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ComponentSave element = NewPair("Lay", "AutoGridHorizontalCells = @Index");
        AddPaddingComponents(300);
        GraphicalUiElement gue = element.ToGraphicalUiElement();
        GraphicalUiElement target = gue.GetGraphicalUiElementByName("Target")!;
        bool toggle = false;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                gue.Width = toggle ? 10 : 20;
                gue.UpdateLayout();
                toggle = !toggle;
            },
            warmupIterations: 50,
            measuredIterations: 500);

        target.AutoGridHorizontalCells.ShouldBe(1);
        result.BytesPerIteration.ShouldBeLessThanOrEqualTo(PlainIndexRowBytesPerLayout, $"measured {result.BytesPerIteration} bytes per layout");
    }

    // Without Gum.Expressions arithmetic on a laid-out value can never apply, so a layout does not evaluate it.
    [Fact]
    public void UpdateLayout_RowComputesWithAnAbsoluteValueWithoutGumExpressions_IsZeroAllocation()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ComponentSave element = NewPair("Lay", "X = Source.AbsoluteX * 2 + 1");
        GraphicalUiElement gue = element.ToGraphicalUiElement();
        GraphicalUiElement source = gue.GetGraphicalUiElementByName("Source")!;
        bool toggle = false;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                gue.Width = toggle ? 10 : 20;
                source.X = toggle ? 3 : 4;
                gue.UpdateLayout();
                toggle = !toggle;
            },
            warmupIterations: 50,
            measuredIterations: 500);

        result.TotalBytes.ShouldBe(0);
    }

    // Without Gum.Expressions an expression row can never apply, so a change to what it reads evaluates nothing,
    // whether reported by a setter (of an instance or of the element itself) or explicitly.
    [Fact]
    public void VariableChanged_OnlyAnExpressionRowReadsItWithoutGumExpressions_IsZeroAllocation()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ComponentSave element = NewPair("Expr", "Height = Source.Height * 2 + 1");
        VariableListSave<string> ownRows = new VariableListSave<string> { Type = "string", Name = "VariableReferences" };
        ownRows.Value.Add("Y = Width * 2 + 1");
        element.DefaultState!.VariableLists.Add(ownRows);
        GraphicalUiElement gue = element.ToGraphicalUiElement();
        GraphicalUiElement source = gue.GetGraphicalUiElementByName("Source")!;
        List<VariableSave> changed = new List<VariableSave> { new VariableSave { Name = "Source.Height", Value = 5f, SetsValue = true } };
        bool toggle = false;

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                source.Height = toggle ? 10 : 20;
                gue.Width = toggle ? 10 : 20;
                gue.NotifyVariablesChanged(changed);
                toggle = !toggle;
            },
            warmupIterations: 50,
            measuredIterations: 500);

        result.TotalBytes.ShouldBe(0);
    }

    // Every evaluation of a row rewrites its right side. Instance names that are already identifiers need no encoding,
    // so only the enumerator of the names is allocated.
    [Fact]
    public void ResolveOwnerPrefix_IdentifierInstanceNamesAndNoOwnerPrefix_AllocatesOnlyTheNameEnumerator()
    {
        string[] instanceNames = { "Source", "Target", "Label1" };

        AllocationResult result = AllocationMeasurer.Measure(
            () => ElementSaveExtensions.ResolveOwnerPrefix("Source.Width", "Target", instanceNames),
            warmupIterations: 50,
            measuredIterations: 500);

        result.BytesPerIteration.ShouldBeLessThanOrEqualTo(32, $"measured {result.BytesPerIteration} bytes per call");
    }

    // Components no row reads, so a cost that grows with the project shows up.
    private static void AddPaddingComponents(int count)
    {
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
        for (int i = 0; i < count; i++)
        {
            ComponentSave padding = new ComponentSave { Name = "Padding" + i, BaseType = "Container" };
            padding.States.Add(new StateSave { Name = "Default", ParentContainer = padding });
            project.Components.Add(padding);
        }
    }

    // A component with Source and Target containers and one row on Target.
    private static ComponentSave NewPair(string name, string targetRow)
    {
        ComponentSave element = new ComponentSave { Name = name, BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = element };
        element.States.Add(state);
        element.Instances.Add(new InstanceSave { Name = "Source", BaseType = "Container", ParentContainer = element });
        element.Instances.Add(new InstanceSave { Name = "Target", BaseType = "Container", ParentContainer = element });
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Target.VariableReferences" };
        list.Value.Add(targetRow);
        state.VariableLists.Add(list);
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(element);
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(StandardElementsManager.Self.GetDefaultStateFor("Container")!);
        container.DefaultState!.ParentContainer = container;
        project.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave = project;
        return element;
    }
}
