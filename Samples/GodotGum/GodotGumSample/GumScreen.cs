using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using SkiaSharp;

namespace GodotGumSample;

/// <summary>
/// The Gum screen. It is in its own file because Gum and Godot both have a Button, Label, Panel and others: a file
/// that uses only one of the two needs no longer names.
/// </summary>
public static class GumScreen
{
    public static void Build()
    {
        Panel panel = new Panel();
        panel.AddToRoot();
        panel.X = 24;
        panel.Y = 24;
        panel.Width = 460;
        panel.Height = -48;
        panel.Visual.HeightUnits = DimensionUnitType.RelativeToParent;

        // Holds the mouse for the whole panel, not only its controls.
        RectangleRuntime background = new RectangleRuntime();
        background.Dock(Dock.Fill);
        background.IsFilled = true;
        background.CornerRadius = 12;
        background.FillColor = new SKColor(24, 28, 40, 225);
        background.StrokeWidth = 0;
        background.HasEvents = true;
        panel.AddChild(background);

        StackPanel stack = new StackPanel { Name = "Stack", Spacing = 10 };
        stack.X = 20;
        stack.Y = 16;
        stack.Width = -40;
        stack.Visual.WidthUnits = DimensionUnitType.RelativeToParent;
        panel.AddChild(stack);

        stack.AddChild(new Label { Text = "Gum on Godot" });

        int clicks = 0;
        Button button = new Button { Name = "ClickButton", Text = "Click me", Width = 200 };
        button.Click += (_, _) => button.Text = $"Clicked {++clicks}";
        stack.AddChild(button);

        stack.AddChild(new TextBox { Name = "NameBox", Placeholder = "Type here", Width = 300 });
        stack.AddChild(new CheckBox { Name = "SoundCheck", Text = "Sound", Width = 200 });

        Label volume = new Label { Text = "Volume 50" };
        stack.AddChild(volume);
        Slider slider = new Slider { Name = "VolumeSlider", Minimum = 0, Maximum = 100, Value = 50, Width = 300 };
        slider.ValueChanged += (_, _) => volume.Text = $"Volume {slider.Value:0}";
        stack.AddChild(slider);

        ComboBox combo = new ComboBox { Name = "QualityCombo", Width = 300 };
        foreach (string quality in new[] { "Low", "Medium", "High" })
        {
            combo.Items.Add(quality);
        }
        combo.SelectedIndex = 1;
        stack.AddChild(combo);

        ListBox list = new ListBox { Name = "ItemList", Width = 300, Height = 180 };
        for (int i = 1; i <= 30; i++)
        {
            list.Items.Add($"Item {i}");
        }
        stack.AddChild(list);
    }
}
