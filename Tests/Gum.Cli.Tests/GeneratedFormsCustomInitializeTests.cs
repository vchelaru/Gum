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
/// visual, for every way a codegen control is created (#8954). 877ede23a made the template skip its own Forms object
/// when the caller is the Forms object (one Forms object per visual); 0fa496f2f registered the default component's
/// template under its Forms base type, so <c>new Button()</c> gets the project's visual.
/// </summary>
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedFormsCustomInitializeTests : GeneratedFormsConstructionHarness
{
    public GeneratedFormsCustomInitializeTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    private static readonly string[] RecordedClasses =
        { "ButtonStandard", "ButtonClose", "ButtonCloseDerived", "CheckBox", "ListBox", "ListBoxItem" };

    // Every path except the base-type constructors (BaseTypeConstructor_*), which encode #8954.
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

    // #8954: the base-type constructor gets the project's visual (0fa496f2f) but the Forms object is the base type,
    // so no generated CustomInitialize runs. Same for every behavior's default component, not only Button.
    // ENCODES THE BUG: the empty records below are what #8954 reports.
    [Theory]
    [InlineData(ObjectInstantiationType.FullyInCode)]
    [InlineData(ObjectInstantiationType.FindByName)]
    public void BaseTypeConstructor_GetsProjectVisual_RunsNoGeneratedCustomInitialize(ObjectInstantiationType instantiationType)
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
