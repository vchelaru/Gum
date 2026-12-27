using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Gum.Cli.Tests;

/// <summary>
/// A component that exposes a property of a Forms control inside it (a ScrollBar's Orientation) gets a property for it in
/// generated code, and what an element sets through that name reaches the control. Covers every property the stock
/// behaviors declare.
/// </summary>
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedExposedFormsPropertyTests : GeneratedFormsConstructionHarness
{
    private const string ScreenName = "ExposedProperties";

    // The control and property, with the value the screen sets through the exposed name.
    private readonly List<(string Control, string Property, object Value)> _set = new List<(string, string, object)>();

    public GeneratedExposedFormsPropertyTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Theory]
    [InlineData(ObjectInstantiationType.FullyInCode)]
    [InlineData(ObjectInstantiationType.FindByName)]
    public void ValuesSetThroughExposedNames_ReachTheControl(ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, instantiationType, editProject: AddElements);
        GraphicalUiElement screen;
        if (instantiationType == ObjectInstantiationType.FullyInCode)
        {
            screen = RootVisual(Construct(generated, ScreenName));
        }
        else
        {
            RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
            LoadProjectForFindByName();
            screen = BuildByReference(ScreenName);
        }

        List<string> differences = new List<string>();
        foreach ((string control, string property, object value) in _set)
        {
            GraphicalUiElement wrapper = Child(screen, control + "Instance");
            Check($"{control}.{property}", Get(Child(wrapper, "Inner"), "FormsControlAsObject." + property), value);
            Check($"{control}.{property} read from the component", Get(wrapper, "FormsControlAsObject.Inner" + property), value);
        }
        Check("two levels", InnerOf(Child(Child(screen, "OuterInstance"), "Middle"), "Orientation"), 1);
        Check("derived component", InnerOf(Child(screen, "DerivedInstance"), "Orientation"), 1);
        Check("name the component's own control has", InnerOf(Child(screen, "SameNameInstance"), "IsEnabled"), false);
        Check("the component's own control", Get(Child(screen, "SameNameInstance"), "FormsControlAsObject.IsEnabled"), true);
        Check("own height beside Orientation", Child(Child(screen, "SizedInstance"), "Inner").Height, 40f);
        SetGeneratedState(Get(screen, "FormsControlAsObject")!, "Mode", "Wide").ShouldBeNull();
        Check("category state", InnerOf(Child(screen, "StateInstance"), "Maximum"), 70d);
        differences.ShouldBeEmpty(string.Join("\n", differences));

        void Check(string label, object? actual, object expected)
        {
            object? comparable = actual is Enum ? Convert.ToInt32(actual) : actual;
            if (!Equals(comparable, expected))
            {
                differences.Add($"{label}: expected {expected} but was {actual ?? "null"}");
            }
        }
    }

    // Loading a project doesn't set a template through an exposed name, so there is no By Name case.
    [Fact]
    public void FullyInCode_TemplateSetThroughAnExposedName_BuildsThatComponent()
    {
        Assembly generated = GenerateAndCompile(editProject: project =>
        {
            AddComponent(project, "FancyItem", "Controls/ListBoxItem", ("Extra", "Container"));
            AddWrapper(project, "Holder", "Controls/ListBox", new[] { ("FrameworkElementTemplate", (string?)"Component") });
            ScreenSave screen = AddInstance(project, null, "HolderInstance", "Holder");
            SetValue(screen, "HolderInstance.InnerFrameworkElementTemplate", "Component", "FancyItem");
        });

        object template = InnerOf(Child(RootVisual(Construct(generated, ScreenName)), "HolderInstance"), "FrameworkElementTemplate").ShouldNotBeNull();

        object item = template.GetType().GetMethod("CreateContent", Type.EmptyTypes)!.Invoke(template, null)!;
        item.GetType().ShouldBe(TypeNamed(generated, "FancyItem"));
    }

    [Fact]
    public void DerivedComponentThatExposesTheSamePropertyAgain_DoesNotDeclareItAgain()
    {
        Assembly generated = GenerateAndCompile(editProject: project =>
        {
            AddWrapper(project, "WrapScrollBar", "Controls/ScrollBar", new[] { ("Orientation", (string?)"Orientation") });
            ComponentSave derived = AddComponent(project, "DerivedWrap", "WrapScrollBar", ("Extra", "Container"));
            Expose(derived, "Inner.Orientation", "Orientation", "InnerOrientation");
        });

        const BindingFlags declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        TypeNamed(generated, "WrapScrollBar").GetProperty("InnerOrientation", declared).ShouldNotBeNull();
        TypeNamed(generated, "DerivedWrap").GetProperty("InnerOrientation", declared).ShouldBeNull();
    }

    // The generated code is compiled without DEBUG, as a release build is.
    [Theory]
    [InlineData(ObjectInstantiationType.FullyInCode)]
    [InlineData(ObjectInstantiationType.FindByName)]
    public void ExposedPropertyOfADebugOnlyControl_CompilesInRelease(ObjectInstantiationType instantiationType)
    {
        GenerateAndCompile(OutputLibrary.GumForms, instantiationType, editProject: project =>
        {
            ComponentSave debugBar = AddComponent(project, "DebugBar", "Controls/ScrollBar", ("Extra", "Container"));
            new CodeOutputElementSettingsManager(new FixedProjectDirectoryProvider(TempDirectory + Path.DirectorySeparatorChar))
                .WriteSettingsForElement(debugBar, new CodeOutputElementSettings { DebugOnly = true });
            AddWrapper(project, "Holder", "DebugBar", new[] { ("Orientation", (string?)"Orientation"), ("Maximum", "double") });
            ComponentSave outer = AddComponent(project, "Outer", "Container", ("Middle", "Holder"));
            Expose(outer, "Middle.InnerOrientation", "Orientation", "MiddleOrientation");
            ScreenSave screen = AddInstance(project, null, "HolderInstance", "Holder");
            AddInstance(project, screen, "OuterInstance", "Outer");
            SetValue(screen, "HolderInstance.InnerOrientation", "Orientation", 1);
            SetValue(screen, "OuterInstance.MiddleOrientation", "Orientation", 1);
            AddCategory(screen, "Mode", ("Wide", new[] { ("HolderInstance.InnerMaximum", "double", (object)70d) }));
        });

        ReadGenerated("Outer").ShouldContain("Orientation MiddleOrientation");
        if (instantiationType == ObjectInstantiationType.FullyInCode)
        {
            ReadGenerated(ScreenName).ShouldContain("OuterInstance.MiddleOrientation = ");
            ReadGenerated(ScreenName).ShouldContain("HolderInstance.InnerMaximum = 70d;");
        }

        string ReadGenerated(string name) =>
            File.ReadAllText(Directory.GetFiles(_generatedDirectory, name + ".Generated.cs", SearchOption.AllDirectories).Single());
    }

    private static object? InnerOf(GraphicalUiElement wrapper, string property) =>
        Get(Child(wrapper, "Inner"), "FormsControlAsObject." + property);

    private void AddElements(GumProjectSave project)
    {
        _set.Clear();
        ScreenSave? screen = null;
        HashSet<string> seenBehaviors = new HashSet<string>();
        foreach (ComponentSave control in project.Components.Where(item => item.Name.StartsWith("Controls/")).ToList())
        {
            List<BehaviorSave> behaviors = control.Behaviors
                .Select(reference => project.Behaviors.FirstOrDefault(item => item.Name == reference.BehaviorName))
                .OfType<BehaviorSave>().ToList();
            List<VariableSave> properties = behaviors.SelectMany(item => item.FormsProperties).DistinctBy(item => item.Name).ToList();
            if (properties.Count == 0 || !seenBehaviors.Add(string.Join(",", behaviors.Select(item => item.Name))))
            {
                continue;
            }

            string shortName = control.Name.Substring("Controls/".Length);
            ComponentSave wrapper = AddWrapper(project, "Wrap" + shortName, control.Name, properties.Select(item => (item.Name, item.Type)));
            screen = AddInstance(project, screen, shortName + "Instance", wrapper.Name);
            foreach (VariableSave property in properties)
            {
                if (GetValue(property) is { } value)
                {
                    SetValue(screen, $"{shortName}Instance.Inner{property.Name}", property.Type!, value);
                    _set.Add((shortName, property.Name, value));
                }
            }
        }
        _set.Count.ShouldBeGreaterThan(80);

        ComponentSave outer = AddComponent(project, "Outer", "Container", ("Middle", "WrapScrollBar"));
        Expose(outer, "Middle.InnerOrientation", "Orientation", "MiddleOrientation");
        SetValue(AddInstance(project, screen, "OuterInstance", "Outer"), "OuterInstance.MiddleOrientation", "Orientation", 1);

        ComponentSave derived = AddComponent(project, "DerivedWrap", "WrapScrollBar", ("Extra", "Container"));
        SetValue(derived, "InnerOrientation", "Orientation", 1);
        AddInstance(project, screen, "DerivedInstance", "DerivedWrap");

        ComponentSave sameName = AddComponent(project, "SameName", "Container", ("Inner", "Controls/ScrollBar"));
        Expose(sameName, "Inner.IsEnabled", "bool", "IsEnabled");
        SetValue(AddInstance(project, screen, "SameNameInstance", "SameName"), "SameNameInstance.IsEnabled", "bool", false);

        ComponentSave sized = AddWrapper(project, "Sized", "Controls/ScrollBar", new[] { ("Orientation", (string?)"Orientation"), ("Height", "float") });
        AddInstance(project, screen, "SizedInstance", sized.Name);
        SetValue(screen!, "SizedInstance.InnerHeight", "float", 40f);
        SetValue(screen!, "SizedInstance.InnerOrientation", "Orientation", 1);

        AddInstance(project, screen, "StateInstance", "WrapScrollBar");
        AddCategory(screen!, "Mode", ("Wide", new[] { ("StateInstance.InnerMaximum", "double", (object)70d) }));
    }

    private static ScreenSave AddInstance(GumProjectSave project, ScreenSave? screen, string name, string baseType)
    {
        if (screen == null)
        {
            return AddScreen(project, ScreenName, baseType: null, (name, baseType));
        }
        screen.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = screen });
        return screen;
    }

    private static ComponentSave AddWrapper(GumProjectSave project, string name, string controlName, IEnumerable<(string Name, string? Type)> properties)
    {
        ComponentSave wrapper = AddComponent(project, name, "Container", ("Inner", controlName));
        foreach ((string property, string? type) in properties)
        {
            Expose(wrapper, "Inner." + property, type, "Inner" + property);
        }
        return wrapper;
    }

    private static void Expose(ComponentSave component, string variable, string? type, string name) =>
        component.DefaultState!.Variables.Add(new VariableSave { Name = variable, Type = type, ExposedAsName = name });

    // A value that is not the control's default. Null for a property that can't keep one here: a TabControl without tabs has
    // no index, and loading a project doesn't set a template through an exposed name.
    private static object? GetValue(VariableSave property)
    {
        if (property.Name == "SelectedIndex" || property.Type == "Component")
        {
            return null;
        }
        return property.Type!.TrimEnd('?') switch
        {
            "bool" => property.Value is not true,
            "string" => "abc",
            "int" => 3,
            "float" => 7f,
            "double" => property.Name switch { "Minimum" => 3d, "Maximum" => 50d, "Value" => 20d, _ => 7d },
            _ => 1,
        };
    }
}
