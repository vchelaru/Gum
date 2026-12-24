using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// A handler of an event raised by layout can add, remove, move or reparent children of the element whose children
// that layout is walking over (#9856).
public class LayoutHandlerChildChangeTests : BaseTestClass
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resume_ShouldLayOutTheOtherChildren_WhenASizeChangedHandlerRemovesTheLastChild(bool byShowing)
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100 };
        ContainerRuntime first = new() { Width = 10, Height = 10 };
        ContainerRuntime second = new() { Width = 10, Height = 10 };
        ContainerRuntime last = new() { Width = 10, Height = 10 };
        parent.Children.Add(first);
        parent.Children.Add(second);
        parent.Children.Add(last);
        first.SizeChanged += (_, _) => parent.Children.Remove(last);

        ChangeWhileDeferred(parent, byShowing, () =>
        {
            first.Width = 20;
            second.Width = 30;
        });

        parent.Children.ShouldBe(new GraphicalUiElement[] { first, second });
        second.AbsoluteWidth.ShouldBe(30);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resume_ShouldLayOutTheNextChild_WhenASizeChangedHandlerRemovesItsOwnElement(bool byShowing)
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100 };
        ContainerRuntime first = new() { Width = 10, Height = 10 };
        ContainerRuntime second = new() { Width = 10, Height = 10 };
        ContainerRuntime last = new() { Width = 10, Height = 10 };
        parent.Children.Add(first);
        parent.Children.Add(second);
        parent.Children.Add(last);
        first.SizeChanged += (_, _) => parent.Children.Remove(first);

        ChangeWhileDeferred(parent, byShowing, () =>
        {
            first.Width = 20;
            second.Width = 30;
            last.Width = 40;
        });

        second.AbsoluteWidth.ShouldBe(30);
        last.AbsoluteWidth.ShouldBe(40);
    }

    [Fact]
    public void WidthSetter_ShouldResizeTheNextChild_WhenASizeChangedHandlerRemovesItsOwnElement()
    {
        ContainerRuntime parent = new() { Width = 100, Height = 100 };
        ContainerRuntime first = new() { Width = 50, WidthUnits = DimensionUnitType.PercentageOfParent };
        ContainerRuntime second = new() { Width = 50, WidthUnits = DimensionUnitType.PercentageOfParent };
        parent.Children.Add(first);
        parent.Children.Add(second);
        first.SizeChanged += (_, _) => parent.Children.Remove(first);

        parent.Width = 200;

        second.AbsoluteWidth.ShouldBe(100);
    }

    [Fact]
    public void AppendToAStack_ShouldLayOutAnEarlierChild_WhenAHandlerOfTheAppendedOneRemovesSomethingInIt()
    {
        ContainerRuntime stack = new() { Width = 100, Height = 100, ChildrenLayout = ChildrenLayout.TopToBottomStack };
        ContainerRuntime earlier = new() { Width = 50, Height = 50, ChildrenLayout = ChildrenLayout.TopToBottomStack };
        ContainerRuntime removed = new() { Width = 10, Height = 20 };
        ContainerRuntime below = new() { Width = 10, Height = 10 };
        earlier.Children.Add(removed);
        earlier.Children.Add(below);
        stack.Children.Add(earlier);
        stack.UpdateLayout();
        ContainerRuntime appended = new() { Width = 10, Height = 10 };
        appended.PositionChanged += (_, _) => earlier.Children.Remove(removed);

        stack.Children.Add(appended);

        below.AbsoluteTop.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resume_ShouldMatchAFreshTree_WhenHandlersChangeChildren(bool byShowing)
    {
        List<string> failures = new();
        int changesByHandlers = 0;
        for (int seed = 0; seed < 1500; seed++)
        {
            RandomTree tree = new(seed);
            for (int step = 0; step < 4; step++)
            {
                try
                {
                    tree.ChangeAndResume(byShowing);
                }
                catch (Exception exception)
                {
                    failures.Add($"seed {seed} step {step}: {exception.GetType().Name} {exception.StackTrace!.Split('\n')[0]}");
                    break;
                }
                string? difference = tree.FindDifferenceFromFreshTree();
                if (difference != null)
                {
                    failures.Add($"seed {seed} step {step}: {difference}");
                    break;
                }
            }
            changesByHandlers += tree.ChangesByHandlers;
        }

        failures.ShouldBeEmpty($"{failures.Count} failed, such as\n" + string.Join("\n", failures.Take(12)));
        changesByHandlers.ShouldBeGreaterThan(1000);
    }

    private static void ChangeWhileDeferred(GraphicalUiElement root, bool byShowing, Action change)
    {
        if (byShowing)
        {
            root.Visible = false;
            change();
            root.Visible = true;
        }
        else
        {
            root.SuspendLayout(recursive: true);
            change();
            root.ResumeLayout(recursive: true);
        }
    }

    private class RandomTree
    {
        private readonly Random _random;
        private readonly ContainerRuntime _root;
        private readonly List<ContainerRuntime> _elements = new();
        private int _changesLeft;

        public int ChangesByHandlers { get; private set; }

        public RandomTree(int seed)
        {
            _random = new Random(seed);
            _root = new ContainerRuntime { Width = 400, Height = 300 };
            _elements.Add(_root);
            int count = _random.Next(3, 14);
            for (int i = 0; i < count; i++)
            {
                PickContainer().Children.Add(MakeElement());
            }
        }

        public void ChangeAndResume(bool byShowing)
        {
            ChangeWhileDeferred(_root, byShowing, () =>
            {
                _root.Width = 300 + _random.Next(200);
                for (int i = 0; i < 4; i++)
                {
                    SetSize(_elements[_random.Next(1, _elements.Count)]);
                }
                _changesLeft = _random.Next(1, 4);
            });
            _changesLeft = 0;
        }

        private ContainerRuntime PickContainer() => _elements[_random.Next(_elements.Count)];

        private void SetSize(ContainerRuntime element)
        {
            element.WidthUnits = PickUnits();
            element.Width = PickSize(element.WidthUnits);
            element.HeightUnits = PickUnits();
            element.Height = PickSize(element.HeightUnits);
        }

        private DimensionUnitType PickUnits() => _random.Next(5) switch
        {
            0 => DimensionUnitType.PercentageOfParent,
            1 => DimensionUnitType.Ratio,
            _ => DimensionUnitType.Absolute,
        };

        private float PickSize(DimensionUnitType units) =>
            units == DimensionUnitType.Ratio ? _random.Next(1, 4) : _random.Next(10, 80);

        private ContainerRuntime MakeElement()
        {
            ContainerRuntime element = new()
            {
                X = _random.Next(10),
                Y = _random.Next(10),
                ChildrenLayout = _random.Next(5) switch
                {
                    0 => ChildrenLayout.TopToBottomStack,
                    1 => ChildrenLayout.LeftToRightStack,
                    2 => ChildrenLayout.AutoGridHorizontal,
                    _ => ChildrenLayout.Regular,
                },
                WrapsChildren = _random.Next(3) == 0,
                AutoGridHorizontalCells = 2,
                AutoGridVerticalCells = 2,
            };
            SetSize(element);
            element.SizeChanged += (_, _) => ChangeChildren();
            element.PositionChanged += (_, _) => ChangeChildren();
            element.LayoutResumed += (_, _) => ChangeChildren();
            _elements.Add(element);
            return element;
        }

        private void ChangeChildren()
        {
            if (_changesLeft == 0 || _random.Next(3) == 0)
            {
                return;
            }
            _changesLeft--;
            ChangesByHandlers++;
            ContainerRuntime element = _elements[_random.Next(1, _elements.Count)];
            GraphicalUiElement? parent = element.Parent;
            switch (_random.Next(4))
            {
                case 0:
                    PickContainer().Children.Add(MakeElement());
                    break;
                case 1:
                    parent?.Children.Remove(element);
                    break;
                case 2:
                    parent?.Children.Move(parent.Children.IndexOf(element), _random.Next(parent.Children.Count));
                    break;
                default:
                    ContainerRuntime container = PickContainer();
                    if (container != element && !container.Ancestors().Contains(element))
                    {
                        element.Parent = container;
                    }
                    break;
            }
        }

        public string? FindDifferenceFromFreshTree() => FindDifference(_root, Copy(_root), "root");

        private static ContainerRuntime Copy(GraphicalUiElement source)
        {
            ContainerRuntime copy = new()
            {
                X = source.X,
                Y = source.Y,
                Width = source.Width,
                WidthUnits = source.WidthUnits,
                Height = source.Height,
                HeightUnits = source.HeightUnits,
                ChildrenLayout = source.ChildrenLayout,
                WrapsChildren = source.WrapsChildren,
                AutoGridHorizontalCells = source.AutoGridHorizontalCells,
                AutoGridVerticalCells = source.AutoGridVerticalCells,
            };
            foreach (GraphicalUiElement child in source.Children)
            {
                copy.Children.Add(Copy(child));
            }
            return copy;
        }

        private static string? FindDifference(GraphicalUiElement actual, GraphicalUiElement expected, string path)
        {
            if (Math.Abs(actual.AbsoluteLeft - expected.AbsoluteLeft) > 0.01f || Math.Abs(actual.AbsoluteTop - expected.AbsoluteTop) > 0.01f ||
                Math.Abs(actual.AbsoluteWidth - expected.AbsoluteWidth) > 0.01f || Math.Abs(actual.AbsoluteHeight - expected.AbsoluteHeight) > 0.01f)
            {
                return $"{path} is {Describe(actual)}, a fresh one is {Describe(expected)}";
            }
            for (int i = 0; i < actual.Children.Count; i++)
            {
                string? difference = FindDifference(actual.Children[i], expected.Children[i], $"{path}/{i}");
                if (difference != null)
                {
                    return difference;
                }
            }
            return null;
        }

        private static string Describe(GraphicalUiElement element) =>
            $"({element.AbsoluteLeft}, {element.AbsoluteTop}, {element.AbsoluteWidth}, {element.AbsoluteHeight})";
    }
}
