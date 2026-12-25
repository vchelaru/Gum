using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Every built-in control that keeps a reference to a child of its Visual must move it to the child a hot reload
/// puts there, by overriding <c>RefreshNamedChildren</c>, and keep working while a child is gone (#9739). The controls and their fields are found by
/// reflection, so a new control or a new field is checked without being listed here.
/// </summary>
public class NamedChildrenCoverageTests : BaseTestClass
{
    [Fact]
    public void RefreshNamedChildren_EveryControl_HoldsTheChildThatReplacedTheOneItKept()
    {
        List<string> stale = new List<string>();
        HashSet<Type> checkedTypes = new HashSet<Type>();

        foreach (Type type in typeof(FrameworkElement).Assembly.GetTypes()
            .Where(type => typeof(FrameworkElement).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters)
            .OrderBy(type => type.FullName, StringComparer.Ordinal))
        {
            foreach (string? name in KeptChildren(Create(type)).Select(kept => kept.Child.Name).Distinct().ToList())
            {
                FrameworkElement control = Create(type);
                List<(FieldInfo Field, GraphicalUiElement Child)> before =
                    KeptChildren(control).Where(kept => kept.Child.Name == name).ToList();
                GraphicalUiElement old = before[0].Child;
                GraphicalUiElement replacement = Replace(old);
                checkedTypes.Add(type);

                try
                {
                    control.RefreshNamedChildrenAfterReload();
                }
                catch (Exception exception)
                {
                    stale.Add($"{type.Name} ({name}) threw {exception}");
                    continue;
                }

                foreach (FieldInfo field in before.Select(kept => kept.Field).Distinct())
                {
                    List<GraphicalUiElement> held = VisualsIn(field.GetValue(control)).ToList();
                    if (held.Contains(old) || !held.Contains(replacement))
                    {
                        stale.Add($"{type.Name}.{field.Name} ({name})");
                    }
                }
            }
        }

        stale.ShouldBeEmpty("these fields still hold a child that is gone: look it up in RefreshNamedChildren");
        // So the search above cannot stop finding fields unnoticed.
        foreach (Type expected in new[]
        {
            typeof(Button), typeof(CheckBox), typeof(ComboBox), typeof(ListBox), typeof(ListBoxItem),
            typeof(MenuItem), typeof(PasswordBox), typeof(RadioButton), typeof(ScrollBar), typeof(ScrollViewer),
            typeof(Slider), typeof(TextBox), typeof(Window)
        })
        {
            checkedTypes.ShouldContain(expected);
        }
    }

    /// <summary>
    /// A save halfway through an edit can take any child away while the game runs, so no public property or method may
    /// throw then unless it also throws with every child there.
    /// </summary>
    [Fact]
    public void PublicMembers_EveryControlAfterAReloadRemovedAChild_ThrowNothingNew()
    {
        List<string> failures = new List<string>();
        int removals = 0;
        foreach (Type type in typeof(FrameworkElement).Assembly.GetTypes()
            .Where(type => typeof(FrameworkElement).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters)
            .OrderBy(type => type.FullName, StringComparer.Ordinal))
        {
            FrameworkElement complete = Create(type);
            if (complete.Visual == null)
            {
                continue;
            }
            List<string> names = complete.Visual.Descendants().OfType<GraphicalUiElement>()
                .Select(child => child.Name).Where(name => !string.IsNullOrEmpty(name)).Distinct().ToList()!;
            HashSet<string> throwingAnyway = UsePublicMembers(complete).Select(failure => failure.Member).ToHashSet();

            foreach (string name in names)
            {
                FrameworkElement control = Create(type);
                foreach (GraphicalUiElement child in control.Visual!.Descendants().OfType<GraphicalUiElement>()
                    .Where(child => child.Name == name).ToList())
                {
                    child.Parent = null;
                }
                try
                {
                    control.RefreshNamedChildrenAfterReload();
                }
                catch (Exception)
                {
                    // A control that needs the child keeps the one it had; the reload reports it.
                }
                removals++;

                failures.AddRange(UsePublicMembers(control)
                    .Where(failure => !throwingAnyway.Contains(failure.Member))
                    .Select(failure => $"{type.Name} without {name}: {failure.Member} threw {failure.Exception.GetType().Name} {failure.Exception.Message}"));
            }
        }

        failures.ShouldBeEmpty();
        removals.ShouldBeGreaterThan(50);
    }

