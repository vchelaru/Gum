using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using FlatRedBall.Glue.StateInterpolation;
using Gum.Avalonia.Plugins.StateAnimation;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;
using StateAnimationPlugin.ViewModels;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// The right-hand detail column per keyframe kind, and the interpolation curve the timeline draws
/// from the detail column's choices.
/// </summary>
public class DetailColumnTests
{
    private const string Category = "AnimationCategory";

    [AvaloniaFact]
    public void TheDetailColumn_ShowsStateRows_OnlyForAStateKeyframe_UnderTheKeyframesName()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Blink");
        editor.AddStateKeyframe($"{Category}/Pressed");
        AnimationViewModel walk = editor.AddAnimation("Walk");
        AnimatedKeyframeViewModel state = editor.AddStateKeyframe($"{Category}/Pressed");
        AnimatedKeyframeViewModel next = editor.AddStateKeyframe($"{Category}/Released");
        next.Time = 1;
        editor.Click(editor.RowFor(editor.KeyframeList, state));

        editor.DetailTitle.ShouldBe($"{Category}/Pressed");
        editor.StatePicker.IsEffectivelyVisible.ShouldBeTrue();
        editor.InterpolationPicker.IsEffectivelyVisible.ShouldBeTrue();
        editor.DirectionButton(Easing.Out).IsEffectivelyVisible.ShouldBeTrue();
        editor.DetailTimeBox.IsEffectivelyVisible.ShouldBeTrue();
        double stateTimeX = TimeBoxX(editor);
        AssertNoCaption(editor);

        editor.Dialogs.AnswerNextUserString("Footstep");
        editor.PickAddKeyframe("Named Event");
        walk.SelectedKeyframe.ShouldNotBeNull();

        editor.DetailTitle.ShouldBe("Footstep");
        editor.DetailCombos.ShouldAllBe(combo => !combo.IsEffectivelyVisible);
        editor.DetailTimeBox.IsEffectivelyVisible.ShouldBeTrue();
        TimeBoxX(editor).ShouldBe(stateTimeX, "every keyframe kind shares one label column");
        AssertNoCaption(editor);

        editor.Dialogs.AnswerNext<SubAnimationSelectionDialogViewModel>(dialog =>
        {
            dialog.SelectedContainer = dialog.AnimationContainers!.Single();
            dialog.SelectedAnimation = dialog.Animations.Single(animation => animation.Name == "Blink");
            return true;
        });
        editor.PickAddKeyframe("Sub-Animation");

        editor.DetailTitle.ShouldBe("Blink");
        editor.DetailCombos.ShouldAllBe(combo => !combo.IsEffectivelyVisible);
        TimeBoxX(editor).ShouldBe(stateTimeX, "every keyframe kind shares one label column");
        AssertNoCaption(editor);

        editor.Click(editor.RowFor(editor.KeyframeList, state));
        editor.DetailTitle.ShouldBe($"{Category}/Pressed");
        editor.StatePicker.IsEffectivelyVisible.ShouldBeTrue();

        walk.SelectedKeyframe = null;
        editor.Layout();
        editor.DetailTitle.ShouldBe("No Keyframe Selected");
        editor.Detail.IsEffectivelyVisible.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void TransitionTo_NamesTheNextKeyframeInTheTrack_AndClickingItSelectsIt()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave panel = editor.AddComponent("Panel", "Slide", "OffScreen", "OnScreen");
        StateSaveCategory tint = new StateSaveCategory { Name = "Tint" };
        tint.States.Add(new StateSave { Name = "Dim", ParentContainer = panel });
        panel.Categories.Add(tint);
        editor.Select(panel);
        AnimationViewModel show = editor.AddAnimation("Show");
        AnimatedKeyframeViewModel offScreen = editor.AddStateKeyframe("Slide/OffScreen");
        AnimatedKeyframeViewModel dim = editor.AddStateKeyframe("Tint/Dim");
        dim.Time = 1;
        AnimatedKeyframeViewModel onScreen = editor.AddStateKeyframe("Slide/OnScreen");
        onScreen.Time = 2;
        editor.Click(editor.RowFor(editor.KeyframeList, offScreen));

