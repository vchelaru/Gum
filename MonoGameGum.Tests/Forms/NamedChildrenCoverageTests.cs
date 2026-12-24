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
/// puts there, by overriding <c>RefreshNamedChildren</c> (#9739). The controls and their fields are found by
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
                    control.RefreshNamedChildren();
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

    private static List<(FieldInfo Field, GraphicalUiElement Child)> KeptChildren(FrameworkElement control)
    {
        List<(FieldInfo, GraphicalUiElement)> kept = new List<(FieldInfo, GraphicalUiElement)>();
        for (Type? type = control.GetType(); type != null && type != typeof(object); type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                foreach (GraphicalUiElement child in VisualsIn(field.GetValue(control)))
                {
                    if (child != control.Visual && IsInside(child, control.Visual))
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
