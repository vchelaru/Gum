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
public class GeneratedFormsConstructorTests : GeneratedFormsConstructionHarness
{
    public GeneratedFormsConstructorTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    [Fact]
    public void Constructor_EveryGeneratedFormsControl_DoesNotThrow()
    {
        Assembly generated = GenerateAndCompile();
        Type frameworkElementType = GumCommon.GetType("Gum.Forms.Controls.FrameworkElement", throwOnError: true)!;

        List<string> failures = new List<string>();
        int constructed = 0;
        foreach (Type type in generated.GetTypes().Where(item =>
            frameworkElementType.IsAssignableFrom(item) && !item.IsAbstract && item.GetConstructor(Type.EmptyTypes) != null))
        {
            try
            {
                Activator.CreateInstance(type);
                constructed++;
            }
            catch (TargetInvocationException exception)
            {
                Exception inner = exception.InnerException ?? exception;
                string frames = string.Join(" <- ", (inner.StackTrace ?? "").Split('\n').Take(6).Select(line => line.Trim()));
                failures.Add($"{type.Name}: {inner.GetType().Name} {inner.Message} {frames}");
            }
        }

        failures.ShouldBeEmpty();
        constructed.ShouldBeGreaterThan(10);
    }

    // #8873: the by-name state setter applies through ApplyState(category, state), so the visual records
    // the state for hot reload to restore.
    [Theory]
    [InlineData(OutputLibrary.GumForms, "ButtonStandard")]
    [InlineData(OutputLibrary.MonoGame, "ButtonStandardRuntime")]
    public void StateProperty_FindByName_RecordsAppliedCategoryState(OutputLibrary outputLibrary, string typeName)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, ObjectInstantiationType.FindByName);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == typeName);
        object built = outputLibrary == OutputLibrary.GumForms
            ? Activator.CreateInstance(type)!
            : Activator.CreateInstance(type, true, true)!;

        SetGeneratedState(built, "ButtonCategory", "Highlighted").ShouldBeNull();

        Gum.Wireframe.GraphicalUiElement visual = RootVisual(built);
        Dictionary<string, string>? applied = (Dictionary<string, string>?)typeof(Gum.Wireframe.GraphicalUiElement)
            .GetField("_appliedCategoryStates", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(visual);
        applied.ShouldNotBeNull();
        applied["ButtonCategory"].ShouldBe("Highlighted");
    }

    // #9439: when the visual's Categories lack the key, the setter finds a category the element inherits from its base.
    [Theory]
    [InlineData(OutputLibrary.GumForms, "ButtonCloseDerived")]
    [InlineData(OutputLibrary.MonoGame, "ButtonCloseDerivedRuntime")]
    public void StateProperty_FindByName_AppliesInheritedCategory_WhenVisualCategoriesLackIt(OutputLibrary outputLibrary, string typeName)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, ObjectInstantiationType.FindByName);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == typeName);
        object built = outputLibrary == OutputLibrary.GumForms
            ? Activator.CreateInstance(type)!
            : Activator.CreateInstance(type, true, true)!;
        Gum.Wireframe.GraphicalUiElement visual = RootVisual(built);
        visual.Categories.Remove("ButtonCategory").ShouldBeTrue();

        SetGeneratedState(built, "ButtonCategory", "Highlighted").ShouldBeNull();

        visual.GetAppliedState("ButtonCategory").ShouldBe("Highlighted");
    }

    // #9188: the by-name getter reads the state the visual last applied, whichever way it was set.
    [Theory]
    [InlineData(OutputLibrary.GumForms, "ButtonStandard")]
    [InlineData(OutputLibrary.MonoGame, "ButtonStandardRuntime")]
    public void StateProperty_FindByName_GetterReadsTheAppliedState(OutputLibrary outputLibrary, string typeName)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, ObjectInstantiationType.FindByName);
        LoadProjectForFindByName();
        Type type = generated.GetTypes().Single(item => item.Name == typeName);
        object built = outputLibrary == OutputLibrary.GumForms
            ? Activator.CreateInstance(type)!
            : Activator.CreateInstance(type, true, true)!;
        Gum.Wireframe.GraphicalUiElement visual = RootVisual(built);
        PropertyInfo property = type.GetProperty("ButtonCategoryState")!;
        // Built visuals start with no recorded state; a Forms Button applies one as it attaches.
        string? initial = visual.GetAppliedState("ButtonCategory");
        property.GetValue(built)?.ToString().ShouldBe(initial);

        SetGeneratedState(built, "ButtonCategory", "Highlighted").ShouldBeNull();
        property.GetValue(built)!.ToString().ShouldBe("Highlighted");

        visual.ApplyState("ButtonCategory", "Pushed");
        property.GetValue(built)!.ToString().ShouldBe("Pushed");

        visual.SetProperty("ButtonCategoryState", "Disabled");
        property.GetValue(built)!.ToString().ShouldBe("Disabled");
    }

    // #9188: Forms sets the visual's state through SetProperty("<Category>State"), which a FullyInCode
    // visual applies from the categories it got from the element; the generated getter reads that too.
    [Fact]
    public void StateProperty_FullyInCode_GetterReadsTheAppliedState()
    {
        Assembly generated = GenerateAndCompile();
        LoadProjectForFindByName();
        object button = Construct(generated, "ButtonClose");
        Gum.Wireframe.GraphicalUiElement visual = RootVisual(button);
        PropertyInfo property = button.GetType().GetProperty("ButtonCategoryState")!;

        SetGeneratedState(button, "ButtonCategory", "Highlighted").ShouldBeNull();
        property.GetValue(button)!.ToString().ShouldBe("Highlighted");
        visual.GetAppliedState("ButtonCategory").ShouldBe("Highlighted");

        visual.SetProperty("ButtonCategoryState", "Pushed");
        property.GetValue(button)!.ToString().ShouldBe("Pushed");

        visual.ApplyState("ButtonCategory", "Disabled");
        property.GetValue(button)!.ToString().ShouldBe("Disabled");
    }

    // #6594: generated code uses no obsolete runtime member, so a game building it sees no CS0618.
    [Fact]
    public void Compile_GumForms_UsesNoObsoleteMember()
    {
        GenerateAndCompile(obsoleteUseIsError: true, editProject: AddLegacyColoredOutlineShapes);
    }

    [Fact]
    public void Constructor_GeneratedButton_AppliesStateWithChildrenParented()
    {
        object button = Construct(GenerateAndCompile(), "ButtonClose");

        Get(button, "ButtonCategoryState")!.ToString().ShouldBe("Enabled");
        Get(button, "Background.Parent").ShouldBeSameAs(Get(button, "Visual"));
    }

    [Theory]
    [InlineData("ButtonCloseDerived", "Background")]
    [InlineData("TextBoxDerived", "TextInstance")]
    [InlineData("WindowDerived", "InnerPanelInstance")]
    public void Constructor_DerivedComponent_BuildsEveryLevelUnderItsVisual(string typeName, string baseChildName)
    {
        object control = Construct(GenerateAndCompile(), typeName);
        object visual = Get(control, "Visual")!;

        Call(visual, "GetGraphicalUiElementByName", baseChildName).ShouldNotBeNull();
        Get(control, "Extra.Parent").ShouldBeSameAs(visual);
        // Defaults from both levels: the derived width wins over the base's, the derived child keeps its own.
        Get(visual, "Width").ShouldBe(150f);
        Get(control, "Extra.Width").ShouldBe(17f);
    }

    [Fact]
    public void Constructor_DerivedButton_AppliesStateAfterDerivedDefaults()
    {
        object button = Construct(GenerateAndCompile(), "ButtonCloseDerived");
        File.ReadAllText(Directory.GetFiles(_generatedDirectory, "ButtonCloseDerived.Generated.cs", SearchOption.AllDirectories).Single())
            .ShouldContain("this.FocusedIndicator.Visible = true;");

        // The derived default shows FocusedIndicator; the Enabled state, applied after the defaults, hides it.
        Get(button, "FocusedIndicator.Visible").ShouldBe(false);
        Get(button, "FocusedIndicator.Parent").ShouldBeSameAs(Get(button, "Visual"));
    }

    [Theory]
    [InlineData("ButtonCloseDerived", "Background,Icon,FocusedIndicator,Extra")]
    [InlineData("ButtonCloseThirdLevel", "Background,Icon,FocusedIndicator,Extra,ThirdExtra")]
    [InlineData("ChainC", "AChild,BChild,CChild")]
    public void Constructor_DerivedChain_ParentsEachChildOnceInLevelOrder(string typeName, string expectedChildren)
    {
        object control = Construct(GenerateAndCompile(), typeName);

        ChildNames(Get(control, "Visual")!).ShouldBe(expectedChildren);
    }

    [Fact]
    public void Constructor_DerivedLevelReparentingABaseChild_MovesIt()
    {
        object control = Construct(GenerateAndCompile(), "ChainReparent");
        object visual = Get(control, "Visual")!;

        ChildNames(visual).ShouldBe("AChild,Holder");
        ChildNames(Get(control, "Holder")!).ShouldBe("BChild");
    }

    [Fact]
    public void Constructor_ThirdLevel_AppliesEveryLevelsDefaultsInOrder()
    {
        object button = Construct(GenerateAndCompile(), "ButtonCloseThirdLevel");

        Get(button, "Visual.Width").ShouldBe(200f);
        Get(button, "Extra.Width").ShouldBe(33f);
    }

    [Fact]
    public void Constructor_ExistingVisual_BindsToItsChildrenWithoutDuplicates()
    {
        Type type = GenerateAndCompile().GetTypes().Single(item => item.Name == "ButtonClose");
        object first = Activator.CreateInstance(type)!;
        object visual = Get(first, "Visual")!;
        type.GetProperty("Visual")!.SetValue(first, null);

        object second = Activator.CreateInstance(type, visual)!;

        Get(second, "Background").ShouldBeSameAs(Call(visual, "GetGraphicalUiElementByName", "Background"));
        Get(second, "Icon.Visual").ShouldBeSameAs(Call(visual, "GetGraphicalUiElementByName", "Icon"));
        ((ICollection)Get(visual, "Children")!).Count.ShouldBe(3);
    }

    // A generated class sets itself up after its Visual was assigned, once its children exist, so its rows are new to it.
    // The ComboBox's list is the same ListBox component.
    [Theory]
    [InlineData("ListBox", ObjectInstantiationType.FullyInCode)]
    [InlineData("ListBox", ObjectInstantiationType.FindByName)]
    [InlineData("ComboBox", ObjectInstantiationType.FullyInCode)]
    [InlineData("ComboBox", ObjectInstantiationType.FindByName)]
    public void Constructor_AuthoredRows_AreTheControlsItemsAndCodeCanAddMore(string typeName, ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, instantiationType, editProject: AddAuthoredListBoxRows);
        LoadProjectForFindByName();

        object control = Construct(generated, typeName);
        object listBox = typeName == "ComboBox" ? Get(control, "ListBox")! : control;

        ((ICollection)Get(listBox, "ListBoxItems")!).Count.ShouldBe(2);
        IList items = (IList)Get(control, "Items")!;
        items.Count.ShouldBe(2);
        items.Add("code");
        ((ICollection)Get(listBox, "ListBoxItems")!).Count.ShouldBe(3);
    }

    private static void AddAuthoredListBoxRows(GumProjectSave project)
    {
        ComponentSave listBox = project.Components.Single(item => item.Name == "Controls/ListBox");
        foreach (string name in new[] { "RowA", "RowB" })
        {
            listBox.Instances.Add(new InstanceSave { Name = name, BaseType = "Controls/ListBoxItem", ParentContainer = listBox });
            listBox.DefaultState!.Variables.Add(new VariableSave
            {
                Name = name + ".Parent",
                Type = "string",
                Value = "InnerPanelInstance",
                SetsValue = true
            });
        }
    }

    // #6730: an instance of a MenuItemSubmenuPopupBehavior component is a ScrollViewer-backed Forms control.
    [Fact]
    public void Constructor_GumFormsSubmenuPopupInstance_IsScrollViewer()
    {
        Assembly generated = GenerateAndCompile(editProject: AddSubmenuPopupHolder);

        object holder = Construct(generated, "SubmenuPopupHolder");

        Type scrollViewerType = GumCommon.GetType("Gum.Forms.Controls.ScrollViewer", throwOnError: true)!;
        holder.GetType().GetProperty("PopupInstance")!.PropertyType.IsSubclassOf(scrollViewerType).ShouldBeTrue();
        Get(holder, "PopupInstance").ShouldBeAssignableTo(scrollViewerType);
    }

    // #6741: a generated Retro95 project makes its MenuItemSubmenuPopup component the submenu popup of
    // every MenuItem, for Gum Forms and legacy MonoGame output.
    [Theory]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode)]
    [InlineData(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName)]
    public void ModuleInitializer_Retro95_DefaultSubmenuPopupTemplateBuildsMenuItemSubmenuPopup(OutputLibrary outputLibrary, ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, instantiationType, theme: "Retro95");
        LoadProjectForFindByName();
        Type frameworkElementType = GumCommon.GetType("Gum.Forms.Controls.FrameworkElement", throwOnError: true)!;
        Type menuItemType = GumCommon.GetType("Gum.Forms.Controls.MenuItem", throwOnError: true)!;
        Type scrollViewerType = GumCommon.GetType("Gum.Forms.Controls.ScrollViewer", throwOnError: true)!;
        PropertyInfo templateProperty = menuItemType.GetProperty("DefaultSubmenuPopupTemplate", BindingFlags.Public | BindingFlags.Static)!;
        IDictionary templates = (IDictionary)frameworkElementType.GetProperty("DefaultFormsTemplates")!.GetValue(null)!;
        Dictionary<object, object?> previousTemplates = templates.Keys.Cast<object>().ToDictionary(key => key, key => templates[key]);
        try
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);

            object template = templateProperty.GetValue(null).ShouldNotBeNull("DefaultSubmenuPopupTemplate after module init");
            object visual = template.GetType().GetMethod("CreateContent")!.Invoke(template, new object?[] { null, true })!;

            object formsControl = Get(visual, "FormsControlAsObject").ShouldNotBeNull();
            Get(visual, "ElementSave.Name").ShouldBe("Retro95/MenuItemSubmenuPopup");
            formsControl.ShouldBeAssignableTo(scrollViewerType);
            // Gum Forms output generates the control class; legacy MonoGame output generates the visual class.
            Type generatedType = outputLibrary == OutputLibrary.GumForms ? formsControl.GetType() : visual.GetType();
            generatedType.Assembly.ShouldBeSameAs(generated);
            generatedType.Name.ShouldStartWith("MenuItemSubmenuPopup");
        }
        finally
        {
            templateProperty.SetValue(null, null);
            templates.Clear();
            foreach (KeyValuePair<object, object?> pair in previousTemplates)
            {
                templates[pair.Key] = pair.Value;
            }
        }
    }

    // #6744: a generated ComboBox whose component has no ListBoxInstance child builds its drop-down from
    // the project's ListBox component on first use, once the gumx is loaded as GumService does. Reading
    // ListBox builds it as opening does; this headless renderer has no layers to open a popup on.
    [Theory]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode)]
    [InlineData(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName)]
    public void Constructor_ComboBoxWithoutListBoxInstance_BuildsDropDownFromListBoxComponent(OutputLibrary outputLibrary, ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, instantiationType, editProject: RemoveComboBoxListBoxInstance);
        LoadProjectForFindByName();

        object comboBox = outputLibrary == OutputLibrary.GumForms
            ? Construct(generated, "ComboBox")
            : Get(Activator.CreateInstance(generated.GetTypes().Single(item => item.Name == "ComboBoxRuntime"), true, true), "FormsControl")!;
        IList items = (IList)Get(comboBox, "Items")!;
        items.Add("Apple");
        items.Add("Banana");
        comboBox.GetType().GetProperty("SelectedIndex")!.SetValue(comboBox, 1);

        object listBox = Get(comboBox, "ListBox").ShouldNotBeNull();

        Get(listBox, "Visual.ElementSave.Name").ShouldBe("Controls/ListBox");
        ((ICollection)Get(listBox, "ListBoxItems")!).Count.ShouldBe(2);
        Get(listBox, "SelectedIndex").ShouldBe(1);
    }

    // A project saved before the v3 standard surface keeps Red/Green/Blue/Alpha on the plain Circle
    // and Rectangle, and instances set them.
    private static void AddLegacyColoredOutlineShapes(GumProjectSave project)
    {
        ComponentSave component = AddComponent(project, "Elements/LegacyOutlines", "Container", ("OutlineCircle", "Circle"));
        component.Instances.Add(new InstanceSave { Name = "OutlineRectangle", BaseType = "Rectangle", ParentContainer = component });
        foreach (string standardName in new[] { "Circle", "Rectangle" })
        {
            StandardElementSave standard = project.StandardElements.Single(item => item.Name == standardName);
            foreach (string channel in new[] { "Red", "Green", "Blue", "Alpha" })
            {
                standard.DefaultState!.Variables.Add(new VariableSave { Name = channel, Type = "int", Value = 255, SetsValue = true });
                component.DefaultState!.Variables.Add(new VariableSave
                {
                    Name = $"Outline{standardName}.{channel}", Type = "int", Value = 100, SetsValue = true,
                });
            }
        }
    }

    // Codegen skips a component missing a behavior's required instance, so the project also drops
    // ListBoxInstance from its ComboBoxBehavior.
    private void RemoveComboBoxListBoxInstance(GumProjectSave project)
    {
        string behaviorName = Gum.DataTypes.Behaviors.StandardFormsBehaviorNames.ComboBoxBehaviorName;
        Gum.DataTypes.Behaviors.BehaviorSave behavior = project.Behaviors.Single(item => item.Name == behaviorName);
        behavior.RequiredInstances.RemoveAll(instance => instance.Name == "ListBoxInstance");
        behavior.Save(Path.Combine(TempDirectory, "Behaviors", behaviorName + ".behx"));

        ComponentSave comboBox = project.Components.Single(item => item.Name == "Controls/ComboBox");
        comboBox.Instances.RemoveAll(instance => instance.Name == "ListBoxInstance");
        foreach (StateSave state in comboBox.AllStates)
        {
            state.Variables.RemoveAll(variable => variable.Name.StartsWith("ListBoxInstance.")
                || (variable.Name == "DefaultChildContainer" && variable.Value as string == "ListBoxInstance"));
            state.VariableLists.RemoveAll(variable => variable.Name.StartsWith("ListBoxInstance."));
        }

        // The template's DemoScreenGum parents items into ComboBoxInstance.ListBoxInstance, which no longer exists.
        foreach (ElementSave element in project.Screens.Cast<ElementSave>().Concat(project.Components))
        {
            foreach (InstanceSave combo in element.Instances.Where(item => item.BaseType == "Controls/ComboBox"))
            {
                foreach (StateSave state in element.AllStates)
                {
                    state.Variables.RemoveAll(variable => variable.Name.EndsWith(".Parent")
                        && variable.Value is string parent && parent.StartsWith(combo.Name + ".ListBoxInstance."));
                }
            }
        }
    }
}
