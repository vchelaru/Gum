using Gum.Bundle;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.StateAnimation.Runtime;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

// A generated class has its element's animations, on its visual and in its generated animation properties,
// whichever way the code was generated and whether the element is built alone, as an instance or as a derived
// element (#9386).
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedElementAnimationTests : GeneratedFormsConstructionHarness
{
    const string ShareKey = "animations";

    public GeneratedElementAnimationTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    public static IEnumerable<object[]> Outputs() => new[]
    {
        new object[] { OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode },
        new object[] { OutputLibrary.GumForms, ObjectInstantiationType.FindByName },
    };

    public static IEnumerable<object[]> OwnAnimationCases() =>
        from output in Outputs()
        from element in new[] { "Elements/AnimatedBox", "Controls/AnimatedButton", "Screens/AnimatedScreen", "Elements/AnimatedBoxDerivedOwn" }
        select new object[] { output[0], output[1], element };

    [Theory]
    [MemberData(nameof(OwnAnimationCases))]
    public void Constructor_ElementWithAnimationFile_VisualHasTheAnimation(OutputLibrary library, ObjectInstantiationType instantiation, string elementName)
    {
        object built = Build(library, instantiation, elementName);

        RootVisual(built).GetAnimation(AnimationNameFor(elementName)).ShouldNotBeNull();
    }

    [Theory]
    [MemberData(nameof(OwnAnimationCases))]
    public void Constructor_ElementWithAnimationFile_GeneratedAnimationPropertyIsSet(OutputLibrary library, ObjectInstantiationType instantiation, string elementName)
    {
        object built = Build(library, instantiation, elementName);

        Get(built, AnimationNameFor(elementName)).ShouldNotBeNull();
    }

    [Theory]
    [MemberData(nameof(OwnAnimationCases))]
    public void PlayAnimation_GeneratedElement_AppliesTheKeyframeState(OutputLibrary library, ObjectInstantiationType instantiation, string elementName)
    {
        object built = Build(library, instantiation, elementName);
        GraphicalUiElement visual = RootVisual(built);

        visual.PlayAnimation(AnimationNameFor(elementName));
        visual.AnimationController.Update(0.5, visual);

        visual.Width.ShouldBe(WidthFor(elementName));
    }

    [Theory]
    [MemberData(nameof(Outputs))]
    public void Constructor_InstanceOfAnimatedComponent_InstanceVisualHasTheAnimation(OutputLibrary library, ObjectInstantiationType instantiation)
    {
        object holder = Build(library, instantiation, "Elements/AnimatedHolder");

        GraphicalUiElement box = RootVisual(holder).GetGraphicalUiElementByName("Box")!;
        box.GetAnimation("Grow").ShouldNotBeNull();
        Get(Get(holder, "Box"), "Grow").ShouldNotBeNull();
    }

    [Theory]
    [MemberData(nameof(Outputs))]
    public void Constructor_InstanceInAnimatedScreen_InstanceVisualHasTheAnimation(OutputLibrary library, ObjectInstantiationType instantiation)
    {
        object screen = Build(library, instantiation, "Screens/AnimatedScreen");

        RootVisual(screen).GetGraphicalUiElementByName("Box")!.GetAnimation("Grow").ShouldNotBeNull();
    }

    [Theory]
    [MemberData(nameof(Outputs))]
    public void Constructor_DerivedComponentWithoutAnimationFile_InheritedAnimationPropertyIsSet(OutputLibrary library, ObjectInstantiationType instantiation)
    {
        object built = Build(library, instantiation, "Elements/AnimatedBoxDerived");

        Get(built, "Grow").ShouldNotBeNull();
        RootVisual(built).GetAnimation("Grow").ShouldNotBeNull();
    }

    [Theory]
    [MemberData(nameof(Outputs))]
    public void Constructor_DerivedComponentWithOwnAnimationFile_InheritedAnimationPropertyIsSet(OutputLibrary library, ObjectInstantiationType instantiation)
    {
        object built = Build(library, instantiation, "Elements/AnimatedBoxDerivedOwn");

        Get(built, "Grow").ShouldNotBeNull();
        RootVisual(built).GetAnimation("Grow").ShouldNotBeNull();
    }

    // Grow is keyed on a state of the base's category (#9387).
    [Theory]
    [MemberData(nameof(Outputs))]
    public void PlayAnimation_DerivedComponent_AppliesTheBaseAnimationsKeyframeState(OutputLibrary library, ObjectInstantiationType instantiation)
    {
        object built = Build(library, instantiation, "Elements/AnimatedBoxDerived");
        GraphicalUiElement visual = RootVisual(built);

        visual.PlayAnimation("Grow");
        visual.AnimationController.Update(0.5, visual);

        visual.Width.ShouldBe(77);
    }

    // A JSON project's generated code reads its .ganj sidecar, and the game loads it.
    [Theory]
    [MemberData(nameof(Outputs))]
    public void PlayAnimation_JsonProjectGeneratedElement_AppliesTheKeyframeState(OutputLibrary library, ObjectInstantiationType instantiation)
    {
        object built = Build(library, instantiation, "Elements/AnimatedBox", json: true);
        GraphicalUiElement visual = RootVisual(built);

        Get(built, "Grow").ShouldNotBeNull();
        visual.PlayAnimation("Grow");
        visual.AnimationController.Update(0.5, visual);

        visual.Width.ShouldBe(77);
    }

    static string AnimationNameFor(string elementName) => elementName == "Elements/AnimatedBoxDerivedOwn" ? "Shrink" : "Grow";

    static float WidthFor(string elementName) => elementName == "Elements/AnimatedBoxDerivedOwn" ? 5 : 77;

    private object Build(OutputLibrary library, ObjectInstantiationType instantiation, string elementName, bool json = false)
    {
        _projectFileName = json ? "MyProject.gumj" : "MyProject.gumx";
        Assembly generated = GenerateAndCompile(library, instantiation, editProject: AddAnimatedElements, shareKey: json ? ShareKey + "Json" : ShareKey);
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
        LoadProjectForFindByName();
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
        List<string> warnings = new List<string>();
        GumAnimationLoader.LoadProjectReferencedAnimations(project, new LooseFileGumFileProvider(_generatedDirectory), warnings);
        project.ElementAnimations.Select(item => item.ElementName).OrderBy(item => item).ShouldBe(new[]
        {
            "Controls/AnimatedButton", "Elements/AnimatedBox", "Elements/AnimatedBoxDerivedOwn", "Screens/AnimatedScreen",
        }, ignoreOrder: false, customMessage: string.Join(" | ", warnings));

        string typeName = elementName.Substring(elementName.LastIndexOf('/') + 1) + (library == OutputLibrary.GumForms ? "" : "Runtime");
        Type type = generated.GetTypes().Single(item => item.Name == typeName && !item.IsNested);
        ConstructorInfo constructor = type.GetConstructors().First(item => item.GetParameters().All(parameter => parameter.IsOptional));
        try
        {
            return constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
        }
        catch (TargetInvocationException exception) when (exception.InnerException != null)
        {
            throw exception.InnerException;
        }
    }

    private void AddAnimatedElements(GumProjectSave project)
    {
        project.Version = Math.Max(project.Version, (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences);
        project.FullFileName = Path.Combine(_generatedDirectory, _projectFileName);

        ComponentSave box = AddComponent(project, "Elements/AnimatedBox", "Container", ("BoxChild", "Container"));
        AddAnimation(project, box, "Grow", 77);

        AddComponent(project, "Elements/AnimatedBoxDerived", "Elements/AnimatedBox", ("DerivedChild", "Container"));

        ComponentSave derivedOwn = AddComponent(project, "Elements/AnimatedBoxDerivedOwn", "Elements/AnimatedBox", ("DerivedChild", "Container"));
        AddAnimation(project, derivedOwn, "Shrink", 5);

        ComponentSave button = AddComponent(project, "Controls/AnimatedButton", "Container", ("ButtonChild", "Container"));
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        AddAnimation(project, button, "Grow", 77);

        AddComponent(project, "Elements/AnimatedHolder", "Container", ("Box", box.Name));

        ScreenSave screen = AddScreen(project, "Screens/AnimatedScreen", null, ("Box", box.Name));
        AddAnimation(project, screen, "Grow", 77);
    }

    // A category whose one state sets Width, and an animation keyed on that state, saved where the tool saves it.
    private void AddAnimation(GumProjectSave project, ElementSave element, string animationName, float width)
    {
        string categoryName = animationName + "Look";
        StateSaveCategory category = element.Categories.FirstOrDefault(item => item.Name == categoryName)
            ?? new StateSaveCategory { Name = categoryName };
        if (!element.Categories.Contains(category))
        {
            element.Categories.Add(category);
        }
        string stateName = animationName + "State";
        StateSave state = new StateSave { Name = stateName, ParentContainer = element };
        state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = width, SetsValue = true });
        category.States.Add(state);

        AnimationSave animation = new AnimationSave { Name = animationName };
        animation.States.Add(new AnimatedStateSave { StateName = categoryName + "/" + stateName, Time = 0 });
        animation.States.Add(new AnimatedStateSave { StateName = categoryName + "/" + stateName, Time = 1 });
        ElementAnimationsSave animations = new ElementAnimationsSave { ElementName = element.Name };
        animations.Animations.Add(animation);

        string relativePath = Gum.ProjectServices.Editing.ElementAnimationFiles.GetRelativePath(element, project);
        string fullPath = Path.Combine(_generatedDirectory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        animations.Save(fullPath);
        element.AnimationFiles.Add(relativePath);
    }
}