        editor.TransitionLink.IsEffectivelyVisible.ShouldBeTrue();
        editor.TransitionLink.Content.ShouldBe("Slide/OnScreen", "the next keyframe in the Slide track, not the next row (Tint/Dim)");
        editor.TransitionNone.IsEffectivelyVisible.ShouldBeFalse();

        editor.Click(editor.TransitionLink);

        show.SelectedKeyframe.ShouldBeSameAs(onScreen);
        editor.TransitionLink.IsEffectivelyVisible.ShouldBeFalse();
        editor.TransitionNone.IsEffectivelyVisible.ShouldBeTrue();
        editor.TransitionNone.Text.ShouldBe("None (last keyframe)");
        editor.InterpolationPicker.IsEffectivelyVisible.ShouldBeFalse("a last keyframe has nothing to ease toward");
        editor.DirectionButton(Easing.Out).IsEffectivelyVisible.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void TheTypeListsCurves_FollowTheKeyframesDirection()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        AnimatedKeyframeViewModel first = editor.AddStateKeyframe($"{Category}/Pressed");
        AnimatedKeyframeViewModel second = editor.AddStateKeyframe($"{Category}/Released");
        second.Time = 1;
        editor.Click(editor.RowFor(editor.KeyframeList, first));
        editor.PickInterpolationType(InterpolationType.Back);

