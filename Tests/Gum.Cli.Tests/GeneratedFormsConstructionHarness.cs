using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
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
using System.Text;
using System.Text.RegularExpressions;

namespace Gum.Cli.Tests;

/// <summary>
/// Compiles the generated output of the Forms template (plus components derived from template
/// controls) and constructs the generated controls, so generated code that touches its children
/// before they exist, builds them in the wrong order, or creates a second Forms control on one
/// visual fails here rather than in a game. Gum Forms FullyInCode and legacy MonoGame FindByName.
/// </summary>
public abstract class GeneratedFormsConstructionHarness : BaseTestClass
{
    public const string CollectionName = "GeneratedFormsConstruction";

    private readonly SharedBuilds _sharedBuilds;

    // Where the last GenerateAndCompile wrote its project and generated code.
    protected string _generatedDirectory;

    protected GeneratedFormsConstructionHarness(SharedBuilds sharedBuilds)
    {
        _sharedBuilds = sharedBuilds;
        _generatedDirectory = TempDirectory;
    }

    /// <summary>
    /// The unedited template's generated and compiled output, built once per output library and shared by
    /// the tests that only construct from it. Generating and compiling takes ~2 s a test (#8169).
    /// </summary>
    public sealed class SharedBuilds : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "GumCliTests", "GeneratedFormsShared_" + Guid.NewGuid().ToString("N"));

        public Dictionary<(OutputLibrary, ObjectInstantiationType), (Assembly Assembly, string Directory)> Builds { get; } = new();

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    protected static string ChildNames(object visual) =>
        string.Join(",", ((IEnumerable)Get(visual, "Children")!).Cast<object>().Select(child => Get(child, "Name")));

    // A MenuItemSubmenuPopup shaped like the Retro95 one (the ScrollViewer structure on a Container), held
    // as an instance by another component.
    protected void AddSubmenuPopupHolder(GumProjectSave project)
    {
        string behaviorName = Gum.DataTypes.Behaviors.StandardFormsBehaviorNames.MenuItemSubmenuPopupBehaviorName;
        new Gum.DataTypes.Behaviors.BehaviorSave { Name = behaviorName, DefaultImplementation = "Controls/MenuItemSubmenuPopup" }
            .Save(Path.Combine(TempDirectory, "Behaviors", behaviorName + ".behx"));
        project.BehaviorReferences.Add(new Gum.DataTypes.Behaviors.BehaviorReference { Name = behaviorName });

        ComponentSave popup = project.Components.Single(item => item.Name == "Controls/ScrollViewer").Clone();
        popup.Name = "Controls/MenuItemSubmenuPopup";
        popup.Behaviors.Clear();
        popup.Behaviors.Add(new Gum.DataTypes.Behaviors.ElementBehaviorReference
        {
            BehaviorName = behaviorName,
        });
        project.Components.Add(popup);
        project.ComponentReferences.Add(new ElementReference { Name = popup.Name, ElementType = ElementType.Component });

        AddComponent(project, "Elements/SubmenuPopupHolder", "Container", ("PopupInstance", popup.Name));
    }

    protected static object Construct(Assembly generated, string typeName) =>
        Activator.CreateInstance(generated.GetTypes().Single(item => item.Name == typeName))!;

    // Generated classes are internal to the compiled assembly, so members are read by reflection.
    protected static object? Get(object? target, string path)
    {
        foreach (string name in path.Split('.'))
        {
            target = target!.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!.GetValue(target);
        }
        return target;
    }

    protected static object? Call(object target, string methodName, string argument) =>
        target.GetType().GetMethod(methodName, new[] { typeof(string) })!.Invoke(target, new object[] { argument });

    protected static ScreenSave AddScreen(GumProjectSave project, string name, string? baseType, (string Name, string BaseType) instance)
    {
        ScreenSave screen = new ScreenSave { Name = name, BaseType = baseType };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        ScreenSave? baseScreen = project.Screens.SingleOrDefault(item => item.Name == baseType);
        foreach (InstanceSave baseInstance in baseScreen?.Instances ?? new List<InstanceSave>())
        {
            screen.Instances.Add(new InstanceSave { Name = baseInstance.Name, BaseType = baseInstance.BaseType, DefinedByBase = true, ParentContainer = screen });
        }
        screen.Instances.Add(new InstanceSave { Name = instance.Name, BaseType = instance.BaseType, ParentContainer = screen });
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Screen });
        return screen;
    }

    // What GumService.Initialize does with a gumx before FindByName code builds from it.
    protected void LoadProjectForFindByName()
    {
        Type systemManagersType = MonoGameGum.GetType("RenderingLibrary.SystemManagers", throwOnError: true)!;
        systemManagersType.GetMethod("RegisterComponentRuntimeInstantiations", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(systemManagersType.GetProperty("Default")!.GetValue(null), new object[] { true });
        GumProjectSave project = GumProjectSave.Load(Path.Combine(_generatedDirectory, "MyProject.gumx"), out _)!;
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;
        Gum.Managers.StandardElementsManager.Self.RegisterExtendedDefaultStates();
        project.Initialize();
        MonoGameGum.GetType("Gum.Forms.FormsUtilities", throwOnError: true)!
            .GetMethod("RegisterFromFileFormRuntimeDefaults", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);
    }

    protected Assembly GenerateAndCompile(
        OutputLibrary outputLibrary = OutputLibrary.GumForms,
        ObjectInstantiationType instantiationType = ObjectInstantiationType.FullyInCode,
        bool obsoleteUseIsError = false,
        Action<GumProjectSave>? editProject = null,
        Action<CodeOutputProjectSettings>? editSettings = null,
        Action? afterCodegen = null,
        string? theme = null,
        bool freshAssembly = false)
    {
        // A test that runs the module initializer itself needs an assembly no earlier test has touched.
        bool shareable = !freshAssembly && !obsoleteUseIsError && editProject == null && editSettings == null
            && afterCodegen == null && theme == null;
        if (shareable && _sharedBuilds.Builds.TryGetValue((outputLibrary, instantiationType), out var shared))
        {
            _generatedDirectory = shared.Directory;
            InstallHeadlessRuntime();
            RemoveRegistrationsOutside(GumRuntimeAssemblies.Append(shared.Assembly).ToArray());
            RestoreRegistrations(shared.Assembly);
            return shared.Assembly;
        }

        _generatedDirectory = shareable
            ? Path.Combine(_sharedBuilds.Root, $"{outputLibrary}_{instantiationType}")
            : TempDirectory;
        Directory.CreateDirectory(_generatedDirectory);
        Generate(_generatedDirectory, outputLibrary, instantiationType, editProject, editSettings, theme);
        afterCodegen?.Invoke();

        Assembly generated = Compile(Directory.GetFiles(_generatedDirectory, "*.cs", SearchOption.AllDirectories), obsoleteUseIsError);
        if (shareable)
        {
            _sharedBuilds.Builds[(outputLibrary, instantiationType)] = (generated, _generatedDirectory);
        }
        InstallHeadlessRuntime();
        RemoveRegistrationsOutside(GumRuntimeAssemblies.Append(generated).ToArray());
        return generated;
    }

    protected void Generate(
        string directory,
        OutputLibrary outputLibrary,
        ObjectInstantiationType instantiationType,
        Action<GumProjectSave>? editProject,
        Action<CodeOutputProjectSettings>? editSettings = null,
        string? theme = null)
    {
        string gumxPath = Path.Combine(directory, "MyProject.gumx");
        if (theme == null)
        {
            new FormsTemplateCreator().Create(gumxPath);
            AddDerivedComponents(gumxPath, editProject);
        }
        else
        {
            string themeDirectory = FormsThemeLocator.CreateDefault(AppContext.BaseDirectory, Directory.GetCurrentDirectory())
                .FindThemeDirectory(theme).ShouldNotBeNull(theme);
            new FormsTemplateCreator().CreateFromTheme(gumxPath, themeDirectory);
        }
        File.WriteAllText(Path.Combine(directory, "MyGame.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>" +
            "<PackageReference Include=\"MonoGame.Framework.DesktopGL\" Version=\"3.8.4\" />" +
            "</ItemGroup></Project>");

        // codegen replaces settings without a CodeProjectRoot with auto-detected FindByName ones.
        CliTestHelper.Run("codegen-init", gumxPath).ExitCode.ShouldBe(0);
        CodeOutputProjectSettingsManager settingsManager = new CodeOutputProjectSettingsManager(
            new SilentLogger(), new FixedProjectDirectoryProvider(directory + Path.DirectorySeparatorChar));
        CodeOutputProjectSettings settings = settingsManager.CreateOrLoadSettingsForProject();
        settings.OutputLibrary = outputLibrary;
        settings.ObjectInstantiationType = instantiationType;
        editSettings?.Invoke(settings);
        settingsManager.WriteSettingsForProject(settings);

        CliTestHelper codegen = CliTestHelper.Run("codegen", gumxPath);
        codegen.ExitCode.ShouldBe(0, codegen.StandardError + codegen.StandardOutput);
    }

    // Each derived component adds a child and overrides a default at both levels. Every base child is
    // also stored on the derived level as a DefinedByBase instance, as the tool saves it.
    protected static void AddDerivedComponents(string gumxPath, Action<GumProjectSave>? editProject)
    {
        GumProjectSave project = GumProjectSave.Load(gumxPath, out _)!;
        foreach (string baseName in new[] { "Controls/ButtonClose", "Controls/TextBox", "Controls/Window" })
        {
            ComponentSave component = AddComponent(project, baseName + "Derived", baseName, ("Extra", "Container"));
            Set(component, "Width", 150f);
            Set(component, "Extra.Width", 17f);
        }

        ComponentSave derivedButton = project.Components.Single(item => item.Name == "Controls/ButtonCloseDerived");
        Set(derivedButton, "FocusedIndicator.Visible", true);

        // Third level over a Forms control.
        ComponentSave thirdLevel = AddComponent(project, "Controls/ButtonCloseThirdLevel", "Controls/ButtonCloseDerived", ("ThirdExtra", "Container"));
        Set(thirdLevel, "Width", 200f);
        Set(thirdLevel, "Extra.Width", 33f);

        // A chain with no Forms behavior.
        AddComponent(project, "Elements/ChainA", "Container", ("AChild", "Container"));
        ComponentSave chainB = AddComponent(project, "Elements/ChainB", "Elements/ChainA", ("BChild", "Container"));
        Set(chainB, "AChild.Width", 5f);
        ComponentSave chainC = AddComponent(project, "Elements/ChainC", "Elements/ChainB", ("CChild", "Container"));
        Set(chainC, "BChild.Width", 6f);

        // A derived level that moves a base child under its own child.
        ComponentSave reparent = AddComponent(project, "Elements/ChainReparent", "Elements/ChainB", ("Holder", "Container"));
        reparent.DefaultState!.Variables.Add(new VariableSave { Name = "BChild.Parent", Type = "string", Value = "Holder", SetsValue = true });

        editProject?.Invoke(project);

        project.Save(gumxPath, saveElements: true);
    }

    protected static ComponentSave AddComponent(GumProjectSave project, string name, string baseType, (string Name, string BaseType) instance)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        ComponentSave? baseComponent = project.Components.SingleOrDefault(item => item.Name == baseType);
        foreach (InstanceSave baseInstance in baseComponent?.Instances ?? new List<InstanceSave>())
        {
            component.Instances.Add(new InstanceSave { Name = baseInstance.Name, BaseType = baseInstance.BaseType, DefinedByBase = true, ParentContainer = component });
        }
        component.Instances.Add(new InstanceSave { Name = instance.Name, BaseType = instance.BaseType, ParentContainer = component });
        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Component });
        return component;
    }

    protected static void Set(ComponentSave component, string name, object value) =>
        component.DefaultState!.Variables.Add(new VariableSave
        {
            Name = name,
            Type = value is bool ? "bool" : "float",
            Value = value,
            SetsValue = true,
        });

    protected static void InstallHeadlessRuntime()
    {
        // Gum.Cli.Tests also loads RaylibGum and the Forms placeholders, so the MonoGame runtime is reached by name.
        Type systemManagersType = MonoGameGum.GetType("RenderingLibrary.SystemManagers", throwOnError: true)!;
        PropertyInfo defaultProperty = systemManagersType.GetProperty("Default", BindingFlags.Public | BindingFlags.Static)!;
        if (defaultProperty.GetValue(null) == null)
        {
            object systemManagers = Activator.CreateInstance(systemManagersType)!;
            systemManagersType.GetProperty("Renderer")!.SetValue(systemManagers,
                Activator.CreateInstance(MonoGameGum.GetType("RenderingLibrary.Graphics.Renderer", throwOnError: true)!));
            defaultProperty.SetValue(null, systemManagers);
        }

        // The default shape renderables, which need no renderer. A GumService.Uninitialize run by an earlier
        // in-process command cleared them, and GumService.Initialize registers them again the same way.
        foreach (MethodInfo register in MonoGameGum.GetTypes().Where(type => type.Namespace == "Gum.Renderables")
            .Select(type => type.GetMethod("RegisterRuntimeTypes", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes))
            .OfType<MethodInfo>())
        {
            register.Invoke(null, null);
        }

        // The hooks SystemManagers.Initialize installs, minus the graphics device. Other tests in this
        // process may have left another runtime's hooks installed.
        Type customSetProperty = MonoGameGum.GetTypes().Single(item => item.Name == "CustomSetPropertyOnRenderable");
        Type renderableCreator = MonoGameGum.GetType("Gum.Renderables.RenderableCreator", throwOnError: true)!;
        Install(typeof(global::Gum.Wireframe.GraphicalUiElement), "SetPropertyOnRenderable", customSetProperty, "SetPropertyOnRenderable");
        Install(typeof(global::Gum.Wireframe.GraphicalUiElement), "UpdateFontFromProperties", customSetProperty, "UpdateToFontValues");
        Install(typeof(global::GumRuntime.ElementSaveExtensions), "CustomCreateGraphicalComponentFunc", renderableCreator, "HandleCreateGraphicalComponent");
        global::RenderingLibrary.Content.LoaderManager.Self.ContentLoader = (global::RenderingLibrary.Content.IContentLoader)
            Activator.CreateInstance(MonoGameGum.GetType("RenderingLibrary.Content.ContentLoader", throwOnError: true)!)!;
        // Initialize turns off the debug boundary of a Text renderable the factory creates (TextRuntime turns off its own).
        MonoGameGum.GetType("RenderingLibrary.Graphics.Text", throwOnError: true)!
            .GetProperty("RenderBoundaryDefault", BindingFlags.Public | BindingFlags.Static)!.SetValue(null, false);

        // The template's sprites point at a texture the headless run cannot load. An in-process gumcli
        // command that ran SystemManagers.Initialize earlier leaves this at ThrowException; BaseTestClass restores it.
        global::Gum.Wireframe.GraphicalUiElement.MissingFileBehavior = global::Gum.Wireframe.MissingFileBehavior.ConsumeSilently;

        // No project loaded: generated code then skips the standard-element lookups, which need a renderer.
        Gum.Managers.ObjectFinder.Self.GumProjectSave = null;
    }

    protected static Assembly GumCommon => Assembly.Load("GumCommon");

    protected static Assembly MonoGameGum => Assembly.Load("MonoGameGum");

    protected static Assembly Compile(IEnumerable<string> paths, bool obsoleteUseIsError)
    {
        CSharpParseOptions parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        List<SyntaxTree> trees = paths
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), parseOptions, path))
            .ToList();

        // Only the framework and the MonoGame runtime: RaylibGum and the Forms placeholders declare the same type names.
        string frameworkDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        HashSet<string> referencePaths = new HashSet<string>(
            Directory.GetFiles(frameworkDirectory, "*.dll").Where(IsManagedAssembly),
            StringComparer.OrdinalIgnoreCase)
        {
            GumCommon.Location,
            MonoGameGum.Location,
            Assembly.Load("MonoGame.Framework").Location,
        };

        CSharpCompilation compilation = CSharpCompilation.Create(
            "FullyInCodeGenerated_" + Guid.NewGuid().ToString("N"),
            trees,
            referencePaths.Where(File.Exists).Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Annotations,
                specificDiagnosticOptions: obsoleteUseIsError
                    ? new Dictionary<string, ReportDiagnostic> { ["CS0618"] = ReportDiagnostic.Error }
                    : null));

        using MemoryStream stream = new MemoryStream();
        EmitResult result = compilation.Emit(stream);
        result.Diagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.ToString())
            .Take(10)
            .ShouldBeEmpty();

        return Assembly.Load(stream.ToArray());
    }

    protected static void Install(Type owner, string memberName, Type source, string methodName)
    {
        MethodInfo method = source.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!;
        FieldInfo? field = owner.GetField(memberName, BindingFlags.Public | BindingFlags.Static);
        if (field != null)
        {
            field.SetValue(null, Delegate.CreateDelegate(field.FieldType, method));
            return;
        }
        PropertyInfo property = owner.GetProperty(memberName, BindingFlags.Public | BindingFlags.Static)!;
        property.SetValue(null, Delegate.CreateDelegate(property.PropertyType, method));
    }

    protected static bool IsManagedAssembly(string path)
    {
        try
        {
            AssemblyName.GetAssemblyName(path);
            return true;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    protected class SilentLogger : ICodeGenLogger
    {
        public void PrintOutput(string message) { }

        public void PrintError(string message) { }
    }

    // Generates the project, then compares each element the filter picks at its default state and after each of its
    // category states. Every case runs: generating and compiling dominates, so each case costs little.
    protected List<string> CompareElementsWithByName(OutputLibrary outputLibrary, Action<GumProjectSave> editProject,
        Func<ElementSave, bool> includeElement)
    {
        List<string> differences = new List<string>();
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: editProject);
            LoadProjectForFindByName();
            List<ElementSave> elements = ObjectFinder.Self.GumProjectSave!.Components.Cast<ElementSave>()
                .Concat(ObjectFinder.Self.GumProjectSave.Screens).Where(includeElement).ToList();
            elements.ShouldNotBeEmpty();
            foreach (ElementSave element in elements)
            {
                List<(string? Category, string? State)> cases = new List<(string?, string?)> { (null, null) };
                cases.AddRange(element.Categories.SelectMany(category => category.States.Select(state => ((string?)category.Name, (string?)state.Name))));
                foreach ((string? category, string? state) in cases)
                {
                    differences.AddRange(CompareElementWithByName(generated, outputLibrary, element,
                        state == null ? Array.Empty<(string, string)>() : new[] { (category!, state) }));
                }
            }
        });
        return differences;
    }

    // Compares the element after applying the category states in order, starting from its default state.
    protected static List<string> CompareElementWithByName(Assembly generated, OutputLibrary outputLibrary, ElementSave element,
        params (string Category, string State)[] states)
    {
        string label = element.Name + string.Concat(states.Select(item => $"[{item.Category}.{item.State}]"));
        string typeName = element.Name.Substring(element.Name.LastIndexOf('/') + 1) + (outputLibrary == OutputLibrary.GumForms ? "" : "Runtime");
        List<Type> matches = generated.GetTypes().Where(item => item.Name == typeName && !item.IsNested).ToList();
        if (matches.Count != 1)
        {
            return new List<string> { $"{label}: {matches.Count} generated types named {typeName}" };
        }

        GraphicalUiElement fullyInCode;
        GraphicalUiElement byName;
        try
        {
            ConstructorInfo constructor = matches[0].GetConstructors().First(item => item.GetParameters().All(parameter => parameter.IsOptional));
            object generatedObject = constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
            fullyInCode = RootVisual(generatedObject);
            byName = BuildByNameWithoutGeneratedClasses(generated, element.Name);
            foreach ((string category, string state) in states)
            {
                // The generated side goes through the generated state property, so its emitted switch is what runs;
                // GraphicalUiElement.ApplyState would apply the loaded StateSave and test nothing generated.
                string? missing = SetGeneratedState(generatedObject, category, state);
                if (missing != null)
                {
                    return new List<string> { $"{label}: {missing}" };
                }
                byName.ApplyState(category, state);
            }
        }
        catch (Exception exception)
        {
            Exception inner = exception is TargetInvocationException { InnerException: not null } ? exception.InnerException! : exception;
            return new List<string> { $"{label}: build throws {inner.GetType().Name} {inner.Message}" };
        }
        fullyInCode.UpdateLayout();
        byName.UpdateLayout();

        List<string> differences = new List<string>();
        CompareTrees(label, byName, fullyInCode, differences, isRoot: true);
        return differences;
    }

    // Sets the generated <Category>State property, declared on the Gum Forms class or the legacy runtime, to the
    // state. Returns why it could not, or null.
    protected static string? SetGeneratedState(object generatedObject, string category, string state)
    {
        string propertyName = category + "State";
        PropertyInfo? property = null;
        for (Type? type = generatedObject.GetType(); type != null && property == null; type = type.BaseType)
        {
            property = type.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        }
        // The property is typed Category? (null until a state is set).
        Type? enumType = property == null ? null : Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (property == null || !property.CanWrite || enumType?.IsEnum != true)
        {
            return $"no generated settable enum property {propertyName}";
        }
        string? member = Enum.GetNames(enumType).FirstOrDefault(item => item == state || item == state.Replace(" ", "_"));
        if (member == null)
        {
            return $"{enumType.Name} has no member for state {state}";
        }
        property.SetValue(generatedObject, Enum.Parse(enumType, member));
        return null;
    }

    protected static void CompareTrees(string label, GraphicalUiElement expected, GraphicalUiElement actual, List<string> differences, bool isRoot)
    {
        Dictionary<string, string> expectedValues = SnapshotValues(expected);
        Dictionary<string, string> actualValues = SnapshotValues(actual);
        foreach (string key in expectedValues.Keys.Except(actualValues.Keys).Concat(actualValues.Keys.Except(expectedValues.Keys)).ToList())
        {
            expectedValues.Remove(key);
            actualValues.Remove(key);
        }
        differences.AddRange(FindSnapshotDifferences(label, expectedValues, actualValues,
            isRoot ? expected.Categories.Keys : Array.Empty<string>()));
        List<GraphicalUiElement> expectedChildren = expected.Children.OfType<GraphicalUiElement>().ToList();
        List<GraphicalUiElement> actualChildren = actual.Children.OfType<GraphicalUiElement>().ToList();
        string expectedNames = string.Join(",", expectedChildren.Select(item => item.Name));
        string actualNames = string.Join(",", actualChildren.Select(item => item.Name));
        if (expectedNames != actualNames)
        {
            differences.Add($"{label} children: by-name={expectedNames} generated={actualNames}");
            return;
        }
        for (int i = 0; i < expectedChildren.Count; i++)
        {
            CompareTrees(label + "/" + expectedChildren[i].Name, expectedChildren[i], actualChildren[i], differences, isRoot: false);
        }
    }

    protected static void AddCategory(ElementSave element, string name, params (string State, (string Name, string Type, object Value)[] Values)[] states)
    {
        StateSaveCategory category = new StateSaveCategory { Name = name };
        foreach ((string stateName, (string Name, string Type, object Value)[] values) in states)
        {
            StateSave state = new StateSave { Name = stateName, ParentContainer = element };
            foreach ((string variableName, string type, object value) in values)
            {
                state.Variables.Add(new VariableSave { Name = variableName, Type = type, Value = value, SetsValue = true });
            }
            category.States.Add(state);
        }
        element.Categories.Add(category);
    }

    protected static void SetValue(ElementSave element, string name, string type, object value) =>
        element.DefaultState!.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    // Name, layout, text and color of every instance, down the hierarchy.
    protected static string DescribeTree(global::Gum.Wireframe.GraphicalUiElement visual, int depth = 0)
    {
        StringBuilder text = new StringBuilder();
        // The root of a loaded element carries the element name; a generated root has none.
        text.Append(' ', depth * 2).Append(depth == 0 ? "(root)" : visual.Name).Append(": ")
            .Append(visual.X).Append(',').Append(visual.Y).Append(' ').Append(visual.Width).Append('x').Append(visual.Height);
        foreach (string property in new[] { "Text", "Red", "Green", "Blue" })
        {
            PropertyInfo? info = visual.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
            if (info != null && info.DeclaringType != typeof(global::Gum.Wireframe.GraphicalUiElement))
            {
                text.Append(' ').Append(property).Append('=').Append(info.GetValue(visual));
            }
        }
        text.AppendLine();
        foreach (global::Gum.Wireframe.GraphicalUiElement child in visual.Children.Cast<global::Gum.Wireframe.GraphicalUiElement>())
        {
            text.Append(DescribeTree(child, depth + 1));
        }
        return text.ToString();
    }

    protected static global::Gum.Wireframe.GraphicalUiElement BuildByReference(string elementName)
    {
        ElementSave element = Gum.Managers.ObjectFinder.Self.GetElementSave(elementName)!;
        object systemManagers = MonoGameGum.GetType("RenderingLibrary.SystemManagers", throwOnError: true)!
            .GetProperty("Default")!.GetValue(null)!;
        return global::GumRuntime.ElementSaveExtensions.ToGraphicalUiElement(
            element, (global::RenderingLibrary.ISystemManagers)systemManagers, addToManagers: false);
    }

    protected static Type TypeNamed(Assembly generated, string name) => generated.GetTypes().Single(item => item.Name == name);

    protected static GraphicalUiElement Child(GraphicalUiElement visual, string name) => visual.GetGraphicalUiElementByName(name)!;

    // Only Gum.Expressions resolves a row reading AbsoluteWidth.
    protected static void WithGumExpressions(Action test)
    {
        var previousEvaluator = global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpression;
        var previousAllBranches = global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpressionAllBranches;
        try
        {
            global::Gum.Expressions.GumExpressionService.Initialize();
            test();
        }
        finally
        {
            global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpression = previousEvaluator;
            global::GumRuntime.ElementSaveExtensions.CustomEvaluateExpressionAllBranches = previousAllBranches;
        }
    }

    // A by-name build through SetGraphicalUiElement, with no generated class standing in for any element.
    protected static GraphicalUiElement BuildByNameWithoutGeneratedClasses(Assembly generated, string elementName)
    {
        RemoveRegistrationsOutsideGumRuntime();
        // A generated type registered before the project loaded kept the Forms runtime types from registering
        // (they do not overwrite), so register them now, as a game without generated code has them.
        MonoGameGum.GetType("Gum.Forms.FormsUtilities", throwOnError: true)!
            .GetMethod("RegisterFromFileFormRuntimeDefaults", BindingFlags.Public | BindingFlags.Static)!
            .Invoke(null, null);
        GraphicalUiElement byName = BuildByReference(elementName);
        foreach (GraphicalUiElement visual in new[] { byName }.Concat(byName.ContainedElements))
        {
            GumRuntimeAssemblies.ShouldContain(visual.GetType().Assembly, visual.Name);
        }
        return byName;
    }

    protected static Assembly[] GumRuntimeAssemblies => new[] { typeof(GraphicalUiElement).Assembly, MonoGameGum };

    // A type or factory registered by any generated assembly (this test's or an earlier test's; a factory is its
    // RegisterRuntimeType template, which picks the root runtime itself) or by a test lambda would run generated or test
    // code in place of the by-name build, so only the runtime's own registrations stay. A factory wins over a type.
    protected static void RemoveRegistrationsOutsideGumRuntime() => RemoveRegistrationsOutside(GumRuntimeAssemblies);

    // Registrations removed from each generated assembly. A shared build's module initializer runs once, so reusing
    // the build puts its registrations back (RestoreRegistrations).
    private static readonly Dictionary<Assembly, List<(string Name, Type? Type, Func<GraphicalUiElement>? Factory)>> RemovedRegistrations = new();

    // GenerateAndCompile keeps only the runtime's and its own assembly's registrations: an earlier test's generated
    // type registered first would otherwise win (registrations do not overwrite), so a result would depend on test order.
    private static void RemoveRegistrationsOutside(Assembly[] kept)
    {
        (Dictionary<string, Type> types, Dictionary<string, Func<GraphicalUiElement>> factories) = BaseRegistry();
        foreach (KeyValuePair<string, Type> pair in types.Where(pair => !kept.Contains(pair.Value.Assembly)))
        {
            RecordRemoved(pair.Value.Assembly, (pair.Key, pair.Value, null));
        }
        global::GumRuntime.ElementSaveExtensions.UnregisterGueInstantiationTypes(type => !kept.Contains(type.Assembly));
        foreach (KeyValuePair<string, Func<GraphicalUiElement>> pair in factories
            .Where(pair => !kept.Contains(pair.Value.Method.DeclaringType!.Assembly)).ToList())
        {
            RecordRemoved(pair.Value.Method.DeclaringType!.Assembly, (pair.Key, null, pair.Value));
            factories.Remove(pair.Key);
        }
    }

    private static void RecordRemoved(Assembly owner, (string Name, Type? Type, Func<GraphicalUiElement>? Factory) registration)
    {
        if (!RemovedRegistrations.TryGetValue(owner, out var removed))
        {
            RemovedRegistrations[owner] = removed = new();
        }
        removed.Add(registration);
    }

    private static void RestoreRegistrations(Assembly generated)
    {
        if (!RemovedRegistrations.Remove(generated, out var removed))
        {
            return;
        }
        Type registryType = typeof(GraphicalUiElement).Assembly.GetType("Gum.ElementTypeRegistry", throwOnError: true)!;
        object registry = registryType.GetProperty("Base", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        MethodInfo setFunc = registryType.GetMethod("SetFunc", BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach ((string name, Type? type, Func<GraphicalUiElement>? factory) in removed)
        {
            if (type != null)
            {
                global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType(name, type);
            }
            else
            {
                setFunc.Invoke(registry, new object[] { name, factory! });
            }
        }
    }

    private static (Dictionary<string, Type> Types, Dictionary<string, Func<GraphicalUiElement>> Factories) BaseRegistry()
    {
        Type registryType = typeof(GraphicalUiElement).Assembly.GetType("Gum.ElementTypeRegistry", throwOnError: true)!;
        object registry = registryType.GetProperty("Base", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        return ((Dictionary<string, Type>)registryType.GetField("_types", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(registry)!,
            (Dictionary<string, Func<GraphicalUiElement>>)registryType.GetField("_funcs", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(registry)!);
    }

    // Legacy runtime classes take only optional arguments (fullInstantiation, tryCreateFormsObject).
    protected static object ConstructWithDefaults(Assembly generated, string typeName)
    {
        ConstructorInfo constructor = TypeNamed(generated, typeName).GetConstructors()
            .First(item => item.GetParameters().All(parameter => parameter.IsOptional));
        return constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
    }

    protected static GraphicalUiElement RootVisual(object built) =>
        built as GraphicalUiElement ?? (GraphicalUiElement)Get(built, "Visual")!;

    protected static IEnumerable<string> FindSnapshotDifferences(string label, Dictionary<string, string> expected,
        Dictionary<string, string> actual, IEnumerable<string> categoryNames)
    {
        // A by-name build exposes no category-state property, so the generated class's unset one (e.g. Label's
        // TextCategoryState, null until a state is picked) has nothing to compare against.
        HashSet<string> unsetCategoryStates = categoryNames.Select(name => name + "State")
            .Where(key => !expected.ContainsKey(key) && actual.GetValueOrDefault(key) == "null")
            .ToHashSet();
        return expected.Keys.Union(actual.Keys)
            .Where(key => !unsetCategoryStates.Contains(key))
            .Where(key => expected.GetValueOrDefault(key) != actual.GetValueOrDefault(key))
            .Select(key => $"{label}.{key}: by-name={expected.GetValueOrDefault(key)} generated={actual.GetValueOrDefault(key)}");
    }

    // Every readable value-typed or string property of the runtime, its renderable and the renderable's children.
    protected static Dictionary<string, string> SnapshotValues(GraphicalUiElement visual)
    {
        var values = new Dictionary<string, string>();
        AddValues(visual, "", values);
        if (visual.RenderableComponent is global::RenderingLibrary.Graphics.IRenderableIpso renderable)
        {
            AddValues(renderable, "R.", values);
            int index = 0;
            foreach (global::RenderingLibrary.Graphics.IRenderableIpso child in renderable.Children)
            {
                AddValues(child, $"R.C{index++}.", values);
            }
        }
        return values;
    }

    protected static void AddValues(object target, string prefix, Dictionary<string, string> values)
    {
        foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            Type type = property.PropertyType;
            if (!property.CanRead || property.GetIndexParameters().Length > 0 || !(type.IsValueType || type == typeof(string)))
            {
                continue;
            }
            string value;
            try
            {
                value = property.GetValue(target)?.ToString() ?? "null";
            }
            catch (TargetInvocationException exception)
            {
                value = "throws " + exception.InnerException?.GetType().Name;
            }
            values[prefix + property.Name] = value;
        }
    }
}

/// <summary>
/// Every class deriving from <see cref="GeneratedFormsConstructionHarness"/> joins this collection, so the unedited
/// template builds in <see cref="GeneratedFormsConstructionHarness.SharedBuilds"/> are compiled once for all of them.
/// </summary>
[CollectionDefinition(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedFormsConstructionCollection : ICollectionFixture<GeneratedFormsConstructionHarness.SharedBuilds>
{
}
