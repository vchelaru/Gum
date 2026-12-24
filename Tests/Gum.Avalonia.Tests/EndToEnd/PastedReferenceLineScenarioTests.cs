using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A pasted reference line stores what it gives in its new place, as if it had been typed there. Card has Src (X = 100) and
/// F with <c>Width = Src.X</c>. Other has its own Src (X = 30), Big inherits from Other (X = 50) and Huge from Big (X = 70).
/// </summary>
[Trait("Category", "EndToEnd")]
public class PastedReferenceLineScenarioTests
{
    [AvaloniaFact]
    public void IntoAnotherElement_StoresTheNewValue_ThereAndInWhatInheritsFromIt()
    {
        using ProjectTreeHarness tree = Build();
        Copy(tree, "Card", "F");

        PasteUndoRedo(tree, "Other", () =>
        {
            Stored(tree, "Other", "F.Width").ShouldBe(30f);
            Stored(tree, "Big", "F.Width").ShouldBe(50f);
            Stored(tree, "Huge", "F.Width").ShouldBe(70f);
        });
    }

    [AvaloniaFact]
    public void SeveralInstances_EachStoreTheirOwnResult()
    {
        using ProjectTreeHarness tree = Build();
        AddLines(tree, "Card", "G", "Height = F.Width * 2");
        Copy(tree, "Card", "F", "G");

        PasteUndoRedo(tree, "Other", () =>
        {
            Stored(tree, "Other", "F.Width").ShouldBe(30f);
            Stored(tree, "Other", "G.Height").ShouldBe(60f);
            Stored(tree, "Huge", "G.Height").ShouldBe(140f);
        });
    }

    // The copied Src becomes Src1 and keeps its X, so the line, renamed with it, gives what it gave.
    [AvaloniaFact]
    public void PastedWithItsSource_FollowsTheRenamedCopy()
    {
        using ProjectTreeHarness tree = Build();
        Copy(tree, "Card", "Src", "F");

        PasteUndoRedo(tree, "Other", () =>
        {
            Lines(tree, "Other", "F").ShouldBe(new[] { "Width = Src1.X" });
            Stored(tree, "Other", "F.Width").ShouldBe(100f);
            Stored(tree, "Big", "F.Width").ShouldBeNull();
        });
    }

    [AvaloniaFact]
    public void IntoTheSameElement_AfterTheSourceChanged_StoresTheNewValue()
    {
        using ProjectTreeHarness tree = Build();
        Copy(tree, "Card", "F");
        Type(tree, "Card", "Src", "X", "45");

        PasteUndoRedo(tree, "Card", () => Stored(tree, "Card", "F1.Width").ShouldBe(45f));
    }

