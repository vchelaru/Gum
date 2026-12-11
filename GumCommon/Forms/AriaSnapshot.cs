using Gum.Forms.Controls;
using Gum.Forms.Controls.Primitives;
using Gum.Forms.Controls.Games;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Gum.Forms;

/// <summary>
/// One node of a Gum accessibility tree. Field names follow WAI-ARIA. Built on demand by
/// <see cref="AriaSnapshot.BuildTree"/>; nothing is stored on the visuals.
/// </summary>
internal class AccessibilityNode
{
    /// <summary>The WAI-ARIA role, such as "button" or "checkbox", or "text" for a plain text run.</summary>
    public string Role { get; set; } = "";

    /// <summary>The accessible name (for "text", the text itself).</summary>
    public string? Name { get; set; }

    /// <summary>The value of a textbox, combobox, slider or progressbar.</summary>
    public string? Value { get; set; }

    /// <summary>aria-checked: true, false or null for mixed. Only read when <see cref="IsCheckable"/>.</summary>
    public bool? Checked { get; set; }

    /// <summary>Whether the role has aria-checked (checkbox, radio).</summary>
    public bool IsCheckable { get; set; }

    public bool Disabled { get; set; }
    public bool Selected { get; set; }
    public bool? Expanded { get; set; }
    public bool? Pressed { get; set; }

    public List<AccessibilityNode> Children { get; } = new();
}

/// <summary>
/// Builds a WAI-ARIA accessibility tree from the live visual tree and writes it in Playwright's
/// ARIA snapshot YAML format (the format of <c>locator.ariaSnapshot()</c> and
/// <c>toMatchAriaSnapshot</c>). Stateless: each call walks the tree again and allocates one node per
/// element that has meaning, plus the strings and builders for the output.
/// </summary>
internal static class AriaSnapshot
{
    /// <summary>Builds the tree under the given roots. Null roots are skipped.</summary>
    public static List<AccessibilityNode> BuildTree(params GraphicalUiElement?[] roots)
    {
        List<AccessibilityNode> result = new();
        foreach (GraphicalUiElement? root in roots)
        {
            if (root != null)
            {
                AddChildrenOf(root, result);
            }
        }
        WrapOrphans(result, parentRole: null);
        return result;
    }

    /// <summary>Builds the tree under the given roots and returns it as ARIA snapshot YAML.</summary>
    public static string ToYaml(params GraphicalUiElement?[] roots) => ToYaml(BuildTree(roots));

    public static string ToYaml(List<AccessibilityNode> nodes)
    {
        StringBuilder builder = new();
        WriteAll(nodes, builder, 0);
        return builder.ToString();
    }

