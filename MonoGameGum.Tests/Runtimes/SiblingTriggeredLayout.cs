using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A top-to-bottom stack with two rows: Subject, whose subtree each test fills and changes, and Sibling,
/// a plain row whose size change is the only thing that lays the stack out again after the change.
/// </summary>
internal sealed class SiblingRows
{
    public ContainerRuntime Root { get; }
    public ContainerRuntime Subject { get; }
    public ContainerRuntime Sibling { get; }

    SiblingRows()
    {
        Root = new ContainerRuntime { Name = "Root" };
        Root.WidthUnits = DimensionUnitType.Absolute;
        Root.Width = 400;
        Root.HeightUnits = DimensionUnitType.RelativeToChildren;
        Root.Height = 0;
        Root.ChildrenLayout = ChildrenLayout.TopToBottomStack;

        Subject = new ContainerRuntime { Name = "Subject" };
        Subject.WidthUnits = DimensionUnitType.RelativeToChildren;
        Subject.HeightUnits = DimensionUnitType.RelativeToChildren;
        Subject.Width = 0;
        Subject.Height = 0;
        Root.AddChild(Subject);

        Sibling = new ContainerRuntime { Name = "Sibling" };
        Sibling.WidthUnits = DimensionUnitType.Absolute;
        Sibling.HeightUnits = DimensionUnitType.Absolute;
        Sibling.Width = 100;
        Sibling.Height = 20;
        Root.AddChild(Sibling);
    }

    public static SiblingRows Build(Action<SiblingRows> fill)
    {
        SiblingRows rows = new();
        fill(rows);
        return rows;
    }

    public GraphicalUiElement Get(string name) =>
        Root.GetGraphicalUiElementByName(name) ?? throw new InvalidOperationException($"No element named {name}");

    public T Get<T>(string name) where T : GraphicalUiElement => (T)Get(name);

    /// <summary>The trigger: a sibling row changes size, which lays the stack and its rows out again.</summary>
    public void ChangeSibling() => Sibling.Height += 10;

    public static List<string> Snapshot(GraphicalUiElement root)
    {
        List<string> lines = new();
        Add(root, lines);
        return lines;
    }

    static void Add(GraphicalUiElement element, List<string> lines)
    {
        // A hidden element keeps whatever its last layout gave it, so only its visibility is compared.
        if (!element.Visible)
        {
            lines.Add(element.Name + ": hidden");
            return;
        }
        lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1:0.##},{2:0.##} {3:0.##}x{4:0.##}",
            element.Name, element.AbsoluteLeft, element.AbsoluteTop, element.AbsoluteWidth, element.AbsoluteHeight));
        foreach (GraphicalUiElement child in element.Children)
        {
            Add(child, lines);
        }
    }

    /// <summary>
    /// Lays out a tree, changes it, lays it out again only through a sibling row, and checks every element
    /// matches a tree built with the change in place and laid out once from scratch. Also checks the change
    /// moved something, so the comparison is not vacuous.
    /// </summary>
    public static void ShouldMatchFreshLayoutAfterSiblingChange(Action<SiblingRows> fill, Action<SiblingRows> change)
    {
        SiblingRows live = Build(fill);
        live.Root.UpdateLayout();
        List<string> before = Snapshot(live.Root);

        change(live);
        live.ChangeSibling();

        SiblingRows fresh;
        GraphicalUiElement.IsAllLayoutSuspended = true;
        try
        {
            fresh = Build(fill);
            change(fresh);
            fresh.ChangeSibling();
        }
        finally
        {
            GraphicalUiElement.IsAllLayoutSuspended = false;
        }
        fresh.Root.UpdateLayout();
        List<string> expected = Snapshot(fresh.Root);

        RemoveSiblingLines(expected).ShouldNotBe(RemoveSiblingLines(before), "the change should move or resize something besides the sibling row");
        Snapshot(live.Root).ShouldBe(expected);
    }

    static List<string> RemoveSiblingLines(List<string> lines)
    {
        List<string> result = new();
        foreach (string line in lines)
        {
            if (!line.StartsWith("Sibling:") && !line.StartsWith("Root:"))
            {
                result.Add(line);
            }
        }
        return result;
    }
}
