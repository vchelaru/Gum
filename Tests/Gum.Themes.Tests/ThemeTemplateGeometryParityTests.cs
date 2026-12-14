using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Themes.Tests;

/// <summary>
/// A Forms control looks the same in its code theme (Themes/Gum.Themes.&lt;Name&gt;.*) and its Add Forms
/// template (Tools/Gum.ProjectServices/Templates/FormsThemes/&lt;Name&gt;). Colors are pinned elsewhere; this
/// compares geometry: size and units, corner radius, stroke width, X and font size.
/// </summary>
/// <remarks>
/// Known differences left on purpose, each needing more than a value change:
/// <list type="bullet">
/// <item>Meadow ToggleButton: the code visual has a 2.5px border and a focus ring; the template has neither
/// instance, so adding them means new state wiring.</item>
/// <item>Meadow ListBox and ScrollViewer: the template has a FocusedIndicator ring; the code visuals have none.
/// TemplateOnlyFocusRing_ShouldFollowBodyRadius keeps that ring's corners in step with the body.</item>
/// <item>Meadow ListBoxItem: the code visual draws a 2px inset outline on a selected row; the template has no
/// such instance.</item>
/// <item>Meadow ScrollBarThumb: the template has a FocusedIndicator ring; the code thumb has none.</item>
/// <item>Bubblegum and Neon ToggleButton: the code visual has a border and a focus ring; the template has neither
/// instance, the same state-wiring gap as Meadow.</item>
/// <item>Bubblegum ScrollBarThumb and Neon TextBox/PasswordBox: the template has a FocusedIndicator ring the code
/// visual lacks; TemplateOnlyFocusRing_ShouldFollowBodyRadius keeps it hugging the body.</item>
/// <item>Text inside a TextBox/PasswordBox clip container: the two sides offset the clip container differently,
/// so the text X values are not comparable one to one.</item>
/// </list>
/// </remarks>
public class ThemeTemplateGeometryParityTests
{
    // Theme, code visual, a shape in it, the template file, that template's matching instance, and the
    // properties compared: W/H = size with units, R = corner radius, S = stroke width, X = left offset,
    // F = font size.
    public static IEnumerable<object[]> ShapePairs()
    {
        yield return new object[] { "Meadow", typeof(Meadow.ButtonVisual), "MeadowFill", "Button", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ButtonVisual), "MeadowFocusRing", "Button", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ToggleButtonVisual), "MeadowToggleFill", "ToggleButton", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowBoxFill", "CheckBox", "CheckBoxBackground", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowBoxBorder", "CheckBox", "BoxBorder", "W,H,R,S,X" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowBoxFocusRing", "CheckBox", "FocusedIndicator", "W,H,R,S,X" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowCheckGlyph", "CheckBox", "InnerCheck", "W,H,F" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "MeadowDashIndicator", "CheckBox", "DashIndicator", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.CheckBoxVisual), "TextInstance", "CheckBox", "TextInstance", "W" };
        yield return new object[] { "Meadow", typeof(Meadow.RadioButtonVisual), "MeadowRadioOuterFill", "RadioButton", "RadioBackground", "W,H,S,X" };
        yield return new object[] { "Meadow", typeof(Meadow.RadioButtonVisual), "MeadowRadioInnerDot", "RadioButton", "Radio", "W,H" };
        yield return new object[] { "Meadow", typeof(Meadow.RadioButtonVisual), "MeadowRadioFocusRing", "RadioButton", "FocusedIndicator", "W,H,S,X" };
        yield return new object[] { "Meadow", typeof(Meadow.RadioButtonVisual), "TextInstance", "RadioButton", "TextInstance", "W,X" };
        yield return new object[] { "Meadow", typeof(Meadow.ComboBoxVisual), "MeadowComboFill", "ComboBox", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ComboBoxVisual), "MeadowComboBorder", "ComboBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ComboBoxVisual), "MeadowComboFocusRing", "ComboBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ComboBoxVisual), "MeadowDropdownGlyph", "ComboBox", "IconInstance", "W,H,F" };
        yield return new object[] { "Meadow", typeof(Meadow.ListBoxVisual), "MeadowListBoxFill", "ListBox", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ListBoxVisual), "MeadowListBoxBorder", "ListBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ListBoxItemVisual), "MeadowListItemFill", "ListBoxItem", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ScrollViewerVisual), "MeadowScrollViewerFill", "ScrollViewer", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.ScrollViewerVisual), "MeadowScrollViewerBorder", "ScrollViewer", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TextBoxVisual), "MeadowTextInputFill", "TextBox", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.TextBoxVisual), "MeadowTextInputBorder", "TextBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TextBoxVisual), "MeadowTextInputFocusRing", "TextBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.PasswordBoxVisual), "MeadowTextInputFill", "PasswordBox", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.PasswordBoxVisual), "MeadowTextInputBorder", "PasswordBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.PasswordBoxVisual), "MeadowTextInputFocusRing", "PasswordBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TabItemVisual), "MeadowTabFill", "TabItem", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.TabItemVisual), "MeadowTabBorder", "TabItem", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TabItemVisual), "MeadowTabFocusRing", "TabItem", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.TabControlVisual), "MeadowTabControlFill", "TabControl", "ContentBackground", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.TabControlVisual), "MeadowTabControlBorder", "TabControl", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.SliderVisual), "MeadowSliderTrack", "Slider", "TrackBackground", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.SliderThumbVisual), "MeadowSliderThumbBody", "SliderThumb", "Body", "W,H,S" };
        yield return new object[] { "Meadow", typeof(Meadow.SliderThumbVisual), "MeadowSliderThumbFocusRing", "SliderThumb", "FocusedIndicator", "W,H,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ScrollBarThumbVisual), "MeadowScrollThumbBody", "ScrollBarThumb", "Background", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.ProgressBarVisual), "IndicatorInstance", "ProgressBar", "IndicatorInstance", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.MenuVisual), "MeadowMenuBottomSeparator", "Menu", "BottomSeparator", "W,H" };
        yield return new object[] { "Meadow", typeof(Meadow.MenuItemVisual), "MeadowMenuItemFill", "MenuItem", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.SplitterVisual), "MeadowSplitterFill", "Splitter", "LineInstance", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.WindowVisual), "MeadowWindowFill", "Window", "Background", "W,H,R" };
        yield return new object[] { "Meadow", typeof(Meadow.WindowVisual), "MeadowWindowBorder", "Window", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Meadow", typeof(Meadow.WindowVisual), "MeadowWindowTitleBarSeparator", "Window", "TitleBarSeparator", "W,H" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ButtonVisual), "BubblegumFill", "Button", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ButtonVisual), "BubblegumFocusRing", "Button", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ToggleButtonVisual), "BubblegumToggleFill", "ToggleButton", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.CheckBoxVisual), "BubblegumBoxFill", "CheckBox", "CheckBoxBackground", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.CheckBoxVisual), "BubblegumBoxBorder", "CheckBox", "BoxBorder", "W,H,R,S,X" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.CheckBoxVisual), "BubblegumBoxFocusRing", "CheckBox", "FocusedIndicator", "W,H,R,S,X" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.CheckBoxVisual), "BubblegumCheckGlyph", "CheckBox", "InnerCheck", "W,H,F" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.CheckBoxVisual), "BubblegumDashIndicator", "CheckBox", "DashIndicator", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.CheckBoxVisual), "TextInstance", "CheckBox", "TextInstance", "W" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.RadioButtonVisual), "BubblegumRadioOuterFill", "RadioButton", "RadioBackground", "W,H,S,X" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.RadioButtonVisual), "BubblegumRadioInnerDot", "RadioButton", "Radio", "W,H" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.RadioButtonVisual), "BubblegumRadioFocusRing", "RadioButton", "FocusedIndicator", "W,H,S,X" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.RadioButtonVisual), "TextInstance", "RadioButton", "TextInstance", "W,X" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ComboBoxVisual), "BubblegumComboFill", "ComboBox", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ComboBoxVisual), "BubblegumComboBorder", "ComboBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ComboBoxVisual), "BubblegumComboFocusRing", "ComboBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ComboBoxVisual), "BubblegumDropdownGlyph", "ComboBox", "IconInstance", "W,H,F" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ListBoxVisual), "BubblegumListBoxFill", "ListBox", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ListBoxVisual), "BubblegumListBoxBorder", "ListBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ListBoxItemVisual), "BubblegumListItemFill", "ListBoxItem", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ScrollViewerVisual), "BubblegumScrollViewerFill", "ScrollViewer", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ScrollViewerVisual), "BubblegumScrollViewerBorder", "ScrollViewer", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.TextBoxVisual), "BubblegumTextInputFill", "TextBox", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.TextBoxVisual), "BubblegumTextInputBorder", "TextBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.TextBoxVisual), "BubblegumTextInputFocusRing", "TextBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.PasswordBoxVisual), "BubblegumTextInputFill", "PasswordBox", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.PasswordBoxVisual), "BubblegumTextInputBorder", "PasswordBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.PasswordBoxVisual), "BubblegumTextInputFocusRing", "PasswordBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.TabItemVisual), "BubblegumTabFill", "TabItem", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.TabItemVisual), "BubblegumTabBorder", "TabItem", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.TabItemVisual), "BubblegumTabFocusRing", "TabItem", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.TabControlVisual), "BubblegumTabControlFill", "TabControl", "ContentBackground", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.TabControlVisual), "BubblegumTabControlBorder", "TabControl", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.SliderVisual), "BubblegumSliderTrack", "Slider", "TrackBackground", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.SliderThumbVisual), "BubblegumSliderThumbBody", "SliderThumb", "Body", "W,H" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.SliderThumbVisual), "BubblegumSliderThumbFocusRing", "SliderThumb", "FocusedIndicator", "W,H,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ScrollBarThumbVisual), "BubblegumScrollThumbBody", "ScrollBarThumb", "Background", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ProgressBarVisual), "IndicatorInstance", "ProgressBar", "IndicatorInstance", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.MenuVisual), "BubblegumMenuBottomSeparator", "Menu", "BottomSeparator", "W,H" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.MenuItemVisual), "BubblegumMenuItemFill", "MenuItem", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.SplitterVisual), "BubblegumSplitterFill", "Splitter", "LineInstance", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.WindowVisual), "BubblegumWindowFill", "Window", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.WindowVisual), "BubblegumWindowBorder", "Window", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.WindowVisual), "BubblegumWindowTitleBarSeparator", "Window", "TitleBarSeparator", "W,H" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.SliderThumbVisual), "BubblegumSliderThumbBody", "SliderThumb", "Body", "S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ProgressBarVisual), "ProgressBarTrack", "ProgressBar", "TrackBackground", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ListBoxVisual), "BubblegumListBoxFocusRing", "ListBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ScrollViewerVisual), "BubblegumScrollViewerFocusRing", "ScrollViewer", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.MenuVisual), "BubblegumMenuFill", "Menu", "Background", "W,H,R" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ListBoxItemVisual), "TextInstance", "ListBoxItem", "TextInstance", "W,X" };
        yield return new object[] { "Bubblegum", typeof(Bubblegum.ComboBoxVisual), "TextInstance", "ComboBox", "TextInstance", "W,X" };
        yield return new object[] { "Neon", typeof(Neon.ToggleButtonVisual), "NeonToggleFill", "ToggleButton", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.CheckBoxVisual), "NeonBoxFill", "CheckBox", "CheckBoxBackground", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.CheckBoxVisual), "NeonBoxBorder", "CheckBox", "BoxBorder", "W,H,R,S,X" };
        yield return new object[] { "Neon", typeof(Neon.CheckBoxVisual), "NeonBoxFocusRing", "CheckBox", "FocusedIndicator", "W,H,R,S,X" };
        yield return new object[] { "Neon", typeof(Neon.CheckBoxVisual), "NeonCheckGlyph", "CheckBox", "InnerCheck", "W,H,F" };
        yield return new object[] { "Neon", typeof(Neon.CheckBoxVisual), "NeonDashIndicator", "CheckBox", "DashIndicator", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.CheckBoxVisual), "TextInstance", "CheckBox", "TextInstance", "W" };
        yield return new object[] { "Neon", typeof(Neon.RadioButtonVisual), "NeonRadioOuterFill", "RadioButton", "RadioBackground", "W,H,S,X" };
        yield return new object[] { "Neon", typeof(Neon.RadioButtonVisual), "NeonRadioInnerDot", "RadioButton", "Radio", "W,H" };
        yield return new object[] { "Neon", typeof(Neon.RadioButtonVisual), "NeonRadioFocusRing", "RadioButton", "FocusedIndicator", "W,H,S,X" };
        yield return new object[] { "Neon", typeof(Neon.RadioButtonVisual), "TextInstance", "RadioButton", "TextInstance", "W,X" };
        yield return new object[] { "Neon", typeof(Neon.ComboBoxVisual), "NeonComboFill", "ComboBox", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.ComboBoxVisual), "NeonComboBorder", "ComboBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.ComboBoxVisual), "NeonComboFocusRing", "ComboBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.ComboBoxVisual), "NeonDropdownGlyph", "ComboBox", "IconInstance", "W,H,F" };
        yield return new object[] { "Neon", typeof(Neon.ListBoxVisual), "NeonListBoxFill", "ListBox", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.ListBoxVisual), "NeonListBoxBorder", "ListBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.ListBoxItemVisual), "NeonListItemFill", "ListBoxItem", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.ScrollViewerVisual), "NeonScrollViewerFill", "ScrollViewer", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.ScrollViewerVisual), "NeonScrollViewerBorder", "ScrollViewer", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.TextBoxVisual), "NeonTextInputFill", "TextBox", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.TextBoxVisual), "NeonTextInputBorder", "TextBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.PasswordBoxVisual), "NeonTextInputFill", "PasswordBox", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.PasswordBoxVisual), "NeonTextInputBorder", "PasswordBox", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.TabItemVisual), "NeonTabFill", "TabItem", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.TabItemVisual), "NeonTabBorder", "TabItem", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.TabItemVisual), "NeonTabFocusRing", "TabItem", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.TabControlVisual), "NeonTabControlFill", "TabControl", "ContentBackground", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.TabControlVisual), "NeonTabControlBorder", "TabControl", "BorderInstance", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.SliderVisual), "NeonSliderTrack", "Slider", "TrackBackground", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.SliderThumbVisual), "NeonSliderThumbBody", "SliderThumb", "Body", "W,H" };
        yield return new object[] { "Neon", typeof(Neon.SliderThumbVisual), "NeonSliderThumbFocusRing", "SliderThumb", "FocusedIndicator", "W,H,S" };
        yield return new object[] { "Neon", typeof(Neon.ProgressBarVisual), "IndicatorInstance", "ProgressBar", "IndicatorInstance", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.MenuVisual), "NeonMenuBottomSeparator", "Menu", "BottomSeparator", "W,H" };
        yield return new object[] { "Neon", typeof(Neon.MenuItemVisual), "NeonMenuItemFill", "MenuItem", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.SplitterVisual), "NeonSplitterFill", "Splitter", "LineInstance", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.WindowVisual), "NeonWindowFill", "Window", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.WindowVisual), "NeonWindowTitleBarSeparator", "Window", "TitleBarSeparator", "W,H" };
        yield return new object[] { "Neon", typeof(Neon.ButtonVisual), "NeonButtonFill", "Button", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.ButtonVisual), "NeonButtonBorder", "Button", "Background", "S" };
        yield return new object[] { "Neon", typeof(Neon.ButtonVisual), "NeonButtonFocusRing", "Button", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.ToggleButtonVisual), "NeonToggleBorder", "ToggleButton", "Background", "S" };
        yield return new object[] { "Neon", typeof(Neon.ScrollBarThumbVisual), "NeonScrollThumbBody", "ScrollBarThumb", "Body", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.WindowVisual), "NeonWindowBorder", "Window", "Background", "S" };
        yield return new object[] { "Neon", typeof(Neon.ListBoxVisual), "NeonListBoxFocusRing", "ListBox", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.ScrollViewerVisual), "NeonScrollViewerFocusRing", "ScrollViewer", "FocusedIndicator", "W,H,R,S" };
        yield return new object[] { "Neon", typeof(Neon.MenuVisual), "NeonMenuFill", "Menu", "Background", "W,H,R" };
        yield return new object[] { "Neon", typeof(Neon.ListBoxItemVisual), "TextInstance", "ListBoxItem", "TextInstance", "W,X" };
        yield return new object[] { "Neon", typeof(Neon.ComboBoxVisual), "TextInstance", "ComboBox", "TextInstance", "W,X" };
    }

    [Theory]
    [MemberData(nameof(ShapePairs))]
    public void TemplateShape_ShouldMatchCodeVisualGeometry(string theme, Type visualType, string codeShape, string templateFile, string templateInstance, string properties)
    {
        GraphicalUiElement visual = (GraphicalUiElement)CreateWithDefaults(visualType);
        GraphicalUiElement shape = Descendants(visual).FirstOrDefault(c => c.Name == codeShape)
            ?? throw new InvalidOperationException($"{visualType.Name} has no {codeShape}");
        Dictionary<string, string> template = ReadDefaultState(theme, templateFile, out List<string> instanceOrder);
        instanceOrder.ShouldContain(templateInstance, $"{theme}/{templateFile}.gucx has no {templateInstance}");
        // An unset CornerRadius is the Rectangle default, 0. Adding 0 turns a stored -0 into 0.
        string Raw(string name) =>
            !template.TryGetValue(templateInstance + "." + name, out string? value) ? (name == "CornerRadius" ? "0" : "unset")
            : float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? (number + 0f).ToString(CultureInfo.InvariantCulture)
            : value;

        List<string> code = new();
        List<string> fromTemplate = new();
        void Add(string name, object codeValue, string templateValue)
        {
            code.Add($"{name} {Convert.ToString(codeValue, CultureInfo.InvariantCulture)}");
            fromTemplate.Add($"{name} {templateValue}");
        }
        foreach (string property in properties.Split(','))
        {
            switch (property)
            {
                case "W":
                    Add("Width", shape.Width + 0f, Raw("Width"));
                    Add("WidthUnits", (int)shape.WidthUnits, Raw("WidthUnits"));
                    break;
                case "H":
                    Add("Height", shape.Height + 0f, Raw("Height"));
                    Add("HeightUnits", (int)shape.HeightUnits, Raw("HeightUnits"));
                    break;
                case "R": Add("CornerRadius", CornerRadius(shape), Raw("CornerRadius")); break;
                case "S": Add("StrokeWidth", StrokeWidth(shape), Raw("StrokeWidth")); break;
                case "X": Add("X", shape.X + 0f, Raw("X")); break;
                case "F": Add("FontSize", ((TextRuntime)shape).FontSize, Raw("FontSize")); break;
                default: throw new ArgumentException(property);
            }
        }

        string.Join(", ", fromTemplate).ShouldBe(string.Join(", ", code),
            $"{theme}/{templateFile}.gucx's {templateInstance} must match {visualType.Name}'s {codeShape}");
    }

    // A focus ring the code visual doesn't have still has to hug the template's body: its corner radius is the
    // body's plus the inset, as every code ring is built.
    [Theory]
    [InlineData("Meadow", "ListBox", "BorderInstance")]
    [InlineData("Meadow", "ScrollViewer", "BorderInstance")]
    [InlineData("Bubblegum", "ScrollBarThumb", "Background")]
    [InlineData("Neon", "TextBox", "Background")]
    [InlineData("Neon", "PasswordBox", "Background")]
    public void TemplateOnlyFocusRing_ShouldFollowBodyRadius(string theme, string templateFile, string body)
    {
        Dictionary<string, string> template = ReadDefaultState(theme, templateFile, out _);
        float Get(string name) => float.Parse(template[name], CultureInfo.InvariantCulture);
        float inset = (Get("FocusedIndicator.Width") - Get(body + ".Width")) / 2f;

        Get("FocusedIndicator.CornerRadius").ShouldBe(Get(body + ".CornerRadius") + inset,
            $"{theme}/{templateFile}.gucx's FocusedIndicator must round like its {body} plus the {inset}px inset");
    }

    private static IEnumerable<GraphicalUiElement> Descendants(GraphicalUiElement parent)
    {
        foreach (GraphicalUiElement child in parent.Children.OfType<GraphicalUiElement>())
        {
            yield return child;
            foreach (GraphicalUiElement grandchild in Descendants(child))
            {
                yield return grandchild;
            }
        }
    }

    private static float CornerRadius(GraphicalUiElement shape) => shape is RectangleRuntime rectangle ? rectangle.CornerRadius : 0f;

    private static float StrokeWidth(GraphicalUiElement shape) => shape switch
    {
        RectangleRuntime rectangle => rectangle.StrokeWidth,
        CircleRuntime circle => circle.StrokeWidth,
        _ => 0f,
    };

    private static Dictionary<string, string> ReadDefaultState(string theme, string templateFile, out List<string> instanceOrder)
    {
        string relative = Path.Combine("Tools", "Gum.ProjectServices", "Templates", "FormsThemes", theme, "Components", theme, templateFile + ".gucx");
        string? path = null;
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null && path == null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, relative);
            path = File.Exists(candidate) ? candidate : null;
        }
        XElement root = XDocument.Load(path ?? throw new FileNotFoundException(relative)).Root!;
        instanceOrder = root.Elements("Instance").Select(i => (string)i.Attribute("Name")!).ToList();
        return root.Element("State")!.Elements("Variable")
            .ToDictionary(v => (string)v.Attribute("Name")!, v => (string?)v.Element("Value") ?? "");
    }

    private static object CreateWithDefaults(Type type)
    {
        ConstructorInfo ctor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        object?[] args = ctor.GetParameters()
            .Select(p => p.HasDefaultValue ? p.DefaultValue : null)
            .ToArray();
        return ctor.Invoke(args);
    }
}