    // Playwright joins adjacent text into one "- text:" line, so the YAML does too. The tree keeps
    // each run separate, with its own bounds.
    private static void WriteAll(List<AccessibilityNode> nodes, StringBuilder builder, int depth)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            AccessibilityNode node = nodes[i];
            if (node.Role == "text")
            {
                StringBuilder text = new(node.Name);
                while (i + 1 < nodes.Count && nodes[i + 1].Role == "text")
                {
                    i++;
                    text.Append(' ').Append(nodes[i].Name);
                }
                builder.Append(' ', depth * 2).Append("- text: ").Append(YamlScalar(text.ToString())).Append('\n');
                continue;
            }
            Write(node, builder, depth);
        }
    }

    private static void AddChildrenOf(GraphicalUiElement element, List<AccessibilityNode> into)
    {
        if (element.Children == null)
        {
            return;
        }
        foreach (GraphicalUiElement child in element.Children)
        {
            Add(child, into);
        }
    }

    private static void Add(GraphicalUiElement element, List<AccessibilityNode> into)
    {
        if (!element.Visible)
        {
            return;
        }

        if (element is InteractiveGue interactive && interactive.FormsControlAsObject is FrameworkElement control)
        {
            AddControl(element, control, into);
            return;
        }

        AddPlain(element, into);
    }

    // A visual with no control role: its own text (if any) and its children, hoisted.
    private static void AddPlain(GraphicalUiElement element, List<AccessibilityNode> into)
    {
        if (element.RenderableComponent is IText text && !string.IsNullOrWhiteSpace(text.RawText))
        {
            into.Add(new AccessibilityNode { Role = "text", Name = Normalize(text.RawText) });
        }

        AddChildrenOf(element, into);
    }

    private static void AddControl(GraphicalUiElement element, FrameworkElement control, List<AccessibilityNode> into)
    {
        // Controls a screen reader would not announce: scroll bars (browsers do not expose native
        // ones), and layout-only controls whose children are hoisted.
        if (control is ScrollBar)
        {
            return;
        }

        string? role = RoleOf(control);
        if (role == null)
        {
            AddPlain(element, into);
            return;
        }

        AccessibilityNode node = new()
        {
            Role = role,
            Disabled = !control.IsEnabled,
        };

        switch (control)
        {
            case ToggleButton toggle when role is "checkbox" or "radio":
                node.IsCheckable = true;
                node.Checked = toggle.IsChecked;
                break;
            case ToggleButton toggle:
                node.Pressed = toggle.IsChecked;
                break;
            case TextBoxBase textBox:
                // The placeholder is the name of last resort for a text field (HTML-AAM).
                node.Name = NullIfEmpty(textBox.Placeholder);
                node.Value = (control as TextBox)?.Text; // PasswordBox: never expose the value
                break;
            case ComboBox comboBox:
                node.Value = comboBox.Text;
                node.Expanded = comboBox.IsDropDownOpen;
                break;
            case RangeBase range:
                node.Value = range.Value.ToString(CultureInfo.InvariantCulture);
                break;
            case ListBoxItem item:
                node.Selected = item.IsSelected;
                break;
            case TabItem tab:
                node.Selected = tab.IsSelected;
                break;
            case Expander expander:
                node.Expanded = expander.IsExpanded;
                node.Name = NullIfEmpty(expander.Header);
                break;
            case MenuItem menuItem:
                node.Name = NullIfEmpty(menuItem.Header);
                break;
        }

        if (IsContainerRole(role))
        {
            AddChildrenOf(element, node.Children);
            WrapOrphans(node.Children, role);
        }
        else if (node.Name == null && role != "textbox" && role != "combobox")
        {
            // Name from content (accname): the control's own text.
            node.Name = NullIfEmpty(Normalize(CollectText(element)));
        }

        // Fall back to the tooltip, as accname does last.
        if (node.Name == null && control.ToolTip is string tip)
        {
            node.Name = NullIfEmpty(tip);
        }

        if (node.Name != null)
        {
            node.Name = Normalize(node.Name);
        }

        into.Add(node);
    }

    // WAI-ARIA requires these roles inside a context role. Gum's visual tree does not always have a
    // control for it (TabControl's header row, a submenu popup), so a run of them that is not already
    // inside the context gets one.
    private static string? RequiredContextOf(string role) => role switch
    {
        "tab" => "tablist",
        "menuitem" => "menu",
        "option" => "listbox",
        _ => null,
    };

    private static bool IsInContext(string role, string? parentRole) => role switch
    {
        "menuitem" => parentRole is "menu" or "menubar",
        _ => parentRole == RequiredContextOf(role),
    };

    private static void WrapOrphans(List<AccessibilityNode> nodes, string? parentRole)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            string role = nodes[i].Role;
            string? context = RequiredContextOf(role);
            if (context == null || IsInContext(role, parentRole))
            {
                continue;
            }

            AccessibilityNode wrapper = new() { Role = context };
            int end = i;
            while (end < nodes.Count && nodes[end].Role == role)
            {
                wrapper.Children.Add(nodes[end]);
                end++;
            }
            nodes.RemoveRange(i, end - i);
            nodes.Insert(i, wrapper);
        }
    }

    private static string? RoleOf(FrameworkElement control) => control switch
    {
        CheckBox => "checkbox",
        RadioButton => "radio",
        ToggleButton => "button",
        Button => "button",
        TextBoxBase => "textbox",
        ComboBox => "combobox",
        ListBoxItem => "option",
        ListBox => "listbox",
        Slider => "slider",
        ProgressBar => "progressbar",
        MenuItem => "menuitem",
        Menu => "menubar",
        TabItem => "tab",
        TabPage => "tabpanel",
        Expander => "group",
        Window => "dialog",
        DialogBox => "dialog",
        Tooltip => "tooltip",
        Image => "img",
        // Label's text is picked up as a plain text node, like a browser's static text.
        _ => null,
    };

    private static bool IsContainerRole(string role) =>
        role is "listbox" or "menubar" or "tabpanel" or "group" or "dialog";

    private static string CollectText(GraphicalUiElement element)
    {
        StringBuilder builder = new();
        CollectText(element, builder);
        return builder.ToString();
    }

    private static void CollectText(GraphicalUiElement element, StringBuilder builder)
    {
        if (!element.Visible)
        {
            return;
        }
        if (element.RenderableComponent is IText text && !string.IsNullOrWhiteSpace(text.RawText))
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }
            builder.Append(text.RawText);
        }
        if (element.Children != null)
        {
            foreach (GraphicalUiElement child in element.Children)
            {
                CollectText(child, builder);
            }
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }
        // Playwright normalizes whitespace (multi-line text becomes one line).
        StringBuilder builder = new();
        bool lastWasSpace = false;
        foreach (char c in value!.Trim())
        {
            bool isSpace = char.IsWhiteSpace(c);
            if (isSpace && lastWasSpace)
            {
                continue;
            }
            builder.Append(isSpace ? ' ' : c);
            lastWasSpace = isSpace;
        }
        return builder.ToString();
    }

    private static void Write(AccessibilityNode node, StringBuilder builder, int depth)
    {
        builder.Append(' ', depth * 2).Append("- ");

        if (node.Role == "text")
        {
            builder.Append("text: ").Append(YamlScalar(node.Name ?? "")).Append('\n');
            return;
        }

        builder.Append(node.Role);
        if (node.Name != null)
        {
            builder.Append(' ').Append(Quote(node.Name));
        }
        if (node.IsCheckable)
        {
            builder.Append(node.Checked switch { true => " [checked]", null => " [checked=mixed]", _ => "" });
        }
        if (node.Disabled)
        {
            builder.Append(" [disabled]");
        }
        if (node.Expanded == true)
        {
            builder.Append(" [expanded]");
        }
        if (node.Pressed != null)
        {
            builder.Append(node.Pressed switch { true => " [pressed]", _ => "" });
        }
        if (node.Selected)
        {
            builder.Append(" [selected]");
        }

        if (node.Children.Count > 0)
        {
            builder.Append(":\n");
            WriteAll(node.Children, builder, depth + 1);
        }
        else if (!string.IsNullOrEmpty(node.Value))
        {
            builder.Append(": ").Append(YamlScalar(node.Value!)).Append('\n');
        }
        else
        {
            builder.Append('\n');
        }
    }

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";

    // Plain YAML scalars are fine for ordinary text; anything YAML could misread is quoted. Numbers are
    // quoted too: Playwright's ariaSnapshot() writes 50, but its toMatchAriaSnapshot template parser
    // (1.49) fails on an unquoted number ("container is not iterable"), and the output is meant to be
    // usable as a template.
    private static readonly char[] LineBreakOrTab = { '\r', '\n', '\t' };

    private static string YamlScalar(string value)
    {
        bool needsQuotes = value.Length == 0
            || value.Contains(": ") || value.Contains(" #") || value.EndsWith(":")
            || "-?:,[]{}#&*!|>'\"%@`".IndexOf(value[0]) >= 0
            || char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[value.Length - 1])
            || value.IndexOfAny(LineBreakOrTab) >= 0
            || double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
            || value is "true" or "false" or "null" or "~";
        return needsQuotes ? Quote(value) : value;
    }
}
