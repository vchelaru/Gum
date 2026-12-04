using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

public class BehaviorFormsPropertyApplyTests : BaseTestClass
{
    public BehaviorFormsPropertyApplyTests()
    {
        ObjectFinder.Self.GumProjectSave = null;
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Fact]
    public void Apply_VisualWithBehaviorFormsPropertyDefault_AppliesValueToFormsControl()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Type = "string", Name = "ToolTip" });

        ComponentSave component = new ComponentSave { Name = "Controls/ButtonStandard", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Type = "string",
            Name = "ToolTip",
            Value = "Click me",
            SetsValue = true
        });
        component.States.Add(defaultState);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        InteractiveGue visual = new InteractiveGue();
        visual.ElementSave = component;

        Button button = new Button(visual);
        BehaviorFormsPropertyApplier.Apply(button, visual);

        button.ToolTip.ShouldBe("Click me");
    }

    [Fact]
    public void Apply_NeitherComponentNorParentDefinesValue_FallsBackToBehaviorFormsPropertyValue()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "string",
            Name = "ToolTip",
            Value = "behavior default tooltip"
        });

        ComponentSave component = new ComponentSave { Name = "Controls/ButtonStandard", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        InteractiveGue visual = new InteractiveGue();
        visual.ElementSave = component;

        Button button = new Button(visual);
        BehaviorFormsPropertyApplier.Apply(button, visual);

        button.ToolTip.ShouldBe("behavior default tooltip");
    }

    [Fact]
    public void Apply_CheckBoxIsCheckedTrueFromState_CoercesBoolToNullableBoolOnCheckBox()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "CheckBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "bool",
            Name = "IsChecked",
            Value = false
        });

        ComponentSave component = new ComponentSave { Name = "Controls/CheckBox", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Type = "bool",
            Name = "IsChecked",
            Value = true,
            SetsValue = true
        });
        component.States.Add(defaultState);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "CheckBoxBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        InteractiveGue visual = new InteractiveGue();
        visual.ElementSave = component;

        CheckBox checkBox = new CheckBox(visual);
        BehaviorFormsPropertyApplier.Apply(checkBox, visual);

        checkBox.IsChecked.ShouldBe(true);
    }

    [Fact]
    public void Apply_CheckBoxIsCheckedUnauthored_FallsBackToBehaviorDefaultFalse()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "CheckBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "bool",
            Name = "IsChecked",
            Value = false
        });

        ComponentSave component = new ComponentSave { Name = "Controls/CheckBox", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "CheckBoxBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        InteractiveGue visual = new InteractiveGue();
        visual.ElementSave = component;

        CheckBox checkBox = new CheckBox(visual);
        // Force a non-default starting value to verify Apply writes the declared default.
        checkBox.IsChecked = true;
        BehaviorFormsPropertyApplier.Apply(checkBox, visual);

        checkBox.IsChecked.ShouldBe(false);
    }

    [Fact]
    public void Apply_TextBoxAcceptsReturnTrue_AppliesToFormsControl()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "TextBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "bool",
            Name = "AcceptsReturn",
            Value = false
        });

        ComponentSave component = new ComponentSave { Name = "Controls/TextBox", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Type = "bool",
            Name = "AcceptsReturn",
            Value = true,
            SetsValue = true
        });
        component.States.Add(defaultState);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "TextBoxBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        // TextBox's parameterless ctor builds a default visual tree (TextInstance/CaretInstance
        // children) which TextBoxBase.ReactToVisualChanged requires. Attach the project component
        // to that visual so the applier can resolve the FormsProperty against state.
        TextBox textBox = new TextBox();
        textBox.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(textBox, textBox.Visual);

        textBox.AcceptsReturn.ShouldBe(true);
    }

    [Fact]
    public void Apply_TextBoxIsReadOnlyTrue_AppliesToFormsControl()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "TextBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "bool",
            Name = "IsReadOnly",
            Value = false
        });

        ComponentSave component = new ComponentSave { Name = "Controls/TextBox", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Type = "bool",
            Name = "IsReadOnly",
            Value = true,
            SetsValue = true
        });
        component.States.Add(defaultState);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "TextBoxBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        TextBox textBox = new TextBox();
        textBox.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(textBox, textBox.Visual);

        textBox.IsReadOnly.ShouldBe(true);
    }

    [Fact]
    public void Apply_TextBoxMaxLengthFromState_CoercesIntToNullableIntOnTextBox()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "TextBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "int",
            Name = "MaxLength"
        });

        ComponentSave component = new ComponentSave { Name = "Controls/TextBox", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Type = "int",
            Name = "MaxLength",
            Value = 50,
            SetsValue = true
        });
        component.States.Add(defaultState);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "TextBoxBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        TextBox textBox = new TextBox();
        textBox.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(textBox, textBox.Visual);

        textBox.MaxLength.ShouldBe(50);
    }

    [Fact]
    public void Apply_SliderMaximumFromState_AppliesToFormsControl()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "SliderBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "double",
            Name = "Maximum",
            Value = 100.0
        });

        ComponentSave component = new ComponentSave { Name = "Controls/Slider", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Type = "double",
            Name = "Maximum",
            Value = 250.0,
            SetsValue = true
        });
        component.States.Add(defaultState);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "SliderBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        Slider slider = new Slider();
        slider.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(slider, slider.Visual);

        slider.Maximum.ShouldBe(250.0);
    }

    [Fact]
    public void Apply_ParentScreenInstanceOverride_OverridesComponentDefault()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Type = "string", Name = "ToolTip" });

        // Component default ToolTip = "Default"
        ComponentSave component = new ComponentSave { Name = "Controls/ButtonStandard", BaseType = "Container" };
        StateSave componentDefault = new StateSave { Name = "Default", ParentContainer = component };
        componentDefault.Variables.Add(new VariableSave
        {
            Type = "string",
            Name = "ToolTip",
            Value = "Default",
            SetsValue = true
        });
        component.States.Add(componentDefault);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });

        // Screen with instance override "ButtonInstance.ToolTip" = "Overridden"
        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        StateSave screenDefault = new StateSave { Name = "Default", ParentContainer = screen };
        screenDefault.Variables.Add(new VariableSave
        {
            Type = "string",
            Name = "ButtonInstance.ToolTip",
            Value = "Overridden",
            SetsValue = true
        });
        screen.States.Add(screenDefault);

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Screens.Add(screen);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        // Live visual tree: screen GUE (ElementSave = screen), button GUE child whose
        // ElementSave = component, Name = "ButtonInstance", and ElementGueContainingThis
        // points to the screen GUE — same shape produced by ToGraphicalUiElement.
        InteractiveGue screenVisual = new InteractiveGue();
        screenVisual.ElementSave = screen;

        InteractiveGue buttonVisual = new InteractiveGue { Name = "ButtonInstance" };
        buttonVisual.ElementSave = component;
        buttonVisual.ElementGueContainingThis = screenVisual;

        Button button = new Button(buttonVisual);
        BehaviorFormsPropertyApplier.Apply(button, buttonVisual);

        button.ToolTip.ShouldBe("Overridden");
    }

    [Fact]
    public void Apply_ItemsControlOrientationFromBehaviorDefaultString_CoercesToNullableEnum()
    {
        // ItemsControl.Orientation is Orientation?, so this also exercises the
        // Nullable.GetUnderlyingType -> IsEnum path in the applier.
        BehaviorSave behavior = new BehaviorSave { Name = "ItemsControlBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "Orientation?",
            Name = "Orientation",
            Value = "Horizontal"
        });

        ComponentSave component = new ComponentSave { Name = "Controls/ItemsControl", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ItemsControlBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        ItemsControl itemsControl = new ItemsControl();
        itemsControl.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(itemsControl, itemsControl.Visual);

        itemsControl.Orientation.ShouldBe(Orientation.Horizontal);
    }

    [Fact]
    public void Apply_TextBoxTextWrappingFromBehaviorDefaultString_CoercesToEnum()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "TextBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "TextWrapping",
            Name = "TextWrapping",
            Value = "Wrap"
        });

        ComponentSave component = new ComponentSave { Name = "Controls/TextBox", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "TextBoxBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        TextBox textBox = new TextBox();
        textBox.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(textBox, textBox.Visual);

        textBox.TextWrapping.ShouldBe(TextWrapping.Wrap);
    }

    [Fact]
    public void Apply_ScrollViewerVisibilityFromBehaviorDefaultString_CoercesToEnum()
    {
        // Behavior declares the FormsProperty with a string default — this is what comes
        // out of the .behx serializer (<Value xsi:type="xsd:string">Visible</Value>). The
        // applier must Enum.Parse the string onto the FrameworkElement's enum property
        // rather than crashing in Convert.ChangeType.
        BehaviorSave behavior = new BehaviorSave { Name = "ScrollViewerBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "ScrollBarVisibility",
            Name = "VerticalScrollBarVisibility",
            Value = "Visible"
        });

        ComponentSave component = new ComponentSave { Name = "Controls/ScrollViewer", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ScrollViewerBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        ScrollViewer scrollViewer = new ScrollViewer();
        scrollViewer.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(scrollViewer, scrollViewer.Visual);

        scrollViewer.VerticalScrollBarVisibility.ShouldBe(ScrollBarVisibility.Visible);
    }

    [Fact]
    public void Apply_SplitterResizeBehaviorFromBehaviorDefaultString_CoercesToNullableEnum()
    {
        // Splitter.ResizeBehavior is ResizeBehavior?, so this exercises the
        // Nullable.GetUnderlyingType -> IsEnum path on a different enum than Orientation.
        BehaviorSave behavior = new BehaviorSave { Name = "SplitterBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "ResizeBehavior?",
            Name = "ResizeBehavior",
            Value = "Columns"
        });

        ComponentSave component = new ComponentSave { Name = "Controls/Splitter", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "SplitterBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        Splitter splitter = new Splitter();
        splitter.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(splitter, splitter.Visual);

        splitter.ResizeBehavior.ShouldBe(Gum.Forms.Controls.ResizeBehavior.Columns);
    }

    [Fact]
    public void Apply_WindowResizeModeFromBehaviorDefaultString_CoercesToEnum()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "WindowBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "ResizeMode",
            Name = "ResizeMode",
            Value = "NoResize"
        });

        ComponentSave component = new ComponentSave { Name = "Controls/Window", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "WindowBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        Window window = new Window();
        window.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(window, window.Visual);

        window.ResizeMode.ShouldBe(ResizeMode.NoResize);
    }

    [Fact]
    public void Apply_ScrollViewerVisibilityFromStateBoxedEnum_PreservesIsAssignableFromBranch()
    {
        // When the variable grid authors a state value, it stores the boxed enum (not a
        // string). The IsAssignableFrom branch must still win so we don't double-Parse.
        BehaviorSave behavior = new BehaviorSave { Name = "ScrollViewerBehavior" };
        behavior.FormsProperties.Add(new VariableSave
        {
            Type = "ScrollBarVisibility",
            Name = "VerticalScrollBarVisibility",
            Value = "Auto"
        });

        ComponentSave component = new ComponentSave { Name = "Controls/ScrollViewer", BaseType = "Container" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(new VariableSave
        {
            Type = "ScrollBarVisibility",
            Name = "VerticalScrollBarVisibility",
            Value = ScrollBarVisibility.Hidden,
            SetsValue = true
        });
        component.States.Add(defaultState);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ScrollViewerBehavior" });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;

        ScrollViewer scrollViewer = new ScrollViewer();
        scrollViewer.Visual.ElementSave = component;
        BehaviorFormsPropertyApplier.Apply(scrollViewer, scrollViewer.Visual);

        scrollViewer.VerticalScrollBarVisibility.ShouldBe(ScrollBarVisibility.Hidden);
    }

    [Fact]
    public void ContainingAssembly_IlLinkDescriptor_PreservesFormsControlsForTrimmedPublish()
    {
        // Pins the fix for #4115: Apply resolves formsControl.GetType().GetProperty(name)
        // reflectively, which the .NET trimmer can't see through, so a PublishTrimmed game
        // silently dropped Behavior-declared FormsProperties like Splitter.ResizeBehavior.
        // This embedded resource tells the trimmer to keep every Gum.Forms.Controls member.
        System.Reflection.Assembly assembly = typeof(FrameworkElement).Assembly;

        assembly.GetManifestResourceNames().ShouldContain("ILLink.Descriptors.xml");

        using System.IO.Stream stream = assembly.GetManifestResourceStream("ILLink.Descriptors.xml")!;
        using System.IO.StreamReader reader = new(stream);
        string descriptorXml = reader.ReadToEnd();

        descriptorXml.ShouldContain("Gum.Forms.Controls.*");
    }

    #region Component-typed FrameworkElementTemplate (#8477)

    [Fact]
    public void FromFile_ListBoxTemplateNamingAListBoxItemComponent_BuildsRowsFromThatComponent()
    {
        ListBox listBox = LoadListBoxWithTemplate("ItemRow", rowBaseType: "Controls/ListBoxItem");

        listBox.Items.Add("a");

        listBox.FrameworkElementTemplate.ShouldNotBeNull();
        listBox.ListBoxItems.Count.ShouldBe(1);
        listBox.ListBoxItems[0].Visual.ElementSave!.Name.ShouldBe("ItemRow");
    }

    [Fact]
    public void FromFile_ListBoxTemplateNamingAPlainComponent_WrapsItInAListBoxItem()
    {
        ListBox listBox = LoadListBoxWithTemplate("PlainRow", rowBaseType: "Container");

        listBox.Items.Add("a");

        listBox.ListBoxItems.Count.ShouldBe(1);
        listBox.ListBoxItems[0].ShouldBeOfType<ListBoxItem>();
        listBox.ListBoxItems[0].Visual.ElementSave!.Name.ShouldBe("PlainRow");
    }

    [Fact]
    public void FromFile_ListBoxTemplateNamingAMissingComponent_LeavesTheTemplateUnset()
    {
        ListBox listBox = LoadListBoxWithTemplate("Missing", rowBaseType: null);

        listBox.FrameworkElementTemplate.ShouldBeNull();
    }

    [Fact]
    public void FromFile_TemplateComponentRemovedBeforeARowIsCreated_FallsBackToADefaultRowAndWarns()
    {
        // A hot reload can delete the component after the template was set.
        ListBox listBox = LoadListBoxWithTemplate("ItemRow", rowBaseType: "Container");
        ObjectFinder.Self.GumProjectSave!.Components.RemoveAll(item => item.Name == "ItemRow");
        System.IO.TextWriter original = System.Console.Out;
        System.IO.StringWriter console = new System.IO.StringWriter();
        System.Console.SetOut(console);
        try
        {
            listBox.Items.Add("a");
        }
        finally
        {
            System.Console.SetOut(original);
        }

        listBox.ListBoxItems.Count.ShouldBe(1);
        listBox.ListBoxItems[0].Visual.ElementSave?.Name.ShouldNotBe("ItemRow");
        console.ToString().ShouldContain("ItemRow");
    }

    private static ListBox LoadListBoxWithTemplate(string rowName, string? rowBaseType)
    {
        string gumx = System.IO.Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        if (rowBaseType != null)
        {
            ComponentSave row = new ComponentSave { Name = rowName, BaseType = rowBaseType };
            row.States.Add(new StateSave { Name = "Default", ParentContainer = row });
            project.Components.Add(row);
        }

        ScreenSave screen = new ScreenSave { Name = "TemplateScreen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        screen.Instances.Add(new InstanceSave { Name = "ListBoxInstance", BaseType = "Controls/ListBox", ParentContainer = screen });
        defaultState.Variables.Add(new VariableSave
        {
            Name = "ListBoxInstance.FrameworkElementTemplate",
            Type = "Component",
            Value = rowName,
            SetsValue = true
        });
        project.Screens.Add(screen);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        GraphicalUiElement screenVisual = screen.ToGraphicalUiElement();
        return ((InteractiveGue)screenVisual.GetGraphicalUiElementByName("ListBoxInstance")!).FormsControlAsObject.ShouldBeOfType<ListBox>();
    }

    private static string LocateRepoRoot()
    {
        System.IO.DirectoryInfo? directory = new(System.AppContext.BaseDirectory);
        while (directory != null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "GumFull.sln")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new System.IO.FileNotFoundException("GumFull.sln not found above " + System.AppContext.BaseDirectory);
    }

    #endregion
}