    [AvaloniaFact]
    public void InACategoryState_AfterTheSourceChanged_StoresTheNewValueInThatState()
    {
        using ProjectTreeHarness tree = Build();
        ComponentSave card = Component(tree, "Card");
        StateSave wide = tree.Project.AddState(card, tree.Project.AddCategory(card, "Look"), "Wide");
        InstanceSave follower = card.GetInstance("F")!;
        SelectInState(tree, follower, wide);
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Src.X + 1");
        SelectInState(tree, follower, wide);
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        Type(tree, "Card", "Src", "X", "45");
        SelectInState(tree, follower, wide);

        UndoRedo(tree, () => tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control), () =>
        {
            StateSave state = Component(tree, "Card").Categories.Single().States.Single();
            state.GetValue("F1.Height").ShouldBe(46f);
            tree.Grid.ReadSaved(Component(tree, "Card")).Categories.Single().States.Single().GetValue("F1.Height").ShouldBe(46f);
            Stored(tree, "Card", "F1.Width").ShouldBe(45f);
        });
    }

    [AvaloniaFact]
    public void ColorLine_StoresEveryChannel()
    {
        using ProjectTreeHarness tree = Build();
        foreach ((string component, int red) in new[] { ("Card", 10), ("Other", 200) })
        {
            AddInstance(tree, component, "Paint", "Sprite");
            Component(tree, component).DefaultState!.SetValue("Paint.Red", red, "int");
            Component(tree, component).DefaultState!.SetValue("Paint.Blue", red + 1, "int");
        }
        AddInstance(tree, "Card", "Tinted", "Sprite");
        tree.SaveAll();
        Select(tree, "Card", "Tinted");
        tree.Grid.TypeLinesAndApply("VariableReferences", "Color = Paint.Color");
        Stored(tree, "Card", "Tinted.Red").ShouldBe(10);
        Copy(tree, "Card", "Tinted");

        PasteUndoRedo(tree, "Other", () =>
        {
            Stored(tree, "Other", "Tinted.Red").ShouldBe(200);
            Stored(tree, "Other", "Tinted.Blue").ShouldBe(201);
        });
    }

    [AvaloniaFact]
    public void LineReadingAnotherElement_AfterThatChanged_StoresTheNewValue()
    {
        using ProjectTreeHarness tree = Build();
        AddLines(tree, "Card", "G", "Width = Components/Huge.Src.X");
        Copy(tree, "Card", "G");
        Type(tree, "Huge", "Src", "X", "75");

        PasteUndoRedo(tree, "Other", () => Stored(tree, "Other", "G.Width").ShouldBe(75f));
    }

    [AvaloniaFact]
    public void LineReadingAFormsProperty_StoresTheNewValue()
    {
        using ProjectTreeHarness tree = Build();
        BehaviorSave behavior = new BehaviorSave { Name = "SliderBehavior" };
        // Only in memory, so the project check doesn't find the behavior's file.
        behavior.FormsProperties.Add(new VariableSave { Type = "double", Name = "Minimum", Value = 7.0 });
        tree.Project.Project.Behaviors.Add(behavior);
        tree.Project.AddComponent("Slider").Behaviors.Add(new ElementBehaviorReference { BehaviorName = "SliderBehavior" });
        AddInstance(tree, "Card", "Bar", "Slider");
        AddInstance(tree, "Other", "Bar", "Slider");
        Component(tree, "Card").DefaultState!.SetValue("Bar.Minimum", 12.0, "double");
        tree.SaveAll();
        AddLines(tree, "Card", "G", "Width = Bar.Minimum");
        Stored(tree, "Card", "G.Width").ShouldBe(12f);
        Copy(tree, "Card", "G");

        PasteUndoRedo(tree, "Other", () => Stored(tree, "Other", "G.Width").ShouldBe(7f), checksProject: false);
    }

    [AvaloniaFact]
    public void LineWhoseSourceIsNotThere_KeepsTheLineAndTheValue()
    {
        using ProjectTreeHarness tree = Build();
        tree.Project.AddComponent("Empty");
        tree.TreeManager.RefreshUi();
        tree.SaveAll();
        Copy(tree, "Card", "F");

        tree.Click(tree.NodeFor(Component(tree, "Empty")));
        UndoRedo(tree, () => tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control), () =>
        {
            Lines(tree, "Empty", "F").ShouldBe(new[] { "Width = Src.X" });
            Stored(tree, "Empty", "F.Width").ShouldBe(100f);
        }, checksProject: false);
    }

    [AvaloniaFact]
    public void CutAndPaste_StoresTheNewValue()
    {
        using ProjectTreeHarness tree = Build();
        Select(tree, "Card", "F");
        tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);

        PasteUndoRedo(tree, "Other", () => Stored(tree, "Other", "F.Width").ShouldBe(30f));
    }

    [AvaloniaFact]
    public void PastedChildren_StoreWhatTheyGiveInTheNewParent()
    {
        using ProjectTreeHarness tree = Build();
        AddInstance(tree, "Card", "Box", "Container");
        AddLines(tree, "Card", "Kid", "Width = Src.X", "Height = Box.X");
        Select(tree, "Card", "Kid");
        tree.Grid.PickComboItem("Parent", "Box");
        Copy(tree, "Card", "Box");

        PasteUndoRedo(tree, "Other", () =>
        {
            Stored(tree, "Other", "Kid.Parent").ShouldBe("Box");
            Stored(tree, "Other", "Kid.Width").ShouldBe(30f);
            Stored(tree, "Huge", "Kid.Width").ShouldBe(70f);
        });
    }

    // Other's G already reads F, which was cut and comes back from Card with another width. The other line in G stays as it is.
    [AvaloniaTheory]
    [InlineData(true, 30f)]
    [InlineData(false, 64f)]
    public void AnInstanceThatALineThereReads_UpdatesThatLine(bool pastedHasLine, float expected)
    {
        using ProjectTreeHarness tree = Build();
        if (!pastedHasLine)
        {
            AddInstance(tree, "Card", "Plain", "Container");
            Type(tree, "Card", "Plain", "Width", "64");
        }
        string name = pastedHasLine ? "F" : "Plain";
        AddInstance(tree, "Other", name, "Container");
        AddLines(tree, "Other", "G", $"Height = {name}.Width");
        Select(tree, "Other", name);
        tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
        Copy(tree, "Card", name);

        PasteUndoRedo(tree, "Other", () => Stored(tree, "Other", "G.Height").ShouldBe(expected));
    }

    // Main sets Other's own Width on its instance, so a pasted line that reads it gives another value there.
    [AvaloniaFact]
    public void InstancesOfTheTarget_StoreTheirOwnResult_AndUndoRemovesIt()
    {
        using ProjectTreeHarness tree = Build();
        tree.Project.AddInstance(tree.Project.AddScreen("Main"), "OtherInst", "Other");
        tree.TreeManager.RefreshUi();
        ScreenSave Main() => tree.Project.Project.Screens.Single(item => item.Name == "Main");
        tree.Click(tree.NodeFor(Main().Instances.Single()));
        tree.Grid.TypeAndEnter("Width", "77");
        Type(tree, "Other", null, "Width", "33");
        AddLines(tree, "Card", "G", "Height = Width");
        Copy(tree, "Card", "G");

        PasteUndoRedo(tree, "Other", () =>
        {
            Stored(tree, "Other", "G.Height").ShouldBe(33f);
            Main().DefaultState!.GetValue("OtherInst.G.Height").ShouldBe(77f);
            tree.Grid.ReadSaved(Main()).DefaultState!.GetValue("OtherInst.G.Height").ShouldBe(77f);
        });
    }

    [AvaloniaFact]
    public void DraggedIntoAnotherElement_StoresTheNewValue()
    {
        using ProjectTreeHarness tree = Build();

        UndoRedo(tree, () => tree.Drag(tree.NodeFor(Component(tree, "Card").GetInstance("F")!), tree.NodeFor(Component(tree, "Other"))), () =>
        {
            Stored(tree, "Other", "F.Width").ShouldBe(30f);
            Stored(tree, "Big", "F.Width").ShouldBe(50f);
        });
    }

    // The value comes from the layout of the element the line lands in, so this needs the real canvas.
    [Theory]
    [NeedsDisplay]
    [InlineData(true)]
    [InlineData(false)]
    public void LineReadingALaidOutValue_StoresTheNewValue(bool drag)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            foreach ((string component, string width) in new[] { ("Card", "100"), ("Other", "30") })
            {
                tree.Project.AddComponent(component);
                AddInstance(tree, component, "Src", "Container");
                Type(tree, component, "Src", "Width", width);
            }
            AddLines(tree, "Card", "F", "Width = Src.AbsoluteWidth");
            tree.SaveAll();
            Stored(tree, "Card", "F.Width").ShouldBe(100f);

            void Check() => Stored(tree, "Other", "F.Width").ShouldBe(30f);
            if (drag)
            {
                UndoRedo(tree, () => tree.Drag(tree.NodeFor(Component(tree, "Card").GetInstance("F")!), tree.NodeFor(Component(tree, "Other"))), Check);
            }
            else
            {
                Copy(tree, "Card", "F");
                PasteUndoRedo(tree, "Other", Check);
            }
        });
    }

    // Count is an int and Height a float, and a float variable that holds an int can't be built.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void LineReadingAnIntOfTheTarget_StoresAFloatInItsInstances(bool paste)
    {
        using ProjectTreeHarness tree = Build();
        foreach ((string component, int count) in new[] { ("Card", 3), ("Other", 4) })
        {
            Component(tree, component).DefaultState!.Variables.Add(
                new VariableSave { Name = "Count", Type = "int", Value = count, SetsValue = true, IsCustomVariable = true });
        }
        ScreenSave main = tree.Project.AddScreen("Main");
        InstanceSave inside = tree.Project.AddInstance(main, "In", "Other");
        main.DefaultState!.SetValue("In.Count", 9, inside, "int");
        AddInstance(tree, "Other", "Box", "Container");
        tree.SaveAll();
        ScreenSave Main() => tree.Project.Project.Screens.Single(item => item.Name == "Main");
        void Check(float expected)
        {
            Main().DefaultState!.GetValue("In.Box1.Height").ShouldBe(paste ? expected : null);
            Main().DefaultState!.GetValue("In.Box.Height").ShouldBe(paste ? null : expected);
            ProjectOracles.BuildAsTheCanvasDoes(Main()).GetGraphicalUiElementByName("In")!
                .GetGraphicalUiElementByName(paste ? "Box1" : "Box")!.Height.ShouldBe(expected);
        }
        if (paste)
        {
            AddLines(tree, "Card", "Box", "Height = Count");
            Copy(tree, "Card", "Box");
            PasteUndoRedo(tree, "Other", () => Check(9f));
        }
        else
        {
            Select(tree, "Other", "Box");
            UndoRedo(tree, () => tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Components/Other.Count"), () => Check(9f));

            // Typing the int on the instance carries it the same way.
            tree.Click(tree.NodeFor(Main().Instances.Single()));
            UndoRedo(tree, () => tree.Grid.TypeAndEnter("Count", "11"), () => Check(11f));
        }
    }

    // Huge changes between the copy and the paste.
    [AvaloniaFact]
    public void PastedComponent_StoresWhatItsLinesGiveNow()
    {
        using ProjectTreeHarness tree = Build();
        AddLines(tree, "Card", "G", "Width = Components/Huge.Src.X");
        tree.Click(tree.NodeFor(Component(tree, "Card")));
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        Type(tree, "Huge", "Src", "X", "75");

        UndoRedo(tree, () =>
        {
            tree.Click(tree.RootNode("Components"));
            tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
        }, () =>
        {
            Stored(tree, "Card1", "G.Width").ShouldBe(75f);
            Stored(tree, "Card1", "F.Width").ShouldBe(100f);
        });
    }

    [AvaloniaTheory]
    [InlineData(CopyType.State)]
    [InlineData(CopyType.Category)]
    public void PastedStateOrCategory_StoresWhatItsLinesGiveNow(CopyType copyType)
    {
        using ProjectTreeHarness tree = Build();
        ComponentSave card = Component(tree, "Card");
        StateSaveCategory look = tree.Project.AddCategory(card, "Look");
        StateSave wide = tree.Project.AddState(card, look, "Wide");
        SelectInState(tree, card.GetInstance("F")!, wide);
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Src.X + 1");
        ICopyPasteLogic copyPaste = TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>();
        void SelectSource()
        {
            tree.Click(tree.NodeFor(Component(tree, "Card")));
            StateSaveCategory category = Component(tree, "Card").Categories.First();
            tree.SelectedState.SelectedStateCategorySave = category;
            if (copyType == CopyType.State)
            {
                tree.SelectedState.SelectedStateSave = category.States.First();
            }
        }
        SelectSource();
        copyPaste.OnCopy(copyType);
        Type(tree, "Card", "Src", "X", "45");
        SelectSource();

        UndoRedo(tree, () => copyPaste.OnPaste(copyType), () =>
        {
            Component(tree, "Card").Categories.Last().States.Last().GetValue("F.Height").ShouldBe(46f);
            tree.Grid.ReadSaved(Component(tree, "Card")).Categories.Last().States.Last().GetValue("F.Height").ShouldBe(46f);
        });
    }

    // An old value elsewhere in the project is no business of a paste that no line depends on.
    [AvaloniaFact]
    public void PastingAnInstanceNoLineDependsOn_LeavesOtherLinesAlone()
    {
        using ProjectTreeHarness tree = Build();
        AddLines(tree, "Other", "G", "Width = Src.X");
        Component(tree, "Other").DefaultState!.SetValue("G.Width", 999f, "float");
        tree.SaveAll();
        AddInstance(tree, "Card", "Plain", "Container");
        Copy(tree, "Card", "Plain");

        PasteUndoRedo(tree, "Other", () => Stored(tree, "Other", "G.Width").ShouldBe(999f));
    }

    private static ProjectTreeHarness Build()
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Card");
        tree.Project.AddComponent("Other");
        AddInstance(tree, "Card", "Src", "Container");
        Type(tree, "Card", "Src", "X", "100");
        AddLines(tree, "Card", "F", "Width = Src.X");
        AddInstance(tree, "Other", "Src", "Container");
        Type(tree, "Other", "Src", "X", "30");
        InheritedReferenceScenarioTests.AddDerived(tree, "Big", "Other");
        InheritedReferenceScenarioTests.AddDerived(tree, "Huge", "Big");
        Type(tree, "Big", "Src", "X", "50");
        Type(tree, "Huge", "Src", "X", "70");
        tree.SaveAll();
        Stored(tree, "Card", "F.Width").ShouldBe(100f);
        return tree;
    }

    private static void AddInstance(ProjectTreeHarness tree, string component, string name, string type)
    {
        tree.Click(tree.NodeFor(Component(tree, component)));
        tree.Project.AddInstance(Component(tree, component), name, type);
        tree.TreeManager.RefreshUi();
    }

    // Adds the instance name with the lines.
    private static void AddLines(ProjectTreeHarness tree, string component, string name, params string[] lines)
    {
        AddInstance(tree, component, name, "Container");
        Select(tree, component, name);
        tree.Grid.TypeLinesAndApply("VariableReferences", lines);
    }

    private static void Type(ProjectTreeHarness tree, string component, string? instance, string variable, string value)
    {
        if (instance == null)
        {
            tree.Click(tree.NodeFor(Component(tree, component)));
        }
        else
        {
            Select(tree, component, instance);
        }
        tree.SelectedState.SelectedStateSave = Component(tree, component).DefaultState;
        tree.SelectedState.SelectedInstance = instance == null ? null : Component(tree, component).GetInstance(instance);
        tree.Grid.TypeAndEnter(variable, value);
    }

    private static void Select(ProjectTreeHarness tree, string component, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            tree.Click(tree.NodeFor(Component(tree, component).GetInstance(names[i])!), i == 0 ? RawInputModifiers.None : RawInputModifiers.Control);
        }
    }

    private static void SelectInState(ProjectTreeHarness tree, InstanceSave instance, StateSave state)
    {
        tree.Click(tree.NodeFor(instance));
        tree.SelectedState.SelectedStateSave = state;
        tree.SelectedState.SelectedInstance = instance;
    }

    private static void Copy(ProjectTreeHarness tree, string component, params string[] names)
    {
        Select(tree, component, names);
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
    }

    private static void PasteUndoRedo(ProjectTreeHarness tree, string target, Action check, bool checksProject = true)
    {
        tree.Click(tree.NodeFor(Component(tree, target)));
        UndoRedo(tree, () => tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control), check, checksProject);
    }

    // Runs the edit as one step, checks it, and checks that undo and redo restore every file.
    private static void UndoRedo(ProjectTreeHarness tree, Action edit, Action check, bool checksProject = true)
    {
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;

        edit();

        check();
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        ProjectFileSnapshot after = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "one undo takes the paste back");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(after, "redo repeats the paste");
        check();
        if (checksProject)
        {
            tree.AssertOracles();
            check();
        }
    }

    private static ComponentSave Component(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(item => item.Name == name);

    private static string[] Lines(ProjectTreeHarness tree, string component, string instance) =>
        Component(tree, component).DefaultState!.GetVariableListSave(instance + ".VariableReferences")!.ValueAsIList.Cast<string>().ToArray();

    // The stored value, after checking that the file holds the same.
    private static object? Stored(ProjectTreeHarness tree, string component, string variable)
    {
        ComponentSave element = Component(tree, component);
        object? value = VariableGridHarness.StoredValue(element, variable);
        VariableGridHarness.StoredValue(tree.Grid.ReadSaved(element), variable).ShouldBe(value, component + "." + variable);
        return value;
    }
}
