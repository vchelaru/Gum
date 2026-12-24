using Avalonia.Input;
using Avalonia.Platform.Storage;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Drops onto the canvas while the Animations tab previews a time (as <c>AnimationViewModel.SetStateAtTime</c>
/// leaves it: <c>CustomCurrentStateSave</c> shows a merge and no state is selected). The canvas shows the
/// preview rather than a state and is not edited while it does, so every drop is refused and nothing is written.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class CanvasDropsDuringAnimationPreviewScenarioTests
{
    // Button: Default sets Width 64, Looks/Left Width 50 and Looks/Right Width 150, previewed 40% toward Right.
    private static (ComponentSave Button, StateSave Preview) PreviewButton(CanvasHarness canvas, Action<ComponentSave>? addInstances = null)
    {
        ComponentSave button = canvas.Project.AddComponent("Button");
        addInstances?.Invoke(button);
        StateSaveCategory looks = canvas.Project.AddCategory(button, "Looks");
        StateSave left = canvas.Project.AddState(button, looks, "Left");
        StateSave right = canvas.Project.AddState(button, looks, "Right");
        button.GetDefaultStateOrThrow().SetValue("Width", 64f, "float");
        left.SetValue("Width", 50f, "float");
        right.SetValue("Width", 150f, "float");
        canvas.Tree.Click(canvas.Tree.NodeFor(button));
        canvas.Tree.SaveAll();
        StateSave preview = button.GetDefaultStateOrThrow().Clone();
        preview.MergeIntoThis(right, 0.4f);
        canvas.Project.SelectedState.CustomCurrentStateSave = preview;
        canvas.Project.SelectedState.SelectedStateSave = null;
        return (button, preview);
    }

    private static List<string> Describe(IEnumerable<StateSave> states) =>
        states.SelectMany(state => state.Variables.Where(variable => variable.SetsValue)
                .Select(variable => $"{state.Name}: {variable.Name}={variable.Value}"))
            .OrderBy(line => line, StringComparer.Ordinal).ToList();

    private static DataTransfer FileDrop(string path)
    {
        DataTransfer data = new DataTransfer();
        Mock<IStorageFile> file = new Mock<IStorageFile>();
        file.SetupGet(f => f.Path).Returns(new Uri(path));
        data.Add(DataTransferItem.CreateFile(file.Object));
        return data;
    }

    private static string CopyHero(CanvasHarness canvas)
    {
        string hero = Path.Combine(canvas.Project.ProjectFolder, "Hero.png");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Content", "ExampleSpriteFrame.png"), hero);
        return hero;
    }

    private sealed record Before(int Instances, List<string> States, List<string> Preview, ProjectFileSnapshot Files);

    private static Before Capture(CanvasHarness canvas, ComponentSave button, StateSave preview) =>
        new Before(button.Instances.Count, Describe(button.AllStates), Describe(new[] { preview }), canvas.Tree.SnapshotFiles());

    private static void ShouldBeRefused(CanvasHarness canvas, ComponentSave button, StateSave preview, DragDropEffects effect, Before before)
    {
        effect.ShouldBe(DragDropEffects.None, "the canvas should refuse a drop while it shows a preview");
        button.Instances.Count.ShouldBe(before.Instances);
        Describe(button.AllStates).ShouldBe(before.States);
        Describe(new[] { preview }).ShouldBe(before.Preview, "the drop was written into the preview, which is thrown away");
        canvas.Tree.SnapshotFiles().ShouldMatch(before.Files, "a refused drop should save nothing");
    }

    [Fact]
    public void ATreeRowDroppedOnTheCanvas_IsRefused()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave icon = canvas.Project.AddComponent("Icon");
            (ComponentSave button, StateSave preview) = PreviewButton(canvas);
            Before before = Capture(canvas, button, preview);

            canvas.Tree.BeginDrag(canvas.Tree.NodeFor(icon));
            DragDropEffects effect = canvas.DropOnCanvas(canvas.WindowPointOf(60, 70), canvas.Tree.CurrentDrag);
            canvas.Tree.EndDrag(effect);

            ShouldBeRefused(canvas, button, preview, effect, before);
        });
    }

    [Fact]
    public void AFileDroppedOnEmptyCanvas_IsRefused()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            (ComponentSave button, StateSave preview) = PreviewButton(canvas);
            string hero = CopyHero(canvas);
            Before before = Capture(canvas, button, preview);

            DragDropEffects effect = canvas.DropOnCanvas(canvas.WindowPointOf(120, 80), FileDrop(hero));

            ShouldBeRefused(canvas, button, preview, effect, before);
        });
    }

    [Fact]
    public void AFileDroppedOnASprite_IsRefused()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            (ComponentSave button, StateSave preview) = PreviewButton(canvas,
                element => canvas.AddInstance(element, "Picture", "Sprite", 100, 100, 64, 64));
            string hero = CopyHero(canvas);
            Before before = Capture(canvas, button, preview);

            DragDropEffects effect = canvas.DropOnCanvas(canvas.WindowPointOf(130, 130), FileDrop(hero));

            ShouldBeRefused(canvas, button, preview, effect, before);
        });
    }
}
