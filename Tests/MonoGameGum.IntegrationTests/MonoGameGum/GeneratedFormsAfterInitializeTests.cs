using Gum.Cli.Tests;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Shouldly;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// The checked-in Gum Forms FindByName code of <c>Tests/CodeGen_MonoGameForms_ByReference</c> (CI fails when it differs
/// from what <c>gumcli codegen</c> writes), used as a game uses it: its module initializer runs, then
/// <c>GumService.Initialize</c> loads the project, then the game makes generated screens and controls.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class GeneratedFormsAfterInitializeTests : BaseTestClass
{
    private static readonly string HarnessFolder = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "CodeGen_MonoGameForms_ByReference"));

    private static readonly Lazy<byte[]> CompiledHarness = new(CompileHarness);

    // The module initializer registers process-wide, and only a service that got to Initialize clears that again.
    private readonly Gum.ElementTypeRegistry _baseTypes = Gum.ElementTypeRegistry.Base.Snapshot();
    private readonly Dictionary<Type, Gum.Forms.VisualTemplate> _templates = new(FrameworkElement.DefaultFormsTemplates);

    public override void Dispose()
    {
        base.Dispose();
        Gum.ElementTypeRegistry.Base.Restore(_baseTypes);
        FrameworkElement.DefaultFormsTemplates.Clear();
        foreach ((Type type, Gum.Forms.VisualTemplate template) in _templates)
        {
            FrameworkElement.DefaultFormsTemplates[type] = template;
        }
    }

    [Fact]
    public void ModuleInitializerTemplates_SurviveInitialize()
    {
        using GeneratedGame game = new GeneratedGame();

        new Button().Visual.ElementSave.ShouldNotBeNull().Name.ShouldBe("Controls/ButtonStandard");

        FrameworkElement standard = game.Create("ButtonStandard");
        foreach (string name in new[] { "Background", "TextInstance" })
        {
            Get(standard, name).ShouldNotBeNull(name).ShouldBeSameAs(standard.Visual.GetGraphicalUiElementByName(name), name);
        }
    }

    [Fact]
    public void GeneratedScreen_NewOnRoot_FindsItsOwnInstances_AndDeepInstancesInheritItsContext()
    {
        using GeneratedGame game = new GeneratedGame();
        object viewModel = new object();

        FrameworkElement screen = game.Create("NestedInstancesScreen");
        screen.BindingContext = viewModel;
        Gum.GumService.Default.Root.Children.Add(screen.Visual);

        // The component beside it holds a same-named button that a plain search reaches first.
        FrameworkElement section = GetControl(screen, "Section");
        FrameworkElement own = GetControl(screen, "ButtonStandardIconInstance");
        FrameworkElement nested = GetControl(section, "ButtonStandardIconInstance");
        own.ShouldNotBeSameAs(nested);
        own.Visual.Parent.ShouldBeSameAs(Get(screen, "Outer").ShouldNotBeNull());
        nested.Visual.Parent.ShouldBeSameAs(section.Visual);

        nested.BindingContext.ShouldBeSameAs(viewModel);
        nested.Visual.BindingContext.ShouldBeSameAs(viewModel);

        FrameworkElement addedLater = game.Create("ButtonStandard");
        section.Visual.Children.Add(addedLater.Visual);
        addedLater.BindingContext.ShouldBeSameAs(viewModel);
    }

    [Fact]
    public void GeneratedComponent_MadeTwice_AreIndependent()
    {
        using GeneratedGame game = new GeneratedGame();

        FrameworkElement first = game.Create("ContainerOfFormsObjects");
        FrameworkElement second = game.Create("ContainerOfFormsObjects");

        FrameworkElement firstButton = GetControl(first, "ButtonStandardIconInstance");
        FrameworkElement secondButton = GetControl(second, "ButtonStandardIconInstance");
        first.Visual.ShouldNotBeSameAs(second.Visual);
        firstButton.ShouldNotBeSameAs(secondButton);
        firstButton.Visual.ShouldNotBeSameAs(secondButton.Visual);
        firstButton.Visual.Children.Intersect(secondButton.Visual.Children).ShouldBeEmpty();
        firstButton.IsVisible = false;
        secondButton.IsVisible.ShouldBeTrue();
    }

    // Generated classes are internal to the compiled assembly, so members are read by reflection.
    private static object? Get(object target, string property) => target.GetType().GetProperty(property)!.GetValue(target);

    private static FrameworkElement GetControl(object target, string property) =>
        Get(target, property).ShouldBeAssignableTo<FrameworkElement>().ShouldNotBeNull(property);

    private static byte[] CompileHarness()
    {
        IEnumerable<string> files = new[] { "Components", "Screens" }
            .SelectMany(folder => Directory.GetFiles(Path.Combine(HarnessFolder, folder), "*.cs", SearchOption.AllDirectories))
            .Append(Path.Combine(HarnessFolder, "StandardElements.Generated.cs"));
        CSharpCompilation compilation = CSharpCompilation.Create(
            "GeneratedFormsAfterInitialize",
            files.Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: file)),
            GeneratedCodeReferences.MonoGame,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using MemoryStream stream = new MemoryStream();
        EmitResult result = compilation.Emit(stream);
        result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.ToString()).Take(10).ShouldBeEmpty();
        return stream.ToArray();
    }

    // Uninitialize clears what the module initializer registered, and it runs once per loaded assembly, so each game
    // loads its own copy.
    private sealed class GeneratedGame : SharedGameLease
    {
        private readonly Assembly _generated;

        public GeneratedGame()
        {
            _generated = Assembly.Load(CompiledHarness.Value);
            RuntimeHelpers.RunModuleConstructor(_generated.ManifestModule.ModuleHandle);
            RunOneFrame();
        }

        protected override void OnInitialize() => Gum.GumService.Default.Initialize(
            Game, Path.Combine(HarnessFolder, "Content", "GumProject", "CodeGenTestProject.gumx"));

        public FrameworkElement Create(string className) =>
            (FrameworkElement)Activator.CreateInstance(_generated.GetTypes().Single(type => type.Name == className))!;

        protected override void OnDispose() => Gum.GumService.Default.Uninitialize();
    }
}
