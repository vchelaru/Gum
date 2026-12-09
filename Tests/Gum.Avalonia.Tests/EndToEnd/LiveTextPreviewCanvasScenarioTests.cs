using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.Localization;
using Gum.Plugins.PropertiesWindowPlugin;
using Microsoft.Extensions.DependencyInjection;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Typing in a Text's Text row previews each keystroke on the canvas only: the element data, the
/// History, the saved files and the plugins see nothing until the edit is applied (focus loss or
/// the Apply button), which is the one undoable, saved change. Runs where <see cref="CanvasHarness"/> can.
/// </summary>
[Trait("Category", "EndToEnd")]
public class LiveTextPreviewCanvasScenarioTests
{
    [Fact]
    public void Typing_ShowsTheTextOnTheCanvasOnly_AndApplyingIsOneSavedUndoableChange()
    {
        OnCanvas((canvas, button) =>
        {
            ProjectTreeHarness tree = canvas.Tree;
            tree.Click(tree.NodeFor(Instance(button, "Label")));
            string? before = ShownText(canvas, "Label");
            int undoCount = UndoCount(canvas);
            ProjectFileSnapshot files = tree.SnapshotFiles();
            int variableSets = 0;
            void CountVariableSet(ElementSave? element, InstanceSave? instance, string name, object? oldValue, bool isFullCommit) => variableSets++;
            canvas.Plugin.VariableSet += CountVariableSet;
            TextBox box;
            try
            {
                box = StartTyping(tree.Grid, "Text", selectAll: true);
                foreach (char letter in "Howdy")
                {
                    tree.Grid.Input.Window.KeyTextInput(letter.ToString());
                }
                // Enter adds a line in this row; it does not apply.
                tree.Grid.Input.Press(Key.Enter, PhysicalKey.Enter);
                tree.Grid.Input.Window.KeyTextInput("x");
                tree.Grid.Settle();
                canvas.Frame();

                // The box's own line break: the commit stores what the box holds.
                box.Text.ShouldBe($"Howdy{box.NewLine}x");
                ShownText(canvas, "Label").ShouldBe(box.Text, "the canvas previews the typed text");
                VariableGridHarness.StoredValue(button, "Label.Text").ShouldBeNull("a preview does not write the element");
                variableSets.ShouldBe(0, "a preview raises no VariableSet");
                UndoCount(canvas).ShouldBe(undoCount, "a preview records no undo");
                tree.SnapshotFiles().ShouldMatch(files, "a preview saves nothing");
            }
            finally
            {
                canvas.Plugin.VariableSet -= CountVariableSet;
            }

            tree.Grid.Input.Press(Key.Tab, PhysicalKey.Tab);
            tree.Grid.Settle();
            canvas.Frame();

            VariableGridHarness.StoredValue(button, "Label.Text").ShouldBe(box.Text);
            // Reading the XML back turns the box's CR LF into LF.
            canvas.SavedValue(button, "Label.Text").ShouldBe("Howdy\nx");
            ShownText(canvas, "Label").ShouldBe(box.Text);
            UndoCount(canvas).ShouldBe(undoCount + 1, "applying is one undo step");

            tree.Undo();
            canvas.Frame();
            VariableGridHarness.StoredValue(canvas.Project.SelectedState.SelectedElement!, "Label.Text").ShouldBeNull();
            ShownText(canvas, "Label").ShouldBe(before);
        });
    }

    [Fact]
    public void Escape_AfterTyping_ShowsTheSavedTextAgain_WithNoHistoryEntryOrDataChange()
    {
        OnCanvas((canvas, button) =>
        {
            ProjectTreeHarness tree = canvas.Tree;
            tree.Click(tree.NodeFor(Instance(button, "Label")));
            string? before = ShownText(canvas, "Label");
            int undoCount = UndoCount(canvas);
            ProjectFileSnapshot files = tree.SnapshotFiles();

            StartTyping(tree.Grid, "Text", selectAll: true);
            tree.Grid.Input.Window.KeyTextInput("Abc");
            tree.Grid.Settle();
            canvas.Frame();
            ShownText(canvas, "Label").ShouldBe("Abc");

            tree.Grid.Input.Press(Key.Escape, PhysicalKey.Escape);
            tree.Grid.Settle();
            canvas.Frame();

            ShownText(canvas, "Label").ShouldBe(before);
            VariableGridHarness.StoredValue(button, "Label.Text").ShouldBeNull();
            tree.Grid.ShowsSetMarker("Text").ShouldBeFalse();

            // Leaving the field after Escape applies nothing.
            tree.Grid.Input.Press(Key.Tab, PhysicalKey.Tab);
            tree.Grid.Settle();
            UndoCount(canvas).ShouldBe(undoCount);
            tree.SnapshotFiles().ShouldMatch(files, "an abandoned edit saves nothing");
        });
    }

    [Fact]
    public void SelectingTheElement_MidTyping_CommitsThePreviewedText()
    {
        OnCanvas((canvas, button) =>
        {
            ProjectTreeHarness tree = canvas.Tree;
            tree.Click(tree.NodeFor(Instance(button, "Label")));

            StartTyping(tree.Grid, "Text", selectAll: true);
            tree.Grid.Input.Window.KeyTextInput("Mid");
            canvas.Frame();
            ShownText(canvas, "Label").ShouldBe("Mid", "the edit is previewed before the selection changes");

            // A selection change that does not move focus first (the grid rebuilds under the field).
            tree.Grid.Select(button);
            tree.Grid.Settle();
            canvas.Frame();

            // The field's focus loss applies the edit, so the preview becomes the data.
            VariableGridHarness.StoredValue(button, "Label.Text").ShouldBe("Mid");
            canvas.SavedValue(button, "Label.Text").ShouldBe("Mid");
            ShownText(canvas, "Label").ShouldBe("Mid");
        });
    }

