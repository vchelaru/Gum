using System;
using System.Linq;
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using GumPreview;
using GumRuntime;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using NativeAotSmoke.Harness;
using RenderingLibrary;

// End-to-end check for issue #4105 (RegisterRuntimeTypesThroughReflection scanned every loaded
// assembly via unguarded reflection, crashing GumService.Initialize under Native AOT when it
// touched trimmed framework metadata), issue #4180 (GumProjectSave.Load's JSON path, added for
// the Native AOT XmlSerializer crash in #4170/#4171, had never been proven under a real AOT
// publish - every prior check ran via `dotnet test`, which is always JIT), and issue #4706's
// Forms-under-AOT spike (RegisterFromFileFormRuntimeDefaults maps a project component to its
// DefaultFromFile*Runtime wrapper, which then applies Behavior-declared FormsProperties onto the
// live FrameworkElement via formsControl.GetType().GetProperty(name) - the same reflection shape
// #4115 fixed for PublishTrimmed, but never proven
// under a real Native AOT publish). All of these failure modes only a real
// `dotnet publish -p:PublishAot=true` reproduces. This harness drives Gum's real Initialize
// pipeline - real GraphicsDevice, loading a real .gumj project and its referenced standard
// elements - end to end, so a future regression anywhere in that path is caught automatically
// instead of waiting for another user report. The CI job forces software GL (Mesa llvmpipe) since
// the runners have no GPU. Exit code is the assertion.

