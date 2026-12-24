using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// <see cref="DeleteStateExposureScenarioTests"/> on the canvas. CI runs the canvas tests by class name.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class DeleteStateCanvasScenarioTests
{
    // Lid follows Box, whose X comes from the state the element selects for itself.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Deleting_TheCanvasShowsWhatALineReadsNow(bool wholeCategory)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            ComponentSave root = canvas.Project.AddComponent("Root");
            InstanceSave box = canvas.Project.AddInstance(root, "Box", "Container");
            InstanceSave lid = canvas.AddInstance(root, "Lid", "Container", x: 0, y: 0, width: 20, height: 20);
            StateSaveCategory looks = canvas.Project.AddCategory(root, "Looks");
            StateSave wide = canvas.Project.AddState(root, looks, "Wide");
            wide.SetValue("Box.X", 80f, "float");
            root.DefaultState!.SetValue("LooksState", "Wide", "Looks");
            tree.Click(tree.NodeFor(lid));
            tree.Grid.TypeLinesAndApply("VariableReferences", "Y = Box.X");
            tree.Click(tree.NodeFor(root));
            Shown().ShouldBe((80f, 80f));
            IEditCommands editCommands = TestAppBuilder.Services.GetRequiredService<IEditCommands>();
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

            if (wholeCategory)
            {
                editCommands.AskToDeleteStateCategory(looks, root);
            }
            else
            {
                editCommands.AskToDeleteState(wide, root);
            }

            Shown().ShouldBe((0f, 0f));
            canvas.Undo();
            Shown().ShouldBe((80f, 80f));

            (float BoxX, float LidY) Shown() => (canvas.Wireframe.GetRepresentation(root.GetInstance(box.Name)!)!.X,
                canvas.Wireframe.GetRepresentation(root.GetInstance(lid.Name)!)!.Y);
        });
    }
}
