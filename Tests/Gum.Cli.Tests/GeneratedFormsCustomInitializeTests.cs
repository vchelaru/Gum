using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

/// <summary>
/// Pins how often each generated Gum Forms class's CustomInitialize runs, and which Forms object ends up on the
/// visual, for every way a codegen control is created. CustomInitialize is an instance method on the generated Forms
/// class, so it runs only when that class is the visual's Forms object. A base-type constructor such as
/// <c>new Button()</c> uses the project's visual but never runs it, by design.
/// </summary>
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedFormsCustomInitializeTests : GeneratedFormsConstructionHarness
{
    public GeneratedFormsCustomInitializeTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    private static readonly string[] RecordedClasses =
        { "ButtonStandard", "ButtonClose", "ButtonCloseDerived", "CheckBox", "ListBox", "ListBoxItem",
          "ButtonCloseThirdLevel", "ChainA", "ChainB", "ChainC" };

    // Every path except the base-type constructors (BaseTypeConstructor_*).
    [Theory]
    [InlineData(ObjectInstantiationType.FullyInCode)]
    [InlineData(ObjectInstantiationType.FindByName)]
    public void CreationPath_RunsEachCustomInitializeOnce_OnTheVisualsOwnFormsObject(ObjectInstantiationType instantiationType)
    {
        Assembly generated = Build(instantiationType);

        // Generated type: one ButtonStandard, which is the visual's Forms object (the double init 877ede23a fixed).
        object standard = Construct(generated, "ButtonStandard");
        ShouldRecord(generated, ("ButtonStandard", standard));
        Get(standard, "Visual.FormsControlAsObject").ShouldBeSameAs(standard);

        // Derived generated component: each level's CustomInitialize runs once, on the one object.
        object derived = Construct(generated, "ButtonCloseDerived");
        ShouldRecord(generated, ("ButtonClose", derived), ("ButtonCloseDerived", derived));
        Get(derived, "Visual.FormsControlAsObject").ShouldBeSameAs(derived);

        // Template, createForms true (RegisterGueInstantiation's path): the template's ButtonStandard.
        object template = TemplateFor(TypeNamed(generated, "ButtonStandard"));
        GraphicalUiElement withForms = CreateContent(template, createForms: true);
        FormsOf(withForms)!.GetType().Name.ShouldBe("ButtonStandard");
        ShouldRecord(generated, ("ButtonStandard", FormsOf(withForms)));

        // Template, createForms false (FrameworkElement()'s path): no Forms object, no CustomInitialize.
        GraphicalUiElement withoutForms = CreateContent(template, createForms: false);
        FormsOf(withoutForms).ShouldBeNull();
        ShouldRecord(generated);

        // From file (ToGraphicalUiElement on the element): the registered template with createForms true.
        GraphicalUiElement fromFile = BuildByReference("Controls/ButtonStandard");
        FormsOf(fromFile)!.GetType().Name.ShouldBe("ButtonStandard");
        ShouldRecord(generated, ("ButtonStandard", FormsOf(fromFile)));

        // Screen-placed and component-held instances, through the generated class.
        object screen = Construct(generated, "HostScreen");
        object screenButton = Get(screen, "StartButton")!;
        screenButton.GetType().Name.ShouldBe("ButtonStandard");
        ShouldRecord(generated, ("ButtonStandard", screenButton));
        Get(screenButton, "Visual.FormsControlAsObject").ShouldBeSameAs(screenButton);

        object holder = Construct(generated, "ButtonHolder");
        object heldButton = Get(holder, "HeldButton")!;
        heldButton.GetType().Name.ShouldBe("ButtonStandard");
        ShouldRecord(generated, ("ButtonStandard", heldButton));
        Get(heldButton, "Visual.FormsControlAsObject").ShouldBeSameAs(heldButton);

        // Screen built from file; the child is found with GetGraphicalUiElementByName.
        GraphicalUiElement screenFromFile = BuildByReference("Screens/HostScreen");
        object? childForms = FormsOf(screenFromFile.GetGraphicalUiElementByName("StartButton")!);
        childForms!.GetType().Name.ShouldBe("ButtonStandard");
        Records(generated).Where(item => item.Instance == childForms).Select(item => item.Class).ShouldBe(new[] { "ButtonStandard" });
        Records(generated).Clear();
    }

    // Three generated levels over a Forms control, and three over a plain FrameworkElement: each level finds its own
    // instances by name and runs its own CustomInitialize once, on the one object.
    [Theory]
    [InlineData("MyProject.gumx")]
    [InlineData("MyProject.gumj")]
    public void CreationPath_ThreeByNameLevels_RunEachLevelsCustomInitializeOnce_AndFindEachLevelsInstances(string projectFileName)
    {
        _projectFileName = projectFileName;
        Assembly generated = Build(ObjectInstantiationType.FindByName);

        ShouldBeThirdLevelButton(generated, Construct(generated, "ButtonCloseThirdLevel"));
        ShouldBeChainC(generated, Construct(generated, "ChainC"));

        // The same two as instances on a screen built from file.
        GraphicalUiElement screen = BuildByReference("Screens/DerivedInstancesScreen");
        object button = FormsOf(Child(screen, "ThirdLevel1"))!;
        object chain = FormsOf(Child(screen, "Chain1"))!;
        List<(string Class, object Instance)> records = Records(generated).ToList();
        records.Count.ShouldBe(6);
        Records(generated).RemoveAll(item => item.Instance != button);
        ShouldBeThirdLevelButton(generated, button);
        Records(generated).AddRange(records.Where(item => item.Instance == chain));
        ShouldBeChainC(generated, chain);
    }

    private static void ShouldBeThirdLevelButton(Assembly generated, object button)
    {
        button.GetType().Name.ShouldBe("ButtonCloseThirdLevel");
        ShouldRecord(generated, ("ButtonClose", button), ("ButtonCloseDerived", button), ("ButtonCloseThirdLevel", button));
        GraphicalUiElement visual = RootVisual(button);
        FormsOf(visual).ShouldBeSameAs(button);
        foreach (string name in new[] { "Background", "Extra", "ThirdExtra" })
        {
            Get(button, name).ShouldNotBeNull(name).ShouldBeSameAs(Child(visual, name), name);
        }
        visual.Width.ShouldBe(200);
    }

    private static void ShouldBeChainC(Assembly generated, object chain)
    {
        chain.GetType().Name.ShouldBe("ChainC");
        ShouldRecord(generated, ("ChainA", chain), ("ChainB", chain), ("ChainC", chain));
        GraphicalUiElement visual = RootVisual(chain);
        FormsOf(visual).ShouldBeSameAs(chain);
        ChildNames(visual).ShouldBe("AChild,BChild,CChild");
        new[] { "AChild", "BChild", "CChild" }.Select(name => Get(chain, name)).ShouldBe(visual.Children);
    }

    // By design (#8954): CustomInitialize is an instance method on the generated derived Forms class
    // (ButtonStandard : Button). new Button() creates a plain Button that only uses the project's visual
    // (is ButtonStandard is false), so there is nothing to run it on; running it would need a second Forms object on
    // the visual, and a visual has one Forms object. Use new ButtonStandard() for custom code.
    [Theory]
    [InlineData(ObjectInstantiationType.FullyInCode)]
    [InlineData(ObjectInstantiationType.FindByName)]
    public void BaseTypeConstructor_ShouldNotRunGeneratedCustomInitialize(ObjectInstantiationType instantiationType)
    {
        Assembly generated = Build(instantiationType);

        object button = Activator.CreateInstance(GumCommon.GetType("Gum.Forms.Controls.Button", throwOnError: true)!)!;
        ((GraphicalUiElement)Get(button, "Visual")!).ElementSave!.Name.ShouldBe("Controls/ButtonStandard");
        Get(button, "Visual.FormsControlAsObject").ShouldBeSameAs(button);
        ShouldRecord(generated);

        object checkBox = Activator.CreateInstance(GumCommon.GetType("Gum.Forms.Controls.CheckBox", throwOnError: true)!)!;
        ((GraphicalUiElement)Get(checkBox, "Visual")!).ElementSave!.Name.ShouldBe("Controls/CheckBox");
        ShouldRecord(generated);

        // A ListBox makes its items with new ListBoxItem(), the same base-type path.
        object listBox = Activator.CreateInstance(GumCommon.GetType("Gum.Forms.Controls.ListBox", throwOnError: true)!)!;
        ((IList)Get(listBox, "Items")!).Add("first");
        IList listBoxItems = (IList)Get(listBox, "ListBoxItems")!;
        listBoxItems.Count.ShouldBe(1);
        listBoxItems[0]!.GetType().FullName.ShouldBe("Gum.Forms.Controls.ListBoxItem");
        ((GraphicalUiElement)Get(listBoxItems[0], "Visual")!).ElementSave!.Name.ShouldBe("Controls/ListBoxItem");
        ShouldRecord(generated);
    }

    private Assembly Build(ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(OutputLibrary.GumForms, instantiationType,
            editProject: project =>
            {
                AddScreen(project, "Screens/HostScreen", null, ("StartButton", "Controls/ButtonStandard"));
                AddComponent(project, "Elements/ButtonHolder", "Container", ("HeldButton", "Controls/ButtonStandard"));
                ScreenSave derived = AddScreen(project, "Screens/DerivedInstancesScreen", null, ("ThirdLevel1", "Controls/ButtonCloseThirdLevel"));
                derived.Instances.Add(new InstanceSave { Name = "Chain1", BaseType = "Elements/ChainC", ParentContainer = derived });
            },
            afterCodegen: WriteRecordingCustomCode);
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(generated.ManifestModule.ModuleHandle);
        LoadProjectForFindByName();
        Records(generated).Clear();
        return generated;
    }

    // Each recorded class's CustomInitialize logs its own class name (not GetType(), so a derived object running a
    // base level's CustomInitialize shows as the base level) and the object it ran on.
    private void WriteRecordingCustomCode()
    {
        File.WriteAllText(Path.Combine(_generatedDirectory, "InitLog.cs"),
            "public static class InitLog\n{\n" +
            "    public static System.Collections.Generic.List<(string Class, object Instance)> Calls { get; } = new();\n" +
            "    public static void Record(string className, object instance) => Calls.Add((className, instance));\n" +
            "}\n");
        foreach (string className in RecordedClasses)
        {
            string custom = Directory.GetFiles(_generatedDirectory, className + ".cs", SearchOption.AllDirectories).Single();
            string text = File.ReadAllText(custom);
            text.ShouldContain("partial void CustomInitialize()");
            // The stub's empty body becomes an unused method's.
            File.WriteAllText(custom, text.Replace("partial void CustomInitialize()",
                $"partial void CustomInitialize() => global::InitLog.Record(\"{className}\", this);\n        private void UnusedStubBody()"));
        }
    }

    private static List<(string Class, object Instance)> Records(Assembly generated) =>
        (List<(string Class, object Instance)>)TypeNamed(generated, "InitLog").GetProperty("Calls")!.GetValue(null)!;

    // Asserts the CustomInitialize calls since the last check, in order, by class and by object identity.
    private static void ShouldRecord(Assembly generated, params (string Class, object? Instance)[] expected)
    {
        List<(string Class, object Instance)> records = Records(generated);
        records.Select(item => item.Class).ShouldBe(expected.Select(item => item.Class));
        for (int i = 0; i < expected.Length; i++)
        {
            records[i].Instance.ShouldBeSameAs(expected[i].Instance);
        }
        records.Clear();
    }

    private static object TemplateFor(Type formsType)
    {
        IDictionary templates = (IDictionary)GumCommon.GetType("Gum.Forms.Controls.FrameworkElement", throwOnError: true)!
            .GetProperty("DefaultFormsTemplates", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        return templates[formsType]!;
    }

    private static object? FormsOf(GraphicalUiElement visual) => Get(visual, "FormsControlAsObject");

    private static GraphicalUiElement CreateContent(object template, bool createForms) =>
        (GraphicalUiElement)template.GetType().GetMethod("CreateContent")!.Invoke(template, new object?[] { null, createForms })!;
}
