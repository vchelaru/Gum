using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Graphics;
using Gum.Managers;
using Gum.Services.Dialogs;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// What the tool does after a value is set (file checks and copies, unit conversion, texture
/// coordinates) runs for every selected instance, in that instance's own element (#9518).
/// </summary>
[Trait("Category", "EndToEnd")]
public class MultiInstanceEditScenarioTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnsupportedSourceFile_IsRejectedForEveryInstance(bool twoElements)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        InstanceSave[] pair = SelectPair(tree, "Sprite", twoElements);

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        tree.Grid.TypeAndEnter("SourceFile", "bad.xyz");

        tree.Dialogs.Messages.Count(message => message.Contains("xyz")).ShouldBe(2);
        Values(pair, "SourceFile").ShouldBe(new object?[] { null, null });
    }

    [AvaloniaTheory]
    [InlineData("Sprite", "SourceFile", false)]
    [InlineData("Sprite", "SourceFile", true)]
    [InlineData("Text", "Font", false)]
    [InlineData("Text", "Font", true)]
    public void FileOutsideTheProject_IsCopiedForEveryInstance(string type, string variable, bool twoElements)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string fileName = variable == "Font" ? "Outside.ttf" : "Outside.png";
        string outside = Path.Combine(Path.GetTempPath(), "Gum9518_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            string file = Path.Combine(outside, fileName);
            File.Copy(ExampleImage, file);
            InstanceSave[] pair = SelectPair(tree, type, twoElements);
            Choose(tree, "copy-relative");

            tree.Grid.Member(variable).Value = file;
            tree.Grid.Settle();

            Values(pair, variable).ShouldBe(new object?[] { fileName, fileName });
            File.Exists(Path.Combine(tree.Project.ProjectFolder, fileName)).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData("Make Default on a value", false)]
    [InlineData("Make Default on a value", true)]
    [InlineData("Make Default on a list", false)]
    [InlineData("Make Default on a file", false)]
    [InlineData("reference lines", false)]
    [InlineData("reference lines", true)]
    [InlineData("paste a category", false)]
    [InlineData("color swatch", false)]
    public void ARowActionOnSeveralInstances_IsOneUndoStep(string action, bool twoElements)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        InstanceSave[] pair = SelectPair(tree, "Text", twoElements, (state, name) =>
        {
            state.SetValue(name + ".X", 42f, "float");
            state.SetValue("Width", 42f, "float");
            state.SetValue(name + ".Font", "Inside.ttf", "string");
            state.VariableLists.Add(new VariableListSave<string>
            {
                Name = name + ".VariableReferences",
                Type = "string",
                Value = new List<string> { "// a note" },
            });
        });
        string changed = action switch
        {
            "Make Default on a file" => "Font",
            "color swatch" => "Red",
            "reference lines" => "Y",
            _ => "X",
        };
        if (action == "paste a category")
        {
            tree.Grid.PickCategoryMenuItem("Position", "Copy Values");
            tree.Grid.TypeAndEnter("X", "7");
        }
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        object?[] valuesBefore = Values(pair, changed);
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        switch (action)
        {
            case "Make Default on a value":
                // The only entry a row of several instances has.
                tree.Grid.RowMenu("X").ShouldHaveSingleItem().ShouldStartWith("Make Default");
                tree.Grid.PickRowMenuItem("X", tree.Grid.RowMenu("X").Single());
                Values(pair, "X").ShouldBe(new object?[] { null, null });
                break;
            case "Make Default on a list":
                tree.Grid.PickRowMenuItem("VariableReferences", tree.Grid.RowMenu("VariableReferences").Single());
                pair.ShouldAllBe(instance => instance.ParentContainer!.GetDefaultStateOrThrow().GetVariableListSave(instance.Name + ".VariableReferences") == null);
                break;
            case "Make Default on a file":
                tree.Grid.PickRowMenuItem("Font", tree.Grid.RowMenu("Font").Single());
                Values(pair, "Font").ShouldBe(new object?[] { null, null });
                break;
            case "reference lines":
                tree.Grid.TypeLinesAndApply("VariableReferences", "Y = Width");
                Values(pair, "Y").ShouldBe(new object?[] { 42f, 42f });
                break;
            case "paste a category":
                tree.Grid.PickCategoryMenuItem("Position", "Paste Values");
                Values(pair, "X").ShouldBe(new object?[] { 42f, 42f });
                break;
            case "color swatch":
                tree.Grid.Member("Color").Value = System.Drawing.Color.FromArgb(10, 20, 30);
                Values(pair, "Red").ShouldBe(new object?[] { 10, 10 });
                break;
        }

        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
        ProjectFileSnapshot filesAfter = tree.SnapshotFiles();
        tree.Undo();
        Values(pair, changed).ShouldBe(valuesBefore);
        tree.SnapshotFiles().ShouldMatch(filesBefore, "one undo restores every instance");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(filesAfter, "one redo writes what the action wrote");
        tree.AssertOracles();
    }

    // The canvas tabs sit out here, so the parent is the 800-wide default canvas.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangingUnits_ConvertsEveryInstanceOnce(bool twoElements)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.Project.ConvertVariablesOnUnitTypeChange = true;
        InstanceSave[] pair = SelectPair(tree, "Container", twoElements,
            (state, name) => state.SetValue(name + ".Width", 100f, "float"));

        tree.Grid.PressToggle("WidthUnits", DimensionUnitType.PercentageOfParent);

        Values(pair, "Width").ShouldBe(new object?[] { 12.5f, 12.5f });
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomTextureAddress_FillsTheCoordinatesOfEveryInstance(bool twoElements)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        File.Copy(ExampleImage, Path.Combine(tree.Project.ProjectFolder, "Hero.png"));
        InstanceSave[] pair = SelectPair(tree, "Sprite", twoElements,
            (state, name) => state.SetValue(name + ".SourceFile", "Hero.png", "string"));

        tree.Grid.PickComboItem("TextureAddress", nameof(TextureAddress.Custom));

        System.Drawing.Size size = ImageHeader.GetDimensions(ExampleImage)!.Value;
        Values(pair, "TextureWidth").ShouldBe(new object?[] { size.Width, size.Width });
        Values(pair, "TextureHeight").ShouldBe(new object?[] { size.Height, size.Height });
    }

    // The canvas shows only the first instance's component; the other one's parent is measured all the same.
    [Fact]
    [NeedsDisplay]
    public void ChangingUnits_UsesTheParentSizeOfAnElementTheCanvasDoesNotShow()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            canvas.Project.Project.ConvertVariablesOnUnitTypeChange = true;
            InstanceSave front = AddSized(canvas, "Card", "Front", componentWidth: 400);
            InstanceSave back = AddSized(canvas, "Panel", "Back", componentWidth: 200);
            canvas.Tree.Click(canvas.Tree.NodeFor(front));
            canvas.Tree.Click(canvas.Tree.NodeFor(back), RawInputModifiers.Control);
            canvas.Tree.Grid.Settle();
            int renderables = Renderer.Self.Layers.Sum(layer => layer.Renderables.Count);

            canvas.Tree.Grid.PressToggle("WidthUnits", DimensionUnitType.PercentageOfParent);

            Values(new[] { front, back }, "Width").ShouldBe(new object?[] { 25f, 50f });
            Renderer.Self.Layers.Sum(layer => layer.Renderables.Count).ShouldBe(renderables, "the measured copy is not left on the canvas");
            canvas.AssertOracles();
        });
    }

    private static string ExampleImage => Path.Combine(AppContext.BaseDirectory, "Content", "ExampleSpriteFrame.png");

    private static InstanceSave AddSized(CanvasHarness canvas, string component, string name, float componentWidth)
    {
        ComponentSave owner = canvas.Project.AddComponent(component);
        owner.GetDefaultStateOrThrow().SetValue("Width", componentWidth, "float");
        return canvas.AddInstance(owner, name, "Container", x: 0, y: 0, width: 100, height: 50);
    }

    private static InstanceSave[] SelectPair(ProjectTreeHarness tree, string type, bool twoElements, Action<StateSave, string>? setUp = null)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        ComponentSave other = twoElements ? tree.Project.AddComponent("Panel") : card;
        InstanceSave front = tree.Project.AddInstance(card, "Front", type);
        InstanceSave back = tree.Project.AddInstance(other, "Back", type);
        setUp?.Invoke(card.GetDefaultStateOrThrow(), "Front");
        setUp?.Invoke(other.GetDefaultStateOrThrow(), "Back");
        tree.SaveAll();
        _ = tree.Grid;
        tree.Click(tree.NodeFor(front));
        tree.Click(tree.NodeFor(back), RawInputModifiers.Control);
        tree.Grid.Settle();
        return new[] { front, back };
    }

    private static void Choose(ProjectTreeHarness tree, string key) =>
        tree.Dialogs.AnswerNext<ChoiceDialogViewModel>(dialog =>
        {
            foreach (string option in dialog.OptionValues)
            {
                dialog.SelectedValue = option;
                if (Equals(dialog.SelectedKey, key))
                {
                    return true;
                }
            }
            throw new InvalidOperationException($"The dialog has no {key} choice: {dialog.Message}");
        });

    private static object?[] Values(InstanceSave[] instances, string variable) =>
        instances.Select(instance => VariableGridHarness.StoredValue(instance.ParentContainer!, $"{instance.Name}.{variable}")).ToArray();
}
