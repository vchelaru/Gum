using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

// #8707: a component whose root standard has no InteractiveGue runtime (Sprite, the shapes) can still carry a Forms
// behavior (#5939). FullyInCode builds it the way by-name does: an InteractiveGue holding the standard's renderable.
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FormsRootStandardTests : GeneratedFormsConstructionHarness
{
    public FormsRootStandardTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // A Sprite component with a Forms behavior is a valid Gum Forms control (#5939); FullyInCode should build it
    // like a by-name build does.
    [Fact]
    public void FullyInCode_SpriteRootWithFormsBehavior_CompilesAndMatchesByName()
    {
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, project =>
        {
            ComponentSave spriteButton = AddComponent(project, "Gaps/SpriteButton", "Sprite", ("Extra", "Container"));
            spriteButton.Behaviors.Add(new Gum.DataTypes.Behaviors.ElementBehaviorReference { BehaviorName = Gum.DataTypes.Behaviors.StandardFormsBehaviorNames.ButtonBehaviorName });
            SetValue(spriteButton, "Width", "float", 50f);
        }, element => element.Name == "Gaps/SpriteButton");

        differences.ShouldBeEmpty($"{differences.Count} differences:\n" + string.Join("\n", differences.Take(100)));
    }

    // Every standard a Forms control can sit on, as the root one and two levels down and as an instance in another
    // component, at the default state and after a category state setting a standard-specific value.
    [Fact]
    public void FullyInCode_FormsBehaviorOnEveryRootStandard_MatchesByNameAndReachesRenderable()
    {
        (string Standard, (string Name, string Type, object Default, object InState)[] Values)[] roots =
        {
            ("Sprite", new (string, string, object, object)[]
            {
                ("Red", "int", 40, 10),
                ("Blend", "Blend", Gum.RenderingLibrary.Blend.Normal, Gum.RenderingLibrary.Blend.Additive),
                ("Animate", "bool", false, true),
            }),
            ("NineSlice", new (string, string, object, object)[] { ("BorderScale", "float", 1.5f, 2f) }),
            ("Circle", new (string, string, object, object)[] { ("StrokeRed", "int", 40, 10) }),
            ("Rectangle", new (string, string, object, object)[] { ("StrokeRed", "int", 40, 10) }),
            ("Polygon", new (string, string, object, object)[] { ("Red", "int", 40, 10) }),
            ("ColoredRectangle", new (string, string, object, object)[] { ("Red", "int", 40, 10) }),
            ("ColoredCircle", new (string, string, object, object)[] { ("Red", "int", 40, 10) }),
            ("RoundedRectangle", new (string, string, object, object)[] { ("Red", "int", 40, 10) }),
        };
        List<string> present = new List<string>();
        List<string> differences = new List<string>();
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, editProject: project =>
            {
                ComponentSave holder = AddComponent(project, "Roots/Holder", "Container", ("Spacer", "Container"));
                foreach ((string standard, (string Name, string Type, object Default, object InState)[] values) in roots
                    .Where(root => project.StandardElements.Any(item => item.Name == root.Standard)))
                {
                    present.Add(standard);
                    ComponentSave level1 = AddComponent(project, "Roots/" + standard + "Level1", standard, ("Extra1", "Container"));
                    level1.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
                    ComponentSave level2 = AddComponent(project, "Roots/" + standard + "Level2", level1.Name, ("Extra2", "Container"));
                    foreach (ComponentSave level in new[] { level1, level2 })
                    {
                        foreach ((string name, string type, object value, _) in values)
                        {
                            SetValue(level, name, type, value);
                        }
                        AddCategory(level, "Look", ("Changed", values.Select(item => (item.Name, item.Type, item.InState)).ToArray()));
                    }
                    holder.Instances.Add(new InstanceSave { Name = standard + "One", BaseType = level1.Name, ParentContainer = holder });
                    holder.Instances.Add(new InstanceSave { Name = standard + "Two", BaseType = level2.Name, ParentContainer = holder });
                }
            });
            LoadProjectForFindByName();

            // A game running this generated code builds the component by name through its registered template, which
            // must leave the standard's renderable for SetGraphicalUiElement to create.
            foreach (string standard in present)
            {
                foreach (string level in new[] { "Level1", "Level2" })
                {
                    string elementName = "Roots/" + standard + level;
                    string? fromTemplate = BuildByReference(elementName).RenderableComponent?.GetType().Name;
                    string? fromStandard = global::GumRuntime.ElementSaveExtensions.CustomCreateGraphicalComponentFunc!(standard, null!)?.GetType().Name;
                    if (fromTemplate != fromStandard)
                    {
                        differences.Add($"{elementName} through its generated template: renderable {fromTemplate}, expected {fromStandard}");
                    }
                }
            }

            foreach (ElementSave element in ObjectFinder.Self.GumProjectSave!.Components.Where(item => item.Name.StartsWith("Roots/")))
            {
                differences.AddRange(CompareElementWithByName(generated, OutputLibrary.GumForms, element));
                foreach (StateSave state in element.Categories.SelectMany(category => category.States))
                {
                    differences.AddRange(CompareElementWithByName(generated, OutputLibrary.GumForms, element, ("Look", state.Name)));
                }
            }

            // Parity drops a value only one side has, so the renderables themselves are compared here, after the state.
            foreach ((string standard, (string Name, string Type, object Default, object InState)[] values) in roots.Where(root => present.Contains(root.Standard)))
            {
                foreach (string level in new[] { "Level1", "Level2" })
                {
                    string elementName = "Roots/" + standard + level;
                    Type type = generated.GetTypes().Single(item => item.Name == standard + level && !item.IsNested);
                    object generatedObject = Activator.CreateInstance(type)!;
                    GraphicalUiElement fullyInCode = RootVisual(generatedObject);
                    (fullyInCode is InteractiveGue).ShouldBeTrue(elementName);
                    GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, elementName);
                    SetGeneratedState(generatedObject, "Look", "Changed").ShouldBeNull();
                    byName.ApplyState("Look", "Changed");
                    Dictionary<string, string> generatedValues = RenderableValues(fullyInCode.RenderableComponent);
                    Dictionary<string, string> byNameValues = RenderableValues(byName.RenderableComponent);
                    if (string.Join(";", generatedValues) != string.Join(";", byNameValues))
                    {
                        differences.Add($"{elementName}[Look.Changed] renderable: by-name={string.Join(";", byNameValues)} generated={string.Join(";", generatedValues)}");
                    }
                    if (standard == "Sprite")
                    {
                        generatedValues.GetValueOrDefault("Animate").ShouldBe("True", elementName);
                        generatedValues.GetValueOrDefault("BlendState").ShouldBe(
                            RenderableValues(BuildBlendReference(Gum.RenderingLibrary.Blend.Additive)).GetValueOrDefault("BlendState"), elementName);
                    }
                    else if (standard == "NineSlice")
                    {
                        generatedValues.GetValueOrDefault("BorderScale").ShouldBe("2", elementName);
                    }
                }
            }
        });

        present.ShouldContain("Sprite");
        differences.ShouldBeEmpty($"{string.Join(",", present)}: {differences.Count} differences:\n" + string.Join("\n", differences.Take(100)));
    }

    // The renderable's type and its readable values, BlendState included (a class, which SnapshotValues skips).
    private static Dictionary<string, string> RenderableValues(object? renderable)
    {
        Dictionary<string, string> values = new Dictionary<string, string> { ["Type"] = renderable?.GetType().Name ?? "null" };
        if (renderable == null)
        {
            return values;
        }
        foreach (PropertyInfo property in renderable.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(item => item.CanRead && item.GetIndexParameters().Length == 0 &&
                (item.PropertyType.IsValueType || item.PropertyType == typeof(string) || item.Name == "BlendState")))
        {
            object? value = property.GetValue(renderable);
            values[property.Name] = value is null ? "null" : property.Name == "BlendState" ? DescribeBlendState(value) : value.ToString()!;
        }
        return values;
    }

    private static string DescribeBlendState(object blendState) => string.Join(",", blendState.GetType()
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(item => item.PropertyType.IsValueType && item.GetIndexParameters().Length == 0)
        .Select(item => item.Name + "=" + item.GetValue(blendState)));

    // A standalone Sprite renderable given a Blend the way the runtime gives one, for the expected BlendState.
    private static object? BuildBlendReference(Gum.RenderingLibrary.Blend blend)
    {
        GraphicalUiElement reference = new InteractiveGue(global::GumRuntime.ElementSaveExtensions.CustomCreateGraphicalComponentFunc!("Sprite", null!));
        reference.SetProperty("Blend", blend);
        return reference.RenderableComponent;
    }
}