    /// <summary>
    /// A child removed for good leaves the control as a restart would show it: the same as one whose Visual never had
    /// the child, and with no input handler left on it. The exceptions are the children a control stays on, so that game code
    /// keeps working until the next save: the panels that hold content are skipped here, and a text it stays on must
    /// still read as before.
    /// </summary>
    [Fact]
    public void Control_AfterAReloadRemovedAChild_IsLikeOneBuiltWithoutIt()
    {
        List<string> differences = new List<string>();
        int compared = 0;
        foreach (Type type in typeof(FrameworkElement).Assembly.GetTypes()
            .Where(type => typeof(FrameworkElement).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters)
            .OrderBy(type => type.FullName, StringComparer.Ordinal))
        {
            FrameworkElement complete = Create(type);
            if (complete.Visual == null)
            {
                continue;
            }
            foreach (string name in complete.Visual.Descendants().OfType<GraphicalUiElement>()
                .Select(child => child.Name).OfType<string>().Where(name => name.Length > 0).Distinct().ToList())
            {
                FrameworkElement restarted = Create(type);
                InteractiveGue visual = restarted.Visual!;
                restarted.Visual = null;
                RemoveChildren(visual, name);
                try
                {
                    restarted.Visual = visual;
                }
                catch (Exception)
                {
                    // It cannot start without this child, so the reload keeps the one it had.
                    continue;
                }

                FrameworkElement reloaded = Create(type);
                InteractiveGue reloadedVisual = reloaded.Visual!;
                if (reloadedVisual.Descendants().OfType<GraphicalUiElement>().Where(child => child.Name == name)
                    .Any(child => IsContentPanel(child) || child.Descendants().OfType<GraphicalUiElement>().Any(IsContentPanel)))
                {
                    continue;
                }
                reloaded.Visual = null;
                reloaded.Visual = reloadedVisual;
                Dictionary<string, string> before = Describe(reloaded);
                List<GraphicalUiElement> removed = RemoveChildren(reloadedVisual, name);
                reloaded.RefreshNamedChildrenAfterReload();
                compared++;

                foreach (ScrollBar scrollBar in new[] { restarted, reloaded }.OfType<ScrollBar>())
                {
                    // Set by the owner. A running bar keeps what it has, where a new one starts from defaults.
                    scrollBar.ViewportSize = 20;
                    scrollBar.LargeChange = 20;
                    scrollBar.SmallChange = 5;
                }

                Dictionary<string, string> expected = Describe(restarted);
                if (StaysOnRemovedText(reloaded, removed))
                {
                    foreach (string property in new[] { "Text", "Header" }.Where(before.ContainsKey))
                    {
                        expected[property] = before[property];
                    }
                }
                differences.AddRange(Describe(reloaded)
                    .Where(entry => expected.TryGetValue(entry.Key, out string? value) && value != entry.Value)
                    .Select(entry => $"{type.Name} without {name}: {entry.Key} is {entry.Value}, expected {expected[entry.Key]}"));
                differences.AddRange(removed.Where(child => HandlersOf(child, reloaded).Any())
                    .Select(child => $"{type.Name} without {name}: still handles {string.Join(", ", HandlersOf(child, reloaded))} of the removed child"));
            }
        }

        differences.ShouldBeEmpty();
        compared.ShouldBeGreaterThan(50);
    }

    private static bool IsContentPanel(GraphicalUiElement visual) =>
        visual.Name is "InnerPanelInstance" or "ContentPanelInstance" or "ContentContainer";