    [Fact]
    public void LocalizedProject_TextRowIsTheKeyCombo_WithNoPreview_AndPickingAKeyCommits()
    {
        OnCanvas((canvas, button) =>
        {
            LocalizationService localization = TestAppBuilder.Services.GetRequiredService<LocalizationService>();
            try
            {
                File.WriteAllText(Path.Combine(canvas.Project.ProjectFolder, "Strings.csv"),
                    "String ID,English,French\nT_Play,Play,Jouer\n");
                ProjectPropertiesViewModel properties = SettingsPagesForTests.ProjectProperties();
                properties.LocalizationFiles = new List<string> { "Strings.csv" };
                properties.LanguageName = "French";
                ProjectTreeHarness tree = canvas.Tree;
                tree.Click(tree.NodeFor(Instance(button, "Label")));
                int undoCount = UndoCount(canvas);

                tree.Grid.Member("Text").ValuePreview.ShouldBeNull();
                tree.Grid.Combo("Text").ShouldNotBeNull();
                tree.Grid.PickComboItem("Text", "T_Play");
                canvas.Frame();

                canvas.SavedValue(button, "Label.Text").ShouldBe("T_Play");
                ShownText(canvas, "Label").ShouldBe("Jouer");
                UndoCount(canvas).ShouldBe(undoCount + 1);
            }
            finally
            {
                // The service is the tool's for the session; the next test's project has no strings.
                localization.Clear();
                localization.CurrentLanguage = 0;
            }
        });
    }

    [Fact]
    public void SelectingAnotherTextInstance_MidTyping_ShowsTheFirstOnesSavedTextAgain()
    {
        OnCanvas((canvas, button) =>
        {
            canvas.AddInstance(button, "Other", "Text", x: 20, y: 80, width: 200, height: 40);
            ProjectTreeHarness tree = canvas.Tree;
            tree.Click(tree.NodeFor(Instance(button, "Label")));
            string? before = ShownText(canvas, "Label");

            StartTyping(tree.Grid, "Text", selectAll: true);
            tree.Grid.Input.Window.KeyTextInput("Mid");
            // The same row moves to the other instance while the field keeps focus.
            tree.Grid.Select(Instance(button, "Other"));
            tree.Grid.Settle();
            canvas.Frame();

            object? stored = VariableGridHarness.StoredValue(button, "Label.Text");
            ShownText(canvas, "Label").ShouldBe((string?)stored ?? before, "no stale preview");
        });
    }

    [Fact]
    public void Typing_InAnExposedTextRow_OfAComponentInstance_PreviewsTheInnerText()
    {
        OnCanvas((canvas, button) =>
        {
            using (canvas.Project.UndoManager.RequestLock(button))
            {
                button.DefaultState!.SetValue("Label.Text", "Hello", "string");
                button.DefaultState.Variables.Single(variable => variable.Name == "Label.Text").ExposedAsName = "ButtonText";
            }
            ScreenSave menu = canvas.Project.AddScreen("Menu");
            canvas.AddInstance(menu, "Play", "Button", x: 10, y: 10);
            ProjectTreeHarness tree = canvas.Tree;
            tree.Click(tree.NodeFor(Instance(menu, "Play")));

            StartTyping(tree.Grid, "ButtonText", selectAll: true);
            tree.Grid.Input.Window.KeyTextInput("Go");
            tree.Grid.Settle();
            canvas.Frame();

            NestedText(canvas, "Play", "Label").ShouldBe("Go");
            VariableGridHarness.StoredValue(menu, "Play.ButtonText").ShouldBeNull();
        });
    }

    private static TextBox StartTyping(VariableGridHarness grid, string memberName, bool selectAll)
    {
        TextBox box = grid.Editor<MultiLineTextBoxDisplay>(memberName).EditorTextBox;
        grid.Input.Click(box);
        box.Focus();
        if (selectAll)
        {
            box.SelectAll();
        }
        else
        {
            box.CaretIndex = box.Text?.Length ?? 0;
        }
        return box;
    }

    private static int UndoCount(CanvasHarness canvas) =>
        canvas.Project.UndoManager.CurrentElementHistory?.Actions.Count ?? 0;

    private static string? ShownText(CanvasHarness canvas, string name)
    {
        GraphicalUiElement shown = canvas.Wireframe.AllIpsos.OfType<GraphicalUiElement>()
            .SingleOrDefault(ipso => ipso.Tag is InstanceSave instance && instance.Name == name)
            ?? throw new InvalidOperationException($"The canvas shows no {name}. {canvas.Describe()}");
        return (shown.RenderableComponent as global::RenderingLibrary.Graphics.Text)?.RawText;
    }

    private static string? NestedText(CanvasHarness canvas, string instanceName, string textName)
    {
        GraphicalUiElement root = canvas.Wireframe.RootGue ?? throw new InvalidOperationException("Nothing is shown.");
        GraphicalUiElement text = root.GetGraphicalUiElementByName(instanceName)?.GetGraphicalUiElementByName(textName) as GraphicalUiElement
            ?? throw new InvalidOperationException($"The canvas shows no {instanceName}.{textName}. {canvas.Describe()}");
        return (text.RenderableComponent as global::RenderingLibrary.Graphics.Text)?.RawText;
    }

    private static InstanceSave Instance(ElementSave element, string name) =>
        element.Instances.Single(instance => instance.Name == name);

    private static void OnCanvas(Action<CanvasHarness, ComponentSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            canvas.AddInstance(button, "Label", "Text", x: 20, y: 20, width: 200, height: 40);
            scenario(canvas, button);
        });
    }
}
