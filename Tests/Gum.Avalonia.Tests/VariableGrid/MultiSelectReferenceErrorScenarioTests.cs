using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.Errors;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// An edit of several selected instances whose reference fails is still one whole edit: every instance has the new
/// value, it is saved, and it undoes and redoes as one step (#9605).
/// </summary>
public class MultiSelectReferenceErrorScenarioTests
{
    private const string OverflowingLine = "X = Big.TextureLeft / Divisor.TextureLeft";

    [AvaloniaFact]
    public void EditThatOverflowsAReference_IsAppliedAsOneUndoStepAndReported()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ScreenSave screen = SelectDivisorAndOther(grid);

        grid.TypeAndEnter("TextureLeft", "-1");

        VerifyTheEditIsOneSavedStep(grid, screen);
        AllErrorsViewModel errors = GetErrorsTab();
        AsyncWorkWait.Until(() => errors.Errors.Any(error => error.Code == "GUM0047"), TimeSpan.FromSeconds(10),
            "the GUM0047 row", () => Dispatcher.UIThread.RunJobs(), grid.Dialogs.Messages);
        errors.Errors.Single(error => error.Code == "GUM0047").Message
            .ShouldContain($"\"{OverflowingLine}\" gives a number that is out of range, so it never applies.");
    }

    [AvaloniaFact]
    public void EditWhoseReferenceThrows_IsAppliedAsOneUndoStepAndTheExceptionIsRaised()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ScreenSave screen = SelectDivisorAndOther(grid);

        Func<StateSave, string, string?, GraphicalUiElement?, object?>? evaluator = ElementSaveExtensions.CustomEvaluateExpression;
        bool hasThrown = false;
        ElementSaveExtensions.CustomEvaluateExpression = (state, expression, type, liveRoot) =>
        {
            // Once, in the batch's own reference reaction: a plugin that evaluates it afterwards would be disabled.
            if (!hasThrown)
            {
                hasThrown = true;
                throw new InvalidOperationException("boom");
            }
            return evaluator!(state, expression, type, liveRoot);
        };
        try
        {
            Should.Throw<InvalidOperationException>(() => grid.TypeAndEnter("TextureLeft", "-1")).Message.ShouldBe("boom");
        }
        finally
        {
            ElementSaveExtensions.CustomEvaluateExpression = evaluator;
        }

        TestAppBuilder.Services.GetRequiredService<PluginManager>().IsInVariableSetBatch.ShouldBeFalse();
        VerifyTheEditIsOneSavedStep(grid, screen);
    }

    private static ScreenSave SelectDivisorAndOther(VariableGridHarness grid)
    {
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave divisor = grid.Project.AddInstance(screen, "Divisor", "Sprite");
        InstanceSave other = grid.Project.AddInstance(screen, "Other", "Sprite");
        InstanceSave target = grid.Project.AddInstance(screen, "Target", "Sprite");
        grid.Project.AddInstance(screen, "Big", "Sprite");
        foreach (string name in new[] { "Divisor", "Other", "Big" })
        {
            // TextureLeft is shown only for a custom texture address.
            screen.GetDefaultStateOrThrow().SetValue(name + ".TextureAddress", TextureAddress.Custom, "TextureAddress");
            screen.GetDefaultStateOrThrow().SetValue(name + ".TextureLeft", name == "Big" ? int.MinValue : 1, "int");
        }
        grid.Select(target);
        grid.TypeLinesAndApply("VariableReferences", OverflowingLine);
        grid.Select(divisor, other);
        return screen;
    }

    private static void VerifyTheEditIsOneSavedStep(VariableGridHarness grid, ScreenSave screen)
    {
        TextureLefts(screen).ShouldBe((-1, -1));
        TextureLefts(grid.ReadSaved(screen)).ShouldBe((-1, -1));

        grid.Undo();
        TextureLefts(screen).ShouldBe((1, 1));
        TextureLefts(grid.ReadSaved(screen)).ShouldBe((1, 1));
        // The step before it is the typed reference line, which this undo leaves alone.
        screen.GetDefaultStateOrThrow().GetVariableListSave("Target.VariableReferences").ShouldNotBeNull();

        grid.Redo();
        TextureLefts(screen).ShouldBe((-1, -1));
        TextureLefts(grid.ReadSaved(screen)).ShouldBe((-1, -1));

        // A later edit saves and undoes as well.
        grid.TypeAndEnter("TextureLeft", "5");
        TextureLefts(grid.ReadSaved(screen)).ShouldBe((5, 5));
        grid.Undo();
        TextureLefts(screen).ShouldBe((-1, -1));
    }

    private static (object?, object?) TextureLefts(ScreenSave screen) =>
        (VariableGridHarness.StoredValue(screen, "Divisor.TextureLeft"), VariableGridHarness.StoredValue(screen, "Other.TextureLeft"));

    private static AllErrorsViewModel GetErrorsTab()
    {
        object content = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>().AllTabs.Single(tab => tab.Title == "Errors").Content;
        return content as AllErrorsViewModel ?? (AllErrorsViewModel)((Control)content).DataContext!;
    }
}