try
{
    UnattendedWindow.KeepInBackground();
    bool isGumxRun = args.Contains("gumx");
    using SmokeGame game = new SmokeGame(isGumxRun ? "XmlProject/XmlProject.gumx" : "GumProject/GumProject.gumj");
    game.RunOneFrame();

    Console.WriteLine($"[native-aot-smoke] Adapter = {game.GraphicsDevice.Adapter.Description}");

    GumProjectSave? loadedProject = game.LoadedProject;
    if (loadedProject == null)
    {
        throw new InvalidOperationException("GumService.Initialize did not return a loaded project.");
    }

    if (isGumxRun)
    {
        TrimChecks.RunGumx(loadedProject);
        TrimChecks.Run();
        Console.WriteLine("[native-aot-smoke] PASS: a PublishTrimmed build loaded a .gumx project.");
        return 0;
    }
    TrimChecks.Run();
    TrimChecks.RunNativeAot();
    if (loadedProject.StandardElements.Count != 8)
    {
        throw new InvalidOperationException(
            $"Expected 8 standard elements from the JSON project, found {loadedProject.StandardElements.Count}.");
    }

    // Issue #4318: the component is only ever built through the ElementSave -> registered-type
    // path, so this fails if the trimmer stops preserving TrimmedComponentRuntime's (bool, bool)
    // constructor. Under the bug it threw MissingMethodException here.
    ComponentSave? component = loadedProject.Components.FirstOrDefault(item => item.Name == "TrimmedComponent");
    if (component == null)
    {
        throw new InvalidOperationException("The JSON project did not contain the TrimmedComponent component.");
    }

    GraphicalUiElement componentVisual = component.ToGraphicalUiElement(
        SystemManagers.Default, addToManagers: false);
    if (componentVisual is not TrimmedComponentRuntime)
    {
        throw new InvalidOperationException(
            $"Expected TrimmedComponent to be built as {nameof(TrimmedComponentRuntime)}, " +
            $"got {componentVisual.GetType().Name}.");
    }

    Texture2D texture = new Texture2D(game.GraphicsDevice, 4, 4);
    Color[] data = new Color[16];
    Array.Fill(data, Color.CornflowerBlue);
    texture.SetData(data);

    // Issue #4706: prove RegisterFromFileFormRuntimeDefaults' Button mapping, and
    // BehaviorFormsPropertyApplier's reflective formsControl.GetType().GetProperty(name), survive
    // a real Native AOT publish - not just the mocked-project unit tests that already cover this
    // shape under `dotnet test` (always JIT). No content files needed: this mirrors how a real
    // project's authored component + behavior look once GumProjectSave.Load has deserialized them.
    // The Button instance is nested under a Screen (not built as a bare root component) because
    // ElementSaveExtensions.NotifyFormsControlsOfInitialStateApplied only re-syncs a built
    // element's *children*, not the element passed in itself - see MonoGameGum.Tests'
    // RegisterFromFileFormRuntimeDefaultsTests for the same shape proven under JIT, and issue #4720
    // for the separate (non-AOT-specific) gap building a Forms-behavior component as the root.
    BehaviorSave buttonBehavior = new BehaviorSave { Name = StandardFormsBehaviorNames.ButtonBehaviorName };
    buttonBehavior.FormsProperties.Add(new VariableSave { Type = "string", Name = "ToolTip" });

    ComponentSave buttonComponent = new ComponentSave { Name = "AotButtonComponent" };
    StateSave buttonDefaultState = new StateSave
    {
        Name = "Default",
        ParentContainer = buttonComponent
    };
    buttonDefaultState.Variables.Add(new VariableSave
    {
        Type = "string",
        Name = "ToolTip",
        Value = "Click me",
        SetsValue = true
    });
    buttonComponent.States.Add(buttonDefaultState);
    buttonComponent.Behaviors.Add(new ElementBehaviorReference { BehaviorName = buttonBehavior.Name });

    ScreenSave buttonScreen = new ScreenSave { Name = "AotButtonScreen" };
    InstanceSave buttonInstance = new InstanceSave
    {
        Name = "ButtonInstance",
        BaseType = buttonComponent.Name,
        ParentContainer = buttonScreen
    };
    buttonScreen.Instances.Add(buttonInstance);
    buttonScreen.States.Add(new StateSave { Name = "Default", ParentContainer = buttonScreen });

    loadedProject.Components.Add(buttonComponent);
    loadedProject.Behaviors.Add(buttonBehavior);
    loadedProject.Screens.Add(buttonScreen);
    FormsUtilities.RegisterFromFileFormRuntimeDefaults();

    GraphicalUiElement buttonScreenVisual = buttonScreen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
    InteractiveGue? interactiveButtonVisual = buttonScreenVisual.Children.OfType<InteractiveGue>().FirstOrDefault();
    if (interactiveButtonVisual == null)
    {
        throw new InvalidOperationException(
            "Expected the screen's ButtonInstance child to build an InteractiveGue, but no InteractiveGue " +
            $"child was found among {buttonScreenVisual.Children.Count} child/children.");
    }
    if (interactiveButtonVisual.FormsControlAsObject is not Button button)
    {
        throw new InvalidOperationException(
            "RegisterFromFileFormRuntimeDefaults did not wire a Button onto the component - " +
            $"FormsControlAsObject was {interactiveButtonVisual.FormsControlAsObject?.GetType().Name ?? "null"}.");
    }
    if (button.ToolTip is not "Click me")
    {
        throw new InvalidOperationException(
            "BehaviorFormsPropertyApplier did not apply the authored ToolTip onto the Button under " +
            $"Native AOT - expected \"Click me\", got {(button.ToolTip == null ? "null" : $"\"{button.ToolTip}\"")}. " +
            "The trimmer likely removed Button.ToolTip's property metadata that GetProperty(\"ToolTip\") needs.");
    }

    // Variable references under Native AOT (ADR 0022, #5922). This harness does not reference
    // Gum.Expressions, so rows read plain variable paths through the fallback evaluator, which is
    // what an AOT game gets. The rows are written in reverse dependency order, and the live
    // re-evaluation that follows SetProperty has to reach the whole chain.
    ComponentSave referenceComponent = new ComponentSave { Name = "AotReferenceComponent", BaseType = "Container" };
    StateSave referenceDefaultState = new StateSave { Name = "Default", ParentContainer = referenceComponent };
    foreach ((string variableName, float variableValue) in new[] { ("Progress", 3f), ("X", 0f), ("Y", 0f) })
    {
        referenceDefaultState.Variables.Add(new VariableSave
        {
            Name = variableName,
            Type = "float",
            Value = variableValue,
            SetsValue = true
        });
    }
    VariableListSave<string> referenceRows = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
    referenceRows.Value.Add("X = Y");
    referenceRows.Value.Add("Y = Progress");
    referenceDefaultState.VariableLists.Add(referenceRows);
    referenceComponent.States.Add(referenceDefaultState);
    loadedProject.Components.Add(referenceComponent);

    GraphicalUiElement referenceVisual = referenceComponent.ToGraphicalUiElement(
        SystemManagers.Default, addToManagers: false);
    if (referenceVisual.X != 3f || referenceVisual.Y != 3f)
    {
        throw new InvalidOperationException(
            "Chained variable references did not evaluate in dependency order when the element loaded " +
            $"under Native AOT - expected X = 3 and Y = 3, got X = {referenceVisual.X} and Y = {referenceVisual.Y}.");
    }

    referenceVisual.SetProperty("Progress", 9f);
    if (referenceVisual.X != 9f || referenceVisual.Y != 9f)
    {
        throw new InvalidOperationException(
            "Variable references did not re-evaluate after SetProperty changed a variable they read under " +
            $"Native AOT - expected X = 9 and Y = 9, got X = {referenceVisual.X} and Y = {referenceVisual.Y}.");
    }

    // KernSmith set itself up with no UseKernSmith() call (#9366). It finds its FreeType rasterizer by reflection, which Native AOT trims. A failed rasterizer
    // makes the text fall back to another font that still draws, so check the font is from KernSmith's atlas.
    TextRuntime kernSmithText = new TextRuntime { FontSize = 37, Text = "KernSmith" };
    Texture2D? kernSmithTexture = kernSmithText.Typeface?.Texture;
    if (CustomSetPropertyOnRenderable.InMemoryFontCreator is not KernSmith.Gum.KernSmithFontCreator kernSmithCreator
        || kernSmithTexture == null
        || !kernSmithCreator.AtlasPages.Contains(kernSmithTexture))
    {
        throw new InvalidOperationException(
            "Text did not use a KernSmith atlas font under Native AOT " +
            "(is the rasterizer backend registered?).");
    }

    // Gum.Expressions arithmetic under Native AOT. Its operators once ran through `dynamic`, whose C# runtime
    // binder throws under Native AOT, so every arithmetic row failed in an AOT game and kept its stored value.
    // Mixed int/float operands and a unary sign cover the typed operator paths. The package set itself up with no
    // GumExpressionService.Initialize() or UseExpressions() call (#9366).
    ComponentSave expressionComponent = new ComponentSave { Name = "AotExpressionComponent", BaseType = "Container" };
    StateSave expressionDefaultState = new StateSave { Name = "Default", ParentContainer = expressionComponent };
    foreach ((string variableName, float variableValue) in new[] { ("Progress", 4f), ("X", 0f), ("Y", 0f), ("Width", 0f) })
    {
        expressionDefaultState.Variables.Add(new VariableSave
        {
            Name = variableName,
            Type = "float",
            Value = variableValue,
            SetsValue = true
        });
    }
    VariableListSave<string> expressionRows = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
    expressionRows.Value.Add("X = Progress * 2 + 1");
    expressionRows.Value.Add("Y = -Progress / 2");
    expressionRows.Value.Add("Width = Progress > 3 ? 100 : 50");
    expressionDefaultState.VariableLists.Add(expressionRows);
    expressionComponent.States.Add(expressionDefaultState);
    loadedProject.Components.Add(expressionComponent);

    GraphicalUiElement expressionVisual = expressionComponent.ToGraphicalUiElement(
        SystemManagers.Default, addToManagers: false);
    if (expressionVisual.X != 9f || expressionVisual.Y != -2f || expressionVisual.Width != 100f)
    {
        throw new InvalidOperationException(
            "Gum.Expressions arithmetic did not evaluate under Native AOT - expected X = 9, Y = -2 and Width = 100, " +
            $"got X = {expressionVisual.X}, Y = {expressionVisual.Y} and Width = {expressionVisual.Width}.");
    }

    ShadowDuskCheck.Run(game, "GumProject/GumProject.gumj");
    AddOnChecks.Run(game, Gum.Managers.ObjectFinder.Self.GumProjectSave
        ?? throw new InvalidOperationException("The second Initialize left no project loaded."));

    Console.WriteLine(
        "[native-aot-smoke] PASS: GumService.Initialize loaded a real .gumj project " +
        $"({loadedProject.StandardElements.Count} standard element(s), {loadedProject.Components.Count} component(s)) " +
        "under Native AOT with a real GraphicsDevice, built a registered runtime type reflectively, " +
        "applied a Behavior-declared FormsProperty onto a live Forms control reflectively, rasterized a KernSmith font, " +
        "drew a ShadowDusk shader and an Apos shape, and evaluated expressions, with no Use...() setup call.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"[native-aot-smoke] FAIL: {ex.GetType().FullName}: {ex.Message}");
    Console.Error.WriteLine(ex.StackTrace);
    return 1;
}

sealed class SmokeGame : Game
{
    private readonly GraphicsDeviceManager _graphics;
    private readonly string _projectFile;

    public GumProjectSave? LoadedProject { get; private set; }

    public SmokeGame(string projectFile)
    {
        _projectFile = projectFile;
        _graphics = new GraphicsDeviceManager(this)
        {
            // Gum.Shapes (Apos.Shapes) needs HiDef.
            GraphicsProfile = GraphicsProfile.HiDef,
            PreferredBackBufferWidth = AddOnChecks.Width,
            PreferredBackBufferHeight = AddOnChecks.Height,
        };
        Content.RootDirectory = "Content";
    }

    protected override void Initialize()
    {
        // Off screen so a local run opens no visible window; every pixel check reads a render target.
        Window.Position = new Point(-20000, -20000);
        base.Initialize();
        LoadedProject = GumService.Default.Initialize(this, _projectFile);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
    }
}