    private static List<GraphicalUiElement> RemoveChildren(InteractiveGue visual, string name)
    {
        List<GraphicalUiElement> removed = visual.Descendants().OfType<GraphicalUiElement>().Where(child => child.Name == name).ToList();
        foreach (GraphicalUiElement child in removed)
        {
            child.Parent = null;
        }
        return removed;
    }

    private static bool StaysOnRemovedText(FrameworkElement control, List<GraphicalUiElement> removed) =>
        removed.Any(child => KeptChildren(control, child)
            .Any(kept => kept.Child.RenderableComponent is RenderingLibrary.Graphics.IText));

    // A member that throws is part of the description. Leaving it out would skip the comparison only in builds with
    // FULL_DIAGNOSTICS, where a getter throws for a missing child that it otherwise returns null for.
    private static Dictionary<string, string> Describe(FrameworkElement control)
    {
        Dictionary<string, string> description = new Dictionary<string, string>();
        foreach (PropertyInfo property in control.GetType().GetProperties()
            .Where(property => property.GetIndexParameters().Length == 0
                && (property.PropertyType.IsPrimitive || property.PropertyType.IsEnum || property.PropertyType == typeof(string))))
        {
            try
            {
                description[property.Name] = property.GetValue(control)?.ToString() ?? "null";
            }
            catch (TargetInvocationException exception)
            {
                description[property.Name] = $"throwing {exception.InnerException!.GetType().Name}";
            }
        }
        int index = 0;
        foreach (GraphicalUiElement child in control.Visual!.Descendants().OfType<GraphicalUiElement>())
        {
            description[$"child {index++}"] = child.AbsoluteVisible
                ? $"{child.Name} {child.AbsoluteX},{child.AbsoluteY} {child.AbsoluteWidth}x{child.AbsoluteHeight}"
                : $"{child.Name} hidden";
        }
        description["child count"] = index.ToString();
        return description;
    }

