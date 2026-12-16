using Avalonia.Controls;
using Avalonia.Styling;
using Gum.Avalonia.Tests.Animations;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Themes;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using StateAnimationPlugin.ViewModels;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Animations tab's keyframe detail panel for each kind of keyframe, and its easing picker open,
/// at every zoom level in both themes (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter KeyframeDetailScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class KeyframeDetailScreenshotTests
{
    [Fact]
    public void KeyframeDetail() => PrScreenshot.Run(() =>
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave panel = editor.AddComponent("Panel", "Slide", "OffScreen", "OnScreen");
        StateSaveCategory tint = new StateSaveCategory { Name = "Tint" };
        tint.States.Add(new StateSave { Name = "Dim", ParentContainer = panel });
        tint.States.Add(new StateSave { Name = "Bright", ParentContainer = panel });
        panel.Categories.Add(tint);
        editor.Select(panel);
        editor.AddAnimation("Blink");
        editor.AddStateKeyframe("Tint/Bright");
        AnimationViewModel show = editor.AddAnimation("Show");
        AnimatedKeyframeViewModel offScreen = editor.AddStateKeyframe("Slide/OffScreen");
        AnimatedKeyframeViewModel dim = editor.AddStateKeyframe("Tint/Dim");
        dim.Time = 1;
        AnimatedKeyframeViewModel onScreen = editor.AddStateKeyframe("Slide/OnScreen");
        onScreen.Time = 2;
        editor.Dialogs.AnswerNextUserString("PlaySound");
        editor.PickAddKeyframe("Named Event");
        AnimatedKeyframeViewModel playSound = show.SelectedKeyframe!;
        playSound.Time = 3;
        editor.Dialogs.AnswerNext<SubAnimationSelectionDialogViewModel>(dialog =>
        {
            dialog.SelectedContainer = dialog.AnimationContainers!.Single();
            dialog.SelectedAnimation = dialog.Animations.Single(animation => animation.Name == "Blink");
            return true;
        });
        editor.PickAddKeyframe("Sub-Animation");
        AnimatedKeyframeViewModel blink = show.SelectedKeyframe!;
        blink.Time = 4;
        offScreen.InterpolationType = FlatRedBall.Glue.StateInterpolation.InterpolationType.Quadratic;
        offScreen.Easing = FlatRedBall.Glue.StateInterpolation.Easing.Out;
        // The tool's window background, so the panel is seen on the tool's own colors.
        editor.Window.WithThemeResource(Window.BackgroundProperty, "Frb.Brushes.Background");
        editor.Window.Width = 1100;
        editor.Window.Height = 640;

        (string Name, AnimatedKeyframeViewModel Keyframe)[] shots =
        {
            ("state-next", offScreen),
            ("state-last", onScreen),
            ("sub-animation", blink),
            ("named-event", playSound),
        };
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            editor.Window.RequestedThemeVariant = theme;
            string themeName = theme.Key.ToString()!.ToLowerInvariant();
            foreach ((string name, AnimatedKeyframeViewModel keyframe) in shots)
            {
                show.SelectedKeyframe = keyframe;
                PrScreenshot.SaveContactSheet(editor.Window, $"keyframe-{name}-{themeName}");
            }

            show.SelectedKeyframe = offScreen;
            PrScreenshot.SaveContactSheet(editor.Window, $"keyframe-easing-open-{themeName}",
                prepare: _ =>
                {
                    ComboBox easing = EasingCombo(editor);
                    easing.IsDropDownOpen = true;
                    ScreenshotWindow.Pump(editor.Window);
                },
                cleanup: () =>
                {
                    EasingCombo(editor).IsDropDownOpen = false;
                    ScreenshotWindow.Pump(editor.Window);
                });
        }

        // The type list's curves follow the keyframe's direction.
        editor.Window.RequestedThemeVariant = ThemeVariant.Dark;
        show.SelectedKeyframe = offScreen;
        foreach ((string name, FlatRedBall.Glue.StateInterpolation.Easing easing) in new[] { ("in", FlatRedBall.Glue.StateInterpolation.Easing.In), ("inout", FlatRedBall.Glue.StateInterpolation.Easing.InOut) })
        {
            offScreen.Easing = easing;
            PrScreenshot.SaveContactSheet(editor.Window, $"keyframe-easing-open-{name}-dark",
                prepare: _ =>
                {
                    EasingCombo(editor).IsDropDownOpen = true;
                    ScreenshotWindow.Pump(editor.Window);
                },
                cleanup: () =>
                {
                    EasingCombo(editor).IsDropDownOpen = false;
                    ScreenshotWindow.Pump(editor.Window);
                });
        }
        offScreen.Easing = FlatRedBall.Glue.StateInterpolation.Easing.Out;
    });

    // The Easing row's interpolation type picker.
    private static ComboBox EasingCombo(AnimationEditorHarness editor) => editor.InterpolationPicker;
}
