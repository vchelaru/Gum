using Gum;
using Gum.Bundle;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// A visual built in code (Fully In Code generated classes) gets its element's animations the same way a
// visual built from the save data does, for every way a project loads its animation files (#9386).
public class CodeBuiltElementAnimationTests : BaseTestClass
{
    private readonly string _directory = Directory.CreateTempSubdirectory("9386CodeBuiltAnimations").FullName;

    public override void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch (IOException) { }
        base.Dispose();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void CodeBuiltVisual_GetsAnimationsLoadedWithTheProject(bool isJson, bool explicitReferences)
    {
        ComponentSave component = LoadProjectWithAnimatedComponent(isJson, explicitReferences);

        ContainerRuntime visual = BuildInCode(component);

        visual.Animations.ShouldNotBeNull();
        visual.GetAnimation("Grow").ShouldNotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CodeBuiltVisual_PlayAnimation_AppliesTheKeyframeState(bool isJson)
    {
        ComponentSave component = LoadProjectWithAnimatedComponent(isJson, explicitReferences: true);
        ContainerRuntime visual = BuildInCode(component);

        visual.PlayAnimation("Grow");
        visual.AnimationController.Update(0.5, visual);

        visual.Width.ShouldBe(77);
    }

    [Fact]
    public void CodeBuiltVisual_ElementWithNoAnimationFile_KeepsAnimationsNull()
    {
        LoadProjectWithAnimatedComponent(isJson: false, explicitReferences: true);
        ComponentSave other = new ComponentSave { Name = "Other", BaseType = "Container" };
        other.States.Add(new StateSave { Name = "Default", ParentContainer = other });

        ContainerRuntime visual = BuildInCode(other);

        visual.Animations.ShouldBeNull();
    }

    [Fact]
    public void CodeBuiltVisual_HasTheSameAnimationsAsSaveBuiltVisual()
    {
        ComponentSave component = LoadProjectWithAnimatedComponent(isJson: false, explicitReferences: true);

        ContainerRuntime codeBuilt = BuildInCode(component);
        GraphicalUiElement saveBuilt = component.ToGraphicalUiElement();

        codeBuilt.Animations.ShouldNotBeNull().Count.ShouldBe(saveBuilt.Animations.ShouldNotBeNull().Count);
        codeBuilt.Animations![0].Name.ShouldBe(saveBuilt.Animations![0].Name);
    }

    // What a Fully In Code generated constructor does with its root visual before building its children.
    private static ContainerRuntime BuildInCode(ElementSave element)
    {
        ContainerRuntime visual = new ContainerRuntime();
        visual.Tag = element;
        visual.ElementSave = element;
        visual.AddStatesAndCategoriesRecursivelyToGue(element);
        return visual;
    }

    // Saves a project whose component has a category state and an animation keyed on it, then loads it the
    // way GumService.Initialize does (and LoadAnimations for a project older than version 11).
    private ComponentSave LoadProjectWithAnimatedComponent(bool isJson, bool explicitReferences)
    {
        int version = explicitReferences
            ? (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences
            : (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences - 1;
        GumProjectSave project = new GumProjectSave { Version = version };

        ComponentSave component = new ComponentSave { Name = "MyComponent", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSaveCategory category = new StateSaveCategory { Name = "Look" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = component };
        big.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 77f, SetsValue = true });
        category.States.Add(big);
        component.Categories.Add(category);

        string animationFile = "Components/MyComponentAnimations." +
            (isJson ? ElementAnimationsSave.JsonFileExtension : ElementAnimationsSave.FileExtension);
        if (explicitReferences)
        {
            component.AnimationFiles.Add(animationFile);
        }
        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = component.Name, ElementType = ElementType.Component });

        string projectPath = Path.Combine(_directory, isJson ? "Project.gumj" : "Project.gumx");
        project.Save(projectPath, saveElements: true);

        AnimationSave grow = new AnimationSave { Name = "Grow" };
        grow.States.Add(new AnimatedStateSave { StateName = "Look/Big", Time = 0 });
        grow.States.Add(new AnimatedStateSave { StateName = "Look/Big", Time = 1 });
        ElementAnimationsSave animations = new ElementAnimationsSave { ElementName = component.Name };
        animations.Animations.Add(grow);
        animations.Save(Path.Combine(_directory, animationFile));

        GumProjectSave loaded = GumProjectSave.Load(projectPath, out _)!;
        ObjectFinder.Self.GumProjectSave = loaded;
        loaded.Initialize();
        LooseFileGumFileProvider provider = new LooseFileGumFileProvider(_directory);
        if (explicitReferences)
        {
            GumAnimationLoader.LoadProjectReferencedAnimations(loaded, provider, warnings: null).ShouldBe(1);
        }
        else
        {
            GumAnimationLoader.LoadAnimations(provider);
            loaded.ElementAnimations.Count.ShouldBe(1);
        }

        return ObjectFinder.Self.GetComponent(component.Name)!;
    }
}
