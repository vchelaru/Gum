using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

/// <summary>
/// A generated class's instance property returns the element's own instance, however deep, when a component
/// inside the element holds a same-named one closer to the root (#9636).
/// </summary>
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedInstanceOwnershipTests : GeneratedFormsConstructionHarness
{
    private const string Button = "Controls/ButtonStandard";

    public GeneratedInstanceOwnershipTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    private static void AddInstance(ElementSave element, string name, string type, string? parent = null)
    {
        element.Instances.Add(new InstanceSave { Name = name, BaseType = type, ParentContainer = element });
        if (parent != null)
        {
            SetValue(element, name + ".Parent", "string", parent);
        }
    }

    // SettingsBox holds every name directly. PanelBox (which holds a SettingsBox), MainMenu and DerivedMenu each
    // have their own instances of those names, nested deeper than the ones in the SettingsBox beside them.
    private static void AddMenus(GumProjectSave project)
    {
        ComponentSave settingsBox = AddComponent(project, "Menus/SettingsBox", "Container", ("CloseButton", Button));
        AddInstance(settingsBox, "SlotButton", Button);
        AddInstance(settingsBox, "DerivedButton", Button);
        AddInstance(settingsBox, "Caption", "Text");

        ComponentSave panelBox = AddComponent(project, "Menus/PanelBox", "Container", ("Settings", "Menus/SettingsBox"));
        AddInstance(panelBox, "Outer", "Container");
        AddInstance(panelBox, "Inner", "Container", "Outer");
        AddInstance(panelBox, "CloseButton", Button, "Inner");

        ScreenSave menu = AddScreen(project, "MainMenu", null, ("Settings", "Menus/SettingsBox"));
        AddInstance(menu, "Panel", "Menus/PanelBox");
        AddInstance(menu, "List", "Controls/ListBox");
        AddInstance(menu, "Dialog", "Controls/Window");
        AddInstance(menu, "Outer", "Container");
        AddInstance(menu, "Inner", "Container", "Outer");
        AddInstance(menu, "CloseButton", Button, "Inner");
        AddInstance(menu, "Caption", "Text", "Inner");
        AddInstance(menu, "SlotButton", Button, "Dialog.InnerPanelInstance");
        // The names of a ListBox's and a Button's own template parts.
        AddInstance(menu, "VerticalScrollBarInstance", "Controls/ScrollBar", "Inner");
        AddInstance(menu, "TextInstance", "Text", "Inner");

        ScreenSave derived = AddScreen(project, "DerivedMenu", "MainMenu", ("DerivedButton", Button));
        SetValue(derived, "DerivedButton.Parent", "string", "Inner");
    }

    private static readonly string[] MenuProperties =
        { "CloseButton", "Caption", "SlotButton", "VerticalScrollBarInstance", "TextInstance" };

    // "Name: parent" for each property whose visual belongs to the root, or what it belongs to instead.
    private static List<string> Places(object built, params string[] properties)
    {
        GraphicalUiElement root = RootVisual(built);
        List<string> places = new List<string>();
        foreach (string property in properties)
        {
            object? value = Get(built, property);
            GraphicalUiElement? visual = value == null ? null : RootVisual(value);
            places.Add(property + ": " + (visual == null ? "null"
                : visual.ElementGueContainingThis != root ? "belongs to " + visual.ElementGueContainingThis?.Name
                : ((GraphicalUiElement)visual.Parent!).Name));
        }
        return places;
    }

    private static readonly string[] ExpectedMenuPlaces =
    {
        "CloseButton: Inner", "Caption: Inner", "SlotButton: InnerPanelInstance", "VerticalScrollBarInstance: Inner", "TextInstance: Inner",
    };

    [Theory]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FindByName)]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode)]
    [InlineData(OutputLibrary.MonoGame, ObjectInstantiationType.FindByName)]
    [InlineData(OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode)]
    public void InstanceProperty_ReturnsTheElementsOwnInstance(OutputLibrary outputLibrary, ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, instantiationType, editProject: AddMenus, shareKey: "Ownership");
        LoadProjectForFindByName();
        string suffix = outputLibrary == OutputLibrary.GumForms ? "" : "Runtime";

        object menu = ConstructWithDefaults(generated, "MainMenu" + suffix);
        Places(menu, MenuProperties).ShouldBe(ExpectedMenuPlaces);
        Places(Get(menu, "Panel")!, "CloseButton").ShouldBe(new[] { "CloseButton: Inner" });

        object derived = ConstructWithDefaults(generated, "DerivedMenu" + suffix);
        Places(derived, MenuProperties.Append("DerivedButton").ToArray())
            .ShouldBe(ExpectedMenuPlaces.Append("DerivedButton: Inner"));
    }

    [Fact]
    public void FullyInCodeClassOverAnExistingVisual_ReturnsTheElementsOwnInstance()
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, editProject: AddMenus, shareKey: "Ownership");
        LoadProjectForFindByName();
        GraphicalUiElement visual = RootVisual(ConstructWithDefaults(generated, "MainMenu"));
        // A visual built without its control, as FrameworkElement asks a template for.
        ((InteractiveGue)visual).FormsControlAsObject = null;

        object menu = Activator.CreateInstance(TypeNamed(generated, "MainMenu"), visual)!;

        Places(menu, MenuProperties).ShouldBe(ExpectedMenuPlaces);
    }
}
