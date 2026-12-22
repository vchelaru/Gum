using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Gum.ProjectServices.CodeGeneration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Shouldly;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class LegacyFindByNameConstructionTests : GeneratedFormsConstructionHarness
{
    public LegacyFindByNameConstructionTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Fact]
    public void Constructor_LegacyMonoGameFindByNameSubmenuPopupInstance_HasScrollViewerFormsControl()
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, editProject: AddSubmenuPopupHolder);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == "SubmenuPopupHolderRuntime");

        object holder = Activator.CreateInstance(type, true, true)!;

        Type scrollViewerType = GumCommon.GetType("Gum.Forms.Controls.ScrollViewer", throwOnError: true)!;
        Get(holder, "PopupInstance.FormsControl").ShouldBeAssignableTo(scrollViewerType);
    }

    [Fact]
    public void Constructor_LegacyMonoGameFindByName_EveryFormsComponentConstructs()
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName);
        LoadProjectForFindByName();
        Type graphicalUiElementType = typeof(global::Gum.Wireframe.GraphicalUiElement);

        List<string> failures = new List<string>();
        int constructed = 0;
        foreach (Type type in generated.GetTypes().Where(item =>
            graphicalUiElementType.IsAssignableFrom(item) && !item.IsAbstract))
        {
            try
            {
                object visual = Activator.CreateInstance(type, true, true)!;
                // Components with a Forms behavior declare FormsControl and create it in AfterFullCreation.
                if (type.GetProperty("FormsControl", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly) != null
                    && Get(visual, "FormsControl") == null)
                {
                    failures.Add($"{type.Name}: no Forms control");
                }
                constructed++;
            }
            catch (TargetInvocationException exception)
            {
                Exception inner = exception.InnerException ?? exception;
                string frames = string.Join(" <- ", (inner.StackTrace ?? "").Split('\n').Take(6).Select(line => line.Trim()));
                failures.Add($"{type.Name}: {inner.GetType().Name} {inner.Message} {frames}");
            }
        }

        failures.ShouldBeEmpty(string.Join(" | ", failures));
        constructed.ShouldBeGreaterThan(10);
    }

    [Theory]
    [InlineData("ButtonCloseDerivedRuntime", "Background,Icon,FocusedIndicator,Extra")]
    [InlineData("ButtonCloseThirdLevelRuntime", "Background,Icon,FocusedIndicator,Extra,ThirdExtra")]
    [InlineData("ChainCRuntime", "AChild,BChild,CChild")]
    public void Constructor_LegacyMonoGameFindByNameDerived_BuildsOnceWithOneFormsControl(string typeName, string expectedChildren)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == typeName);

        object visual = Activator.CreateInstance(type, true, true)!;

        ChildNames(visual).ShouldBe(expectedChildren);
        object? formsControl = Get(visual, "FormsControlAsObject");
        if (typeName.StartsWith("ButtonClose"))
        {
            formsControl.ShouldNotBeNull();
            Get(formsControl, "Visual").ShouldBeSameAs(visual);
        }
        else
        {
            formsControl.ShouldBeNull();
        }
    }

    [Theory]
    [InlineData("ButtonCloseDerivedRuntime")]
    [InlineData("ButtonCloseThirdLevelRuntime")]
    public void Constructor_LegacyMonoGameFindByNameDerived_NoFormsControlWhenNotRequested(string typeName)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == typeName);

        object visual = Activator.CreateInstance(type, true, false)!;

        Get(visual, "FormsControlAsObject").ShouldBeNull();
        ChildNames(visual).ShouldNotBeEmpty();
    }

    // #6597. A derived element saved without one of its base's instances as DefinedByBase is repaired on
    // load (GumProjectSave.Initialize), so the generated FindByName ctor (base built with fullInstantiation:
    // false, #6577) and the plain runtime ToGraphicalUiElement both build the base's instance.
    [Fact]
    public void Constructor_LegacyMonoGameFindByNameDerived_BaseInstanceMissingFromDerivedList_IsBuilt()
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, editProject: AddDerivedMissingBaseInstance);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == "MissDerivedRuntime");

        object visual = Activator.CreateInstance(type, true, true)!;

        ChildNames(visual).ShouldBe("A,B,C");
        Get(visual, "A").ShouldNotBeNull();
        Get(visual, "B").ShouldBeSameAs(Call(visual, "GetGraphicalUiElementByName", "B"));
        Get(visual, "B").ShouldNotBeNull();
    }

    [Fact]
    public void Constructor_LegacyMonoGameFindByNameDerived_EveryLevelMissingItsBaseInstances_BuildsAllOfThem()
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, editProject: AddChainMissingBaseInstances);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == "MissChainKRuntime");

        object visual = Activator.CreateInstance(type, true, true)!;

        ChildNames(visual).ShouldBe("G,P,K");
        Get(visual, "G").ShouldNotBeNull();
        Get(visual, "P").ShouldNotBeNull();
        Get(visual, "K").ShouldNotBeNull();
    }

    [Fact]
    public void ToGraphicalUiElement_DerivedComponent_BaseInstanceMissingFromDerivedList_IsBuilt()
    {
        GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, editProject: AddDerivedMissingBaseInstance);
        LoadProjectForFindByName();

        RuntimeChildNames("Elements/MissDerived").ShouldBe("A,B,C");
    }

    // The base screen is hand written so the generated derived screen compiles (#6656).
    [Fact]
    public void ToGraphicalUiElement_DerivedScreen_BaseInstanceMissingFromDerivedList_IsBuilt()
    {
        GenerateAndCompile(
            OutputLibrary.MonoGame,
            ObjectInstantiationType.FindByName,
            editProject: project =>
            {
                ScreenSave baseScreen = AddScreen(project, "MissScreenBase", baseType: null, ("A", "Container"));
                baseScreen.Instances.Add(new InstanceSave { Name = "B", BaseType = "Container", ParentContainer = baseScreen });
                ScreenSave derived = AddScreen(project, "MissScreenDerived", baseScreen.Name, ("C", "Container"));
                derived.Instances.RemoveAll(item => item.DefinedByBase);
            },
            editSettings: settings => settings.BaseTypesNotCodeGenerated = "MissScreenBase",
            afterCodegen: () =>
            {
                foreach (string path in Directory.GetFiles(TempDirectory, "MissScreenBaseRuntime*.cs", SearchOption.AllDirectories))
                {
                    File.Delete(path);
                }
                File.WriteAllText(Path.Combine(TempDirectory, "MissScreenBase.cs"),
                    "namespace MyGame.Screens; public class MissScreenBase : global::Gum.Wireframe.GraphicalUiElement { }");
            });
        LoadProjectForFindByName();

        RuntimeChildNames("MissScreenDerived").ShouldBe("A,B,C");
    }

    [Fact]
    public void Constructor_LegacyMonoGameFindByNameDerived_RepairedInstanceWithBaseParent_StaysUnderItsParent()
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, editProject: AddDerivedMissingNestedBaseInstances);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == "NestDerivedRuntime");

        object visual = Activator.CreateInstance(type, true, true)!;

        ChildNames(visual).ShouldBe("A,C");
        ChildNames(Get(visual, "A")!).ShouldBe("B");
        Get(visual, "B.Parent").ShouldBeSameAs(Get(visual, "A"));
    }

    [Fact]
    public void ToGraphicalUiElement_DerivedComponent_RepairedInstanceWithBaseParent_StaysUnderItsParent()
    {
        GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, editProject: AddDerivedMissingNestedBaseInstances);
        LoadProjectForFindByName();

        RuntimeChildNames("Elements/NestDerived").ShouldBe("A,C");
        RuntimeChildNames("Elements/NestDerived", "A").ShouldBe("B");
    }

    // The base is hand written (listed in BaseTypesNotCodeGenerated), so it never builds its element:
    // the derived ctor makes no base(fullInstantiation: false) call and builds every level itself.
    [Fact]
    public void Constructor_LegacyMonoGameFindByNameDerived_BaseTypeNotCodeGenerated_BuildsEachChildOnce()
    {
        Assembly generated = GenerateAndCompile(
            OutputLibrary.MonoGame,
            ObjectInstantiationType.FindByName,
            editProject: project =>
            {
                ComponentSave baseComponent = AddComponent(project, "Elements/HandBase", "Container", ("A", "Container"));
                AddComponent(project, "Elements/HandDerived", baseComponent.Name, ("C", "Container"));
            },
            editSettings: settings => settings.BaseTypesNotCodeGenerated = "Elements/HandBase",
            afterCodegen: () =>
            {
                foreach (string path in Directory.GetFiles(TempDirectory, "HandBaseRuntime*.cs", SearchOption.AllDirectories))
                {
                    File.Delete(path);
                }
                File.WriteAllText(Path.Combine(TempDirectory, "HandBaseRuntime.cs"),
                    "namespace MyGame.Components.Elements; public class HandBaseRuntime : global::Gum.GueDeriving.ContainerRuntime { }");
            });
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == "HandDerivedRuntime");

        object visual = Activator.CreateInstance(type, true, true)!;

        ChildNames(visual).ShouldBe("A,C");
        File.ReadAllText(Directory.GetFiles(TempDirectory, "HandDerivedRuntime.Generated.cs", SearchOption.AllDirectories).Single())
            .ShouldNotContain("base(fullInstantiation");
    }

    // A screen derives from a screen through its BaseType. The derived class inherits the BaseType name
    // verbatim, so the base is a hand-written class listed in BaseTypesNotCodeGenerated (#6656 covers a
    // generated base screen).
    [Fact]
    public void Constructor_LegacyMonoGameFindByNameDerived_ScreenWithHandWrittenBase_BuildsEachChildOnce()
    {
        Assembly generated = GenerateAndCompile(
            OutputLibrary.MonoGame,
            ObjectInstantiationType.FindByName,
            editProject: project =>
            {
                ScreenSave baseScreen = AddScreen(project, "ScreenBase", baseType: null, ("A", "Container"));
                AddScreen(project, "ScreenDerived", baseScreen.Name, ("C", "Container"));
            },
            editSettings: settings => settings.BaseTypesNotCodeGenerated = "ScreenBase",
            afterCodegen: () =>
            {
                foreach (string path in Directory.GetFiles(TempDirectory, "ScreenBaseRuntime*.cs", SearchOption.AllDirectories))
                {
                    File.Delete(path);
                }
                File.WriteAllText(Path.Combine(TempDirectory, "ScreenBase.cs"),
                    "namespace MyGame.Screens; public class ScreenBase : global::Gum.Wireframe.GraphicalUiElement { }");
            });
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == "ScreenDerivedRuntime");

        object visual = Activator.CreateInstance(type, true, true)!;

        ChildNames(visual).ShouldBe("A,C");
    }

    // Raylib and Silk emit the same derived ctor as MonoGame, so a derived runtime builds its tree once.
    [Theory]
    [InlineData(OutputLibrary.MonoGame)]
    [InlineData(OutputLibrary.Raylib)]
    [InlineData(OutputLibrary.Silk)]
    public void Generate_LegacyFindByNameDerived_PassesFullInstantiationFalseToBase(OutputLibrary outputLibrary)
    {
        Generate(TempDirectory, outputLibrary, ObjectInstantiationType.FindByName, editProject: null);

        string derived = File.ReadAllText(Directory.GetFiles(TempDirectory, "ButtonCloseDerivedRuntime.Generated.cs", SearchOption.AllDirectories).Single());
        derived.ShouldContain("public ButtonCloseDerivedRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true) : base(fullInstantiation: false, tryCreateFormsObject: tryCreateFormsObject)");
        string root = File.ReadAllText(Directory.GetFiles(TempDirectory, "ButtonCloseRuntime.Generated.cs", SearchOption.AllDirectories).Single());
        root.ShouldNotContain("base(fullInstantiation");
    }

    // #6656: a derived screen inherits the generated class of its base screen, not the raw BaseType.
    [Fact]
    public void Compile_LegacyMonoGameFindByName_DerivedScreenOverGeneratedScreen()
    {
        GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, editProject: AddDerivedScreens);
    }

    // #9519: a derived screen fills its parent when it is loaded from file with a generated class.
    [Theory]
    [InlineData(OutputLibrary.MonoGame)]
    [InlineData(OutputLibrary.GumForms)]
    public void ToGraphicalUiElement_GeneratedDerivedScreen_FillsCanvas(OutputLibrary outputLibrary)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, ObjectInstantiationType.FindByName, editProject: AddDerivedScreens);
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
        LoadProjectForFindByName();

        float previousWidth = global::Gum.Wireframe.GraphicalUiElement.CanvasWidth;
        float previousHeight = global::Gum.Wireframe.GraphicalUiElement.CanvasHeight;
        try
        {
            global::Gum.Wireframe.GraphicalUiElement.CanvasWidth = 800;
            global::Gum.Wireframe.GraphicalUiElement.CanvasHeight = 600;

            global::Gum.Wireframe.GraphicalUiElement visual = BuildByReference("Screens/DerivedScreenDerived");

            object screen = outputLibrary == OutputLibrary.GumForms ? Get(visual, "FormsControlAsObject")! : visual;
            screen.GetType().Assembly.ShouldBe(generated);
            visual.AbsoluteWidth.ShouldBe(800);
            visual.AbsoluteHeight.ShouldBe(600);
        }
        finally
        {
            global::Gum.Wireframe.GraphicalUiElement.CanvasWidth = previousWidth;
            global::Gum.Wireframe.GraphicalUiElement.CanvasHeight = previousHeight;
        }
    }

    // A generated runtime registers itself as the default visual of its Forms type, so `new Button()`
    // builds that runtime with tryCreateFormsObject: false and then becomes the Forms control of it.
    [Fact]
    public void FormsControlConstructor_LegacyMonoGameFindByName_UsesGeneratedVisualWithoutSecondControl()
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, freshAssembly: true);
        LoadProjectForFindByName();
        Type frameworkElementType = GumCommon.GetType("Gum.Forms.Controls.FrameworkElement", throwOnError: true)!;
        IDictionary templates = (IDictionary)frameworkElementType.GetProperty("DefaultFormsTemplates")!.GetValue(null)!;
        Dictionary<object, object?> previousTemplates = templates.Keys.Cast<object>().ToDictionary(key => key, key => templates[key]);
        try
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
            Type buttonType = GumCommon.GetType("Gum.Forms.Controls.Button", throwOnError: true)!;
            Type listBoxItemType = GumCommon.GetType("Gum.Forms.Controls.ListBoxItem", throwOnError: true)!;

            List<string> failures = new List<string>();
            foreach (Type formsType in new[] { buttonType, listBoxItemType })
            {
                try
                {
                    object control = Activator.CreateInstance(formsType)!;
                    object visual = Get(control, "Visual")!;
                    visual.GetType().Assembly.ShouldBeSameAs(generated, formsType.Name);
                    Get(visual, "FormsControlAsObject").ShouldBeSameAs(control, formsType.Name);
                }
                catch (TargetInvocationException exception)
                {
                    failures.Add($"{formsType.Name}: {exception.InnerException?.Message}");
                }
            }
            failures.ShouldBeEmpty(string.Join(" | ", failures));
        }
        finally
        {
            templates.Clear();
            foreach (KeyValuePair<object, object?> pair in previousTemplates)
            {
                templates[pair.Key] = pair.Value;
            }
        }
    }

    // #6597: a derived component saved without one of its base's instances as DefinedByBase.
    private static void AddDerivedMissingBaseInstance(GumProjectSave project)
    {
        ComponentSave baseComponent = AddComponent(project, "Elements/MissBase", "Container", ("A", "Container"));
        baseComponent.Instances.Add(new InstanceSave { Name = "B", BaseType = "Container", ParentContainer = baseComponent });
        ComponentSave derived = AddComponent(project, "Elements/MissDerived", "Elements/MissBase", ("C", "Container"));
        derived.Instances.RemoveAll(item => item.Name == "B");
    }

    // Three levels where every derived level is saved without the instances it inherits.
    private static void AddChainMissingBaseInstances(GumProjectSave project)
    {
        AddComponent(project, "Elements/MissChainG", "Container", ("G", "Container"));
        ComponentSave parent = AddComponent(project, "Elements/MissChainP", "Elements/MissChainG", ("P", "Container"));
        parent.Instances.RemoveAll(item => item.DefinedByBase);
        ComponentSave child = AddComponent(project, "Elements/MissChainK", "Elements/MissChainP", ("K", "Container"));
        child.Instances.RemoveAll(item => item.DefinedByBase);
    }

    // The base nests B under A with a base-defined Parent; the derived element lacks both.
    private static void AddDerivedMissingNestedBaseInstances(GumProjectSave project)
    {
        ComponentSave baseComponent = AddComponent(project, "Elements/NestBase", "Container", ("A", "Container"));
        baseComponent.Instances.Add(new InstanceSave { Name = "B", BaseType = "Container", ParentContainer = baseComponent });
        baseComponent.DefaultState!.Variables.Add(new VariableSave { Name = "B.Parent", Type = "string", Value = "A", SetsValue = true });
        ComponentSave derived = AddComponent(project, "Elements/NestDerived", "Elements/NestBase", ("C", "Container"));
        derived.Instances.RemoveAll(item => item.DefinedByBase);
    }

    private static string RuntimeChildNames(string elementName, string? childPath = null)
    {
        ElementSave element = Gum.Managers.ObjectFinder.Self.GetElementSave(elementName)!;
        object systemManagers = MonoGameGum.GetType("RenderingLibrary.SystemManagers", throwOnError: true)!
            .GetProperty("Default")!.GetValue(null)!;

        global::Gum.Wireframe.GraphicalUiElement visual = global::GumRuntime.ElementSaveExtensions.ToGraphicalUiElement(
            element, (global::RenderingLibrary.ISystemManagers)systemManagers, addToManagers: false);
        if (childPath != null)
        {
            visual = visual.GetGraphicalUiElementByName(childPath)!;
        }

        return string.Join(",", visual.Children.Cast<global::Gum.Wireframe.GraphicalUiElement>().Select(child => child.Name));
    }

    private static void AddDerivedScreens(GumProjectSave project)
    {
        foreach ((string name, string? baseType, string instanceName) in new[]
        {
            ("Screens/DerivedScreenBase", (string?)null, "BaseChild"),
            ("Screens/DerivedScreenDerived", "Screens/DerivedScreenBase", "DerivedChild"),
        })
        {
            ScreenSave screen = new ScreenSave { Name = name, BaseType = baseType };
            screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
            if (baseType != null)
            {
                screen.Instances.Add(new InstanceSave { Name = "BaseChild", BaseType = "Container", DefinedByBase = true, ParentContainer = screen });
            }
            screen.Instances.Add(new InstanceSave { Name = instanceName, BaseType = "Container", ParentContainer = screen });
            project.Screens.Add(screen);
            project.ScreenReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Screen });
        }
    }
}