    private static IEnumerable<string> HandlersOf(GraphicalUiElement visual, object subscriber)
    {
        for (Type? type = visual.GetType(); type != null; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (typeof(Delegate).IsAssignableFrom(field.FieldType) && field.GetValue(visual) is Delegate handlers
                    && handlers.GetInvocationList().Any(handler => handler.Target == subscriber))
                {
                    yield return field.Name;
                }
            }
        }
    }

    private static List<(string Member, Exception Exception)> UsePublicMembers(FrameworkElement control)
    {
        List<(string, Exception)> failures = new List<(string, Exception)>();
        void Use(string member, Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failures.Add((member, (exception as TargetInvocationException)?.InnerException ?? exception));
            }
        }

        if (control is ItemsControl itemsControl)
        {
            Use("Items.Add", () => { itemsControl.Items.Add("one"); itemsControl.Items.Add("two"); });
            Use("Items.RemoveAt", () => itemsControl.Items.RemoveAt(0));
        }
        // Instance members only: setting a static one, such as ListBox.ToggleSelectionModifierKey, would change later tests.
        foreach (PropertyInfo property in control.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.GetIndexParameters().Length == 0 && property.Name != nameof(FrameworkElement.Visual))
            .OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            Use("get " + property.Name, () => property.GetValue(control));
            if (property.SetMethod?.IsPublic == true)
            {
                foreach (object value in SampleValues(property.PropertyType))
                {
                    Use("set " + property.Name, () => property.SetValue(control, value));
                }
            }
        }
        foreach (MethodInfo method in control.GetType().GetMethods()
            .Where(method => !method.IsSpecialName && !method.IsStatic && !method.ContainsGenericParameters
                && method.DeclaringType != typeof(object))
            .OrderBy(method => method.ToString(), StringComparer.Ordinal))
        {
            object?[] arguments = method.GetParameters()
                .Select(parameter => SampleValues(parameter.ParameterType).FirstOrDefault() ?? (parameter.HasDefaultValue ? parameter.DefaultValue : null))
                .ToArray();
            if (method.GetParameters().Where((parameter, index) => arguments[index] == null && !parameter.HasDefaultValue).Any())
            {
                continue;
            }
            Use("call " + method, () => method.Invoke(control, arguments));
        }
        return failures;
    }

    private static object[] SampleValues(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(string) || type == typeof(object) ? new object[] { "x" }
            : type == typeof(bool) ? new object[] { true, false }
            : type == typeof(int) ? new object[] { 1, 0 }
            : type == typeof(float) ? new object[] { 3f, 1f }
            : type == typeof(double) ? new object[] { 30.0, 5.0 }
            : type == typeof(IList) ? new object[] { new List<object> { "a", "b" } }
            : type == typeof(IEnumerable<string>) ? new object[] { new[] { "page" } }
            : type == typeof(FrameworkElement) ? new object[] { new Button() }
            : type.IsEnum ? Enum.GetValues(type).Cast<object>().ToArray()
            : Array.Empty<object>();
    }

    private static FrameworkElement Create(Type type) => (FrameworkElement)New(type);

    // Through the public constructor that needs no arguments; the default Visuals take optional ones.
    private static object New(Type type)
    {
        ConstructorInfo constructor = type.GetConstructors()
            .Where(candidate => candidate.GetParameters().All(parameter => parameter.IsOptional))
            .OrderBy(candidate => candidate.GetParameters().Length)
            .FirstOrDefault() ?? throw new InvalidOperationException($"{type.FullName} has no constructor without required parameters.");
        return constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
    }

    private static List<(FieldInfo Field, GraphicalUiElement Child)> KeptChildren(FrameworkElement control) =>
        KeptChildren(control, control.Visual).Where(kept => kept.Child != control.Visual).ToList();

    // The fields of the control that hold the ancestor or a visual inside it.
    private static List<(FieldInfo Field, GraphicalUiElement Child)> KeptChildren(FrameworkElement control, GraphicalUiElement? ancestor)
    {
        List<(FieldInfo, GraphicalUiElement)> kept = new List<(FieldInfo, GraphicalUiElement)>();
        for (Type? type = control.GetType(); type != null && type != typeof(object); type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                foreach (GraphicalUiElement child in VisualsIn(field.GetValue(control)))
                {
                    if (IsInside(child, ancestor))
                    {
                        kept.Add((field, child));
                    }
                }
            }
        }
        return kept;
    }

    private static IEnumerable<GraphicalUiElement> VisualsIn(object? value) => value switch
    {
        GraphicalUiElement visual => new[] { visual },
        FrameworkElement { Visual: { } visual } => new GraphicalUiElement[] { visual },
        string => Array.Empty<GraphicalUiElement>(),
        IList list => list.Cast<object?>().SelectMany(VisualsIn).ToList(),
        _ => Array.Empty<GraphicalUiElement>()
    };

    private static bool IsInside(GraphicalUiElement child, GraphicalUiElement? ancestor)
    {
        for (GraphicalUiElement? parent = child; parent != null; parent = parent.Parent as GraphicalUiElement)
        {
            if (parent == ancestor)
            {
                return true;
            }
        }
        return false;
    }

    private static GraphicalUiElement Replace(GraphicalUiElement old)
    {
        GraphicalUiElement replacement = old.GetType() == typeof(InteractiveGue)
            ? new ContainerRuntime()
            : (GraphicalUiElement)New(old.GetType());
        replacement.Name = old.Name;

        // What the old child held stays in the tree, as a reload keeps instances whose parent was replaced.
        replacement.Children.Clear();
        foreach (GraphicalUiElement child in old.Children.ToList())
        {
            child.Parent = replacement;
        }

        GraphicalUiElement parent = (GraphicalUiElement)old.Parent!;
        int index = parent.Children.IndexOf(old);
        parent.Children.RemoveAt(index);
        parent.Children.Insert(index, replacement);
        return replacement;
    }
}