        foreach (Easing easing in new[] { Easing.Out, Easing.In, Easing.InOut })
        {
            editor.Click(editor.DirectionButton(easing));
            editor.InterpolationPicker.IsDropDownOpen = true;
            editor.Layout();

            foreach (InterpolationType type in new[] { InterpolationType.Back, InterpolationType.Bounce })
            {
                Control container = editor.InterpolationPicker.ContainerFromItem(type).ShouldNotBeNull();
                EasingCurveIcon icon = container.GetVisualDescendants().OfType<EasingCurveIcon>().Single();
                (icon.InterpolationType, icon.Easing).ShouldBe((type, easing), $"the {type} row's curve with {easing} picked");
            }
            editor.InterpolationPicker.IsDropDownOpen = false;
            editor.Layout();
        }
    }

    [AvaloniaFact]
    public void TheTypeAndDirection_ChangeIndependently_AndUndoRestoresEach()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        AnimatedKeyframeViewModel first = editor.AddStateKeyframe($"{Category}/Pressed");
        AnimatedKeyframeViewModel second = editor.AddStateKeyframe($"{Category}/Released");
        second.Time = 1;
        editor.Click(editor.RowFor(editor.KeyframeList, first));
        first.InterpolationType.ShouldBe(InterpolationType.Linear);
        first.Easing.ShouldBe(Easing.Out);
        editor.DirectionButton(Easing.In).IsEffectivelyEnabled.ShouldBeFalse("Linear has no direction");

        editor.PickInterpolationType(InterpolationType.Bounce);

        first.InterpolationType.ShouldBe(InterpolationType.Bounce);
        first.Easing.ShouldBe(Easing.Out, "changing the type keeps the direction");
        editor.DirectionButton(Easing.Out).IsChecked.ShouldBe(true);

        editor.Click(editor.DirectionButton(Easing.InOut));

        first.InterpolationType.ShouldBe(InterpolationType.Bounce, "changing the direction keeps the type");
        first.Easing.ShouldBe(Easing.InOut);
        editor.DirectionButton(Easing.InOut).IsChecked.ShouldBe(true);
        editor.DirectionButton(Easing.Out).IsChecked.ShouldBe(false);
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().States.First().Easing.ShouldBe(Easing.InOut);

        editor.UndoManager.PerformUndo();
        editor.Layout();

        editor.ThrowIfPluginFailed();
        AnimatedKeyframeViewModel restored = editor.ViewModel.Animations.Single().Keyframes.First();
        restored.InterpolationType.ShouldBe(InterpolationType.Bounce);
        restored.Easing.ShouldBe(Easing.Out);
        editor.DirectionButton(Easing.Out).IsChecked.ShouldBe(true);

        editor.UndoManager.PerformUndo();
        editor.Layout();

        restored = editor.ViewModel.Animations.Single().Keyframes.First();
        restored.InterpolationType.ShouldBe(InterpolationType.Linear);
        editor.InterpolationPicker.SelectedItem.ShouldBe(InterpolationType.Linear);
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().States.First().InterpolationType.ShouldBe(InterpolationType.Linear);

        editor.UndoManager.PerformRedo();
        editor.UndoManager.PerformRedo();
        editor.Layout();

        AnimatedKeyframeViewModel redone = editor.ViewModel.Animations.Single().Keyframes.First();
        redone.InterpolationType.ShouldBe(InterpolationType.Bounce);
        redone.Easing.ShouldBe(Easing.InOut);
    }

    [AvaloniaFact]
    public void TheStatePicker_GroupsStatesByCategory_AndPickingOneRetargetsTheKeyframe()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave panel = editor.AddComponent("Panel", "Slide", "OffScreen", "OnScreen");
        StateSaveCategory tint = new StateSaveCategory { Name = "Tint" };
        tint.States.Add(new StateSave { Name = "Dim", ParentContainer = panel });
        panel.Categories.Add(tint);
        editor.Select(panel);
        editor.AddAnimation("Show");
        AnimatedKeyframeViewModel keyframe = editor.AddStateKeyframe("Slide/OffScreen");

        editor.StatePicker.Items.Cast<StatePickerRow>().Select(row => row.IsHeader ? $"[{row.Text}]" : row.Text)
            .ShouldBe(new[] { "Default", "[Slide]", "OffScreen", "OnScreen", "[Tint]", "Dim" });
        ((StatePickerRow)editor.StatePicker.SelectedItem!).StateName.ShouldBe("Slide/OffScreen");

        editor.PickState("Slide/OnScreen");

        keyframe.StateName.ShouldBe("Slide/OnScreen");
        editor.ReadSavedAnimations(panel).ShouldNotBeNull().Animations.Single().States.Single().StateName.ShouldBe("Slide/OnScreen");
        editor.DetailTitle.ShouldBe("Slide/OnScreen");
    }

    private static double TimeBoxX(AnimationEditorHarness editor) =>
        editor.DetailTimeBox.TranslatePoint(new Point(0, 0), editor.Detail)!.Value.X;

    private static void AssertNoCaption(AnimationEditorHarness editor) =>
        editor.Detail.GetVisualDescendants().OfType<TextBlock>()
            .ShouldNotContain(text => text.IsEffectivelyVisible && (text.Text ?? "").StartsWith("Interpolation values"));

    [AvaloniaFact]
    public void AnOvershootingEasing_StaysInsideItsRow_UntilClampingIsTurnedOff()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        AnimatedKeyframeViewModel first = editor.AddStateKeyframe($"{Category}/Pressed");
        AnimatedKeyframeViewModel last = editor.AddStateKeyframe($"{Category}/Released");
        editor.ClickAt(editor.KeyframeMarkerCenter(first));
        // Back/In dips below 0 early on, which draws below the row (above it would be clipped by
        // the timeline's scroll viewer for the first row).
        editor.PickEasing(InterpolationType.Back, Easing.In);
        editor.Layout();
        first.InterpolationType.ShouldBe(InterpolationType.Back);
        Point start = editor.KeyframeMarkerCenter(first);
        Point end = editor.KeyframeMarkerCenter(last);
        double trackBottom = start.Y + editor.TimelineTrackHeight / 2;
        Point belowTheRow = new Point(start.X + (end.X - start.X) * 0.3, trackBottom + 4);

        // The thin antialiased line blends with the background, so look for anything bluish.
        static bool Bluish(Color pixel) => pixel.B > pixel.R + 40;

        editor.ViewModel.ClampInterpolationVisuals.ShouldBeTrue();
        editor.AnyPixelNear(belowTheRow, 2, Bluish).ShouldBeFalse("a clamped curve never leaves its row");

        editor.ViewModel.ClampInterpolationVisuals = false;
        editor.SaveFrame("overshoot-unclamped");

        editor.AnyPixelNear(belowTheRow, 3, Bluish).ShouldBeTrue("an unclamped Back easing dips below the row");
    }
}
