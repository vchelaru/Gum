using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Serialization.Json;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.StateAnimation.SaveClasses;
using GumRuntime;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

#region Enums

public enum VisualApi
{
    Gum,
    XamarinForms
}

#endregion

#region CodeGenerationContext Class

public class CodeGenerationContext
{
    public CodeGenerationContext(CodeGenerationNameVerifier nameVerifier, ElementSave element)
    {
        _nameVerifier = nameVerifier;
        Element = element;
    }
    /// <summary>
    /// the prefix with no period, such as "casted"
    /// </summary>
    public string ThisPrefix { get; set; } = string.Empty;

    bool? _isInstanceFormsObject;

    InstanceSave? _instance;
    public InstanceSave? Instance
    {
        get => _instance;
        set
        {
            if (_instance != value)
            {
                _instance = value;

                RefreshIsInstanceFormsObject();
            }

        }
    }

    public ElementSave Element { get; set; }
    public StringBuilder StringBuilder { get; set; } = new StringBuilder();

    /// <summary>
    /// The resolved syntax version of the runtime referenced by this project. Determines which
    /// namespace generated code should target for runtime types (e.g. <c>SpriteRuntime</c>):
    /// version 0 emits the legacy <c>MonoGameGum.GueDeriving</c> / <c>SkiaGum.GueDeriving</c>
    /// namespaces; version &gt;= 1 emits the unified <c>Gum.GueDeriving</c> namespace.
    /// Defaults to 0 so existing call sites that don't supply a version preserve legacy behavior.
    /// </summary>
    public int ResolvedSyntaxVersion { get; set; }

    /// <summary>
    /// True when the project's engine profile disables behaviors, so a component's behaviors produce no output.
    /// </summary>
    public bool BehaviorsDisabled { get; set; }

    /// <summary>
    /// Whether the game project's C# version supports file-scoped namespaces (C# 10+). When false
    /// (e.g. Unity, which compiles with C# 9) generated files use a block namespace instead.
    /// </summary>
    public bool UseFileScopedNamespace { get; set; } = true;

    CodeOutputProjectSettings _codeOutputProjectSettings = new ();
    public CodeOutputProjectSettings CodeOutputProjectSettings
    {
        get => _codeOutputProjectSettings;
        set
        {
            if (_codeOutputProjectSettings != value)
            {
                _codeOutputProjectSettings = value;
                RefreshIsInstanceFormsObject();
            }
        }
    }

    public CodeOutputElementSettings ElementSettings { get; set; } = new();

    /// <summary>
    /// The fully qualified runtime class behind <c>Visual</c>: the runtime of the standard element
    /// <see cref="Element"/>'s BaseType chain ends at (TextRuntime for a Label or a component derived from one,
    /// ContainerRuntime or NineSliceRuntime), or <see langword="null"/> otherwise. Members such as
    /// FontSize, Red or a settable IsRenderTarget live on that runtime, not on the <c>InteractiveGue</c> that
    /// <c>Visual</c> is typed as.
    /// </summary>
    public string? BaseStandardRuntimeTypeName =>
        Element is StandardElementSave ? null : GetRootRuntimeTypeName(Element);

    /// <summary>
    /// The fully qualified runtime class a by-name build creates for <paramref name="element"/>: the runtime of the
    /// standard its BaseType chain ends at, or <see langword="null"/> when that is no standard or one whose runtime
    /// is not an <c>InteractiveGue</c> (a Sprite-based Forms control keeps a ContainerRuntime Visual).
    /// </summary>
    internal string? GetRootRuntimeTypeName(ElementSave? element)
    {
        string? standardName = CodeGenerator.GetRootStandardName(element);
        if (standardName == null || !CodeGenerator.AlwaysInteractiveStandards.Contains(standardName) ||
            ObjectFinder.Self.GetStandardElement(standardName) == null)
        {
            return null;
        }
        return "global::" + CodeGenerator.GetGueDerivingNamespace(ResolvedSyntaxVersion, isSkia: false) + "." + standardName + "Runtime";
    }

    /// <summary>
    /// The runtime class behind the <c>Visual</c> that <see cref="CodePrefixNoTabs"/> reaches (the root's in Gum
    /// Forms, or a Forms instance's), or <see langword="null"/> when the prefix is not a Forms <c>Visual</c>.
    /// </summary>
    internal string? VisualRuntimeTypeName =>
        Instance == null
            ? (string.IsNullOrEmpty(ThisPrefix) && CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms
                ? BaseStandardRuntimeTypeName
                : null)
            : InstanceStandardRuntimeTypeName;

    /// <summary>
    /// The cast <see cref="CodePrefixNoTabs"/> puts on <c>Visual</c>. A ContainerRuntime Visual is not cast as a
    /// whole: <c>InteractiveGue</c> has nearly all its members, and <see cref="CodeGenerator"/> casts the few it
    /// lacks per variable.
    /// </summary>
    private string? VisualPrefixCastTypeName =>
        VisualRuntimeTypeName is string runtimeTypeName && !runtimeTypeName.EndsWith(".ContainerRuntime")
            ? runtimeTypeName
            : null;

    /// <summary>
    /// The standard <see cref="Element"/>'s BaseType chain ends at when its runtime is no <c>InteractiveGue</c>
    /// (Sprite, the shapes), so a Gum Forms <c>Visual</c> built on it is a plain InteractiveGue holding that
    /// standard's renderable; otherwise <see langword="null"/>.
    /// </summary>
    internal string? RootNonInteractiveStandardName =>
        CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms ? GetNonInteractiveStandardName(Element) : null;

    /// <summary>
    /// Whether the <c>Visual</c> <see cref="CodePrefixNoTabs"/> reaches is an InteractiveGue holding a standard's
    /// renderable (see <see cref="RootNonInteractiveStandardName"/>), whose standard members are set by name.
    /// </summary>
    internal bool IsVisualOfNonInteractiveStandard =>
        Instance == null
            ? string.IsNullOrEmpty(ThisPrefix) && Element is not StandardElementSave && RootNonInteractiveStandardName != null
            : _isInstanceFormsObject == true && GetNonInteractiveStandardName(ObjectFinder.Self.GetElementSave(_instance!)) != null;

    private static string? GetNonInteractiveStandardName(ElementSave? element)
    {
        string? standardName = CodeGenerator.GetRootStandardName(element);
        return standardName != null && !CodeGenerator.AlwaysInteractiveStandards.Contains(standardName) &&
            ObjectFinder.Self.GetStandardElement(standardName) != null
            ? standardName
            : null;
    }

    internal string ContainerRuntimeTypeName =>
        "global::" + CodeGenerator.GetGueDerivingNamespace(ResolvedSyntaxVersion, isSkia: false) + ".ContainerRuntime";

    /// <summary>
    /// Whether <see cref="CodePrefixNoTabs"/> already casts <c>Visual</c> to its runtime type, so a per-variable
    /// cast on top of it would be redundant.
    /// </summary>
    public bool PrefixCastsVisual => VisualPrefixCastTypeName != null;

    internal string TextRuntimeTypeName =>
        "global::" + CodeGenerator.GetGueDerivingNamespace(ResolvedSyntaxVersion, isSkia: false) + ".TextRuntime";

    /// <summary>
    /// The fully qualified runtime class behind the <c>Visual</c> of <see cref="Instance"/> when the instance is a
    /// Forms object (the runtime of the standard its component's BaseType chain ends at), or <see langword="null"/>
    /// otherwise.
    /// </summary>
    private string? InstanceStandardRuntimeTypeName
    {
        get
        {
            if (_instance == null || _isInstanceFormsObject != true)
            {
                return null;
            }

            return GetRootRuntimeTypeName(ObjectFinder.Self.GetElementSave(_instance));
        }
    }

    public string GumVariablePrefix
    {
        get
        {
            if (Instance == null)
            {
                return String.Empty;
            }
            else
            {
                return Instance.Name + ".";
            }
        }
    }

    /// <summary>
    /// The prefix of the code, with tabs and no trailing period
    /// </summary>
    public string CodePrefix
    {
        get
        {
            return ToTabs(TabCount) + CodePrefixNoTabs;
        }
    }
    
    public string CodePrefixNoTabs
    {
        get
        {
            if (Instance == null)
            {
                if (string.IsNullOrEmpty(ThisPrefix))
                {
                    if (CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
                    {
                        return VisualPrefixCastTypeName is string runtimeTypeName
                            ? $"(({runtimeTypeName})this.Visual)"
                            : "this.Visual";
                    }
                    else
                    {
                        return "this";
                    }
                }
                else
                {
                    return ThisPrefix;
                }
            }
            else
            {
                string instanceNameInCode = _nameVerifier.ToCSharpMemberName(Instance.Name);
                if (_isInstanceFormsObject == true)
                {
                    string visualAccess = string.IsNullOrEmpty(ThisPrefix)
                        ? "this." + instanceNameInCode + "." + "Visual"
                        : ThisPrefix + "." + instanceNameInCode + "." + "Visual";

                    return VisualPrefixCastTypeName is string runtimeTypeName
                        ? $"(({runtimeTypeName}){visualAccess})"
                        : visualAccess;
                }
                else
                {
                    if (string.IsNullOrEmpty(ThisPrefix))
                    {
                        return "this." + instanceNameInCode;
                    }
                    else
                    {
                        return ThisPrefix + "." + instanceNameInCode;
                    }
                }
            }
        }
    }

    private static string ToTabs(int tabCount) => new string(' ', System.Math.Max(0, tabCount) * 4);

    public string Tabs => new string(' ', TabCount * 4);

    int _tabs;
    private readonly CodeGenerationNameVerifier _nameVerifier;

    private void RefreshIsInstanceFormsObject()
    {
        if (_instance == null || CodeOutputProjectSettings?.OutputLibrary != OutputLibrary.GumForms)
        {
            _isInstanceFormsObject = false;
        }
        else
        {
            _isInstanceFormsObject = false;
            var instanceElement = ObjectFinder.Self.GetElementSave(_instance);
            if (instanceElement != null)
            {
                if (this.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
                {
                    // everything is a form if it's not a standard:
                    var isStandard = instanceElement is StandardElementSave;
                    _isInstanceFormsObject = !isStandard;
                }
                else
                {
                    CodeGenerator.GetGumFormsTypeFromBehaviors(instanceElement, out string? formsType, out _);

                    _isInstanceFormsObject = !string.IsNullOrEmpty(formsType);
                }
            }
        }
    }

    public int TabCount
    {
        get => _tabs;
        set
        {
            if (_tabs < 0)
            {
                throw new InvalidOperationException();
            }
            _tabs = value;
        }
    }

    public VisualApi VisualApi => GetVisualApiForElement(Element);

    VisualApi GetVisualApiForElement(ElementSave element) => CodeGenerator.ResolveVisualApi(element);
}

#endregion

public class CodeGenerator
{
    #region CodeGenerator Fields/Properties

    private readonly CodeGenerationNameVerifier _codeGenerationNameVerifier;
    private readonly LocalizationService _localizationService;
    private readonly ITypeStringResolver? _typeStringResolver;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    private readonly IProjectDirectoryProvider _projectDirectoryProvider;
    private readonly ISyntaxVersionDetectionService? _syntaxVersionDetectionService;
    private readonly ICSharpVersionDetectionService? _cSharpVersionDetectionService;
    private readonly IVariableRestrictions? _variableRestrictions;
    private readonly ICollapsedShapeCodeGenLogic _collapsedShapeLogic;
    private readonly DebugOnlyElementLogic _debugOnlyLogic;
    private readonly Dictionary<ElementSave, CodeOutputElementSettings> _savedElementSettings = new Dictionary<ElementSave, CodeOutputElementSettings>();

    /// <summary>
    /// The current project directory (folder containing the .gumx file). Read lazily from the
    /// injected <see cref="IProjectDirectoryProvider"/> so the value stays correct across project switches.
    /// </summary>
    public string? ProjectDirectory => _projectDirectoryProvider.ProjectDirectory;

    public static int CanvasWidth { get; set; } = 480;
    public static int CanvasHeight { get; set; } = 854;


    /// <summary>
    /// if true, then pixel sizes are maintained regardless of pixel density. This allows layouts to maintain pixel-perfect.
    /// Update: This is now set to false because .... well, it makes it hard to create flexible layouts. It's best to set a resolution of
    /// 320 wide and let density scale things up
    /// </summary>
    static bool AdjustPixelValuesForDensity { get; set; } = false;

    #endregion

    public CodeGenerator(CodeGenerationNameVerifier codeGenerationNameVerifier, LocalizationService localizationService,
        CodeOutputElementSettingsManager elementSettingsManager, IProjectDirectoryProvider projectDirectoryProvider,
        ITypeStringResolver? typeStringResolver = null,
        ISyntaxVersionDetectionService? syntaxVersionDetectionService = null,
        ICSharpVersionDetectionService? cSharpVersionDetectionService = null,
        IVariableRestrictions? variableRestrictions = null)
    {
        _variableRestrictions = variableRestrictions;
        _codeGenerationNameVerifier = codeGenerationNameVerifier;
        _localizationService = localizationService;
        _elementSettingsManager = elementSettingsManager;
        _projectDirectoryProvider = projectDirectoryProvider;
        _typeStringResolver = typeStringResolver;
        _syntaxVersionDetectionService = syntaxVersionDetectionService;
        _cSharpVersionDetectionService = cSharpVersionDetectionService;
        _collapsedShapeLogic = new CollapsedShapeCodeGenLogic();
        _debugOnlyLogic = new DebugOnlyElementLogic(elementSettingsManager);
    }

    private DebugOnlyElementLogic.DebugGuard GuardIfDebugOnly(StringBuilder stringBuilder, InstanceSave? instance) =>
        DebugOnlyElementLogic.Begin(stringBuilder, _debugOnlyLogic.IsInstanceDebugOnly(instance));

    /// <summary>
    /// The name of the standard element <paramref name="element"/>'s BaseType chain ends at, through any number of
    /// components (Controls/Label, then Text). When the chain reaches a type this project does not contain, that
    /// type's name.
    /// </summary>
    internal static string? GetRootStandardName(ElementSave? element)
    {
        ElementSave? current = element;
        while (current is not null and not StandardElementSave && !string.IsNullOrEmpty(current.BaseType))
        {
            ElementSave? baseElement = ObjectFinder.Self.GetElementSave(current.BaseType);
            if (baseElement == null)
            {
                return current.BaseType;
            }
            current = baseElement;
        }
        return (current as StandardElementSave)?.Name;
    }

    /// <summary>
    /// Returns the namespace generated code should reference for runtime types
    /// (<c>SpriteRuntime</c>, <c>ContainerRuntime</c>, etc.) based on the resolved
    /// runtime syntax version. Version 0 keeps the legacy split namespaces; version &gt;= 1
    /// emits the unified <c>Gum.GueDeriving</c> namespace.
    /// </summary>
    public static string GetGueDerivingNamespace(int syntaxVersion, bool isSkia)
    {
        if (syntaxVersion >= 1)
        {
            return "Gum.GueDeriving";
        }
        return isSkia ? "SkiaGum.GueDeriving" : "MonoGameGum.GueDeriving";
    }

    /// <summary>
    /// Returns the namespace generated code should import for the runtime's setup/boot API
    /// (<c>GumService</c>, and — below version 3 — the <c>AddChild</c> extension crutch).
    /// Version &lt; 3 emits the legacy <c>MonoGameGum</c> back-compat shim namespace; version
    /// &gt;= 3 emits <c>Gum</c>, where <c>GumService</c> lives as of issue #3119. Raylib codegen
    /// never resolves below version 3 (see <see cref="ResolveSyntaxVersion"/>), so it always
    /// takes the unified branch and never needs the legacy <c>RaylibGum</c> shim namespace here.
    /// </summary>
    public static string GetGumServiceNamespace(int syntaxVersion) =>
        syntaxVersion >= 3 ? "Gum" : "MonoGameGum";

    /// <summary>
    /// True for the <see cref="OutputLibrary"/> values whose generated code targets Gum's
    /// unified <c>Gum.GueDeriving</c>/<c>GumService</c> runtime surface the same way MonoGame
    /// does (currently <see cref="OutputLibrary.MonoGame"/>, <see cref="OutputLibrary.Raylib"/>,
    /// and <see cref="OutputLibrary.Silk"/> — <c>Gum.SilkNet</c>).
    /// This is not "behaves like MonoGame" — Gum owns the unified API and MonoGame is simply the
    /// platform that has led its rollout — so sites that need identical codegen behavior for all
    /// three should check this instead of duplicating <c>|| OutputLibrary.Raylib || OutputLibrary.Silk</c>
    /// at every call site.
    /// </summary>
    internal static bool UsesUnifiedGumRuntime(OutputLibrary outputLibrary) =>
        outputLibrary == OutputLibrary.MonoGame ||
        outputLibrary == OutputLibrary.Raylib ||
        outputLibrary == OutputLibrary.Silk;

    /// <summary>
    /// True for the <see cref="OutputLibrary"/> values whose codegen is scoped to
    /// <see cref="ObjectInstantiationType.FindByName"/> only — <see cref="ObjectInstantiationType.FullyInCode"/>
    /// is a deferred follow-up for these targets (Raylib: issue #3430; Silk: issue #3573), not
    /// implemented, and must fail loudly rather than silently emit broken code.
    /// </summary>
    private static bool IsFindByNameOnly(OutputLibrary outputLibrary) =>
        outputLibrary == OutputLibrary.Raylib || outputLibrary == OutputLibrary.Silk;

    /// <summary>
    /// Throws if the project settings request a combination code generation does not support yet.
    /// See <see cref="IsFindByNameOnly"/> for which <see cref="OutputLibrary"/> values this applies to.
    /// </summary>
    public static void AssertSupportedCombination(CodeOutputProjectSettings projectSettings)
    {
        if (IsFindByNameOnly(projectSettings.OutputLibrary) &&
            projectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
        {
            throw new NotSupportedException(
                $"{projectSettings.OutputLibrary.GetName()} code generation currently only supports ObjectInstantiationType.FindByName. " +
                "Set ObjectInstantiationType to FindByName in ProjectCodeSettings.codsj (FullyInCode support is not implemented yet).");
        }
    }

    /// <summary>
    /// Adjusts <paramref name="projectSettings"/> in place to the nearest combination code generation
    /// supports, so callers never reach the <see cref="AssertSupportedCombination"/> throw. See
    /// <see cref="IsFindByNameOnly"/> for which <see cref="OutputLibrary"/> values this applies to.
    /// </summary>
    /// <remarks>
    /// This is the smooth-UX counterpart to <see cref="AssertSupportedCombination"/>: the interactive
    /// tool coerces silently so switching OutputLibrary can never crash mid-edit, whereas the headless
    /// CLI deliberately keeps the loud throw rather than silently generating something other than what
    /// the resolved settings asked for.
    /// </remarks>
    /// <returns><c>true</c> if a setting was changed, otherwise <c>false</c>.</returns>
    public static bool CoerceToSupportedCombination(CodeOutputProjectSettings projectSettings)
    {
        if (IsFindByNameOnly(projectSettings.OutputLibrary) &&
            projectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
        {
            projectSettings.ObjectInstantiationType = ObjectInstantiationType.FindByName;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Resolves the effective syntax version for the supplied project settings using the
    /// injected <see cref="ISyntaxVersionDetectionService"/> when available. Falls back to
    /// parsing <see cref="CodeOutputProjectSettings.SyntaxVersion"/> directly (treating
    /// auto-detect <c>"*"</c> as version 0) when no detection service is wired in.
    /// <para>
    /// Raylib and Silk codegen never existed at any legacy (pre-unification) namespace scheme —
    /// both runtimes only ever exposed the fully unified <c>Gum.GueDeriving</c>/<c>GumService</c>
    /// surface — so this floors the resolved version at 3 (the highest namespace-unification
    /// threshold any generator check uses) for those two <see cref="OutputLibrary"/> values
    /// regardless of what auto-detection or an explicit (legacy)
    /// <see cref="CodeOutputProjectSettings.SyntaxVersion"/> would otherwise report. Flooring at
    /// the max threshold rather than the minimum needed (1) means neither ever takes any legacy
    /// branch anywhere in the generator, so those branches never need platform-specific handling.
    /// </para>
    /// </summary>
    internal int ResolveSyntaxVersion(CodeOutputProjectSettings projectSettings)
    {
        int version;
        if (_syntaxVersionDetectionService != null)
        {
            SyntaxVersionResult result = _syntaxVersionDetectionService.Detect(projectSettings, _projectDirectoryProvider.ProjectDirectory);
            version = result.Version;
        }
        else if (projectSettings.SyntaxVersion != null
            && projectSettings.SyntaxVersion != "*"
            && int.TryParse(projectSettings.SyntaxVersion, out int explicitVersion))
        {
            version = explicitVersion;
        }
        else
        {
            version = 0;
        }

        bool neverHadLegacyNamespace = projectSettings.OutputLibrary == OutputLibrary.Raylib ||
            projectSettings.OutputLibrary == OutputLibrary.Silk;

        if (neverHadLegacyNamespace && version < 3)
        {
            version = 3;
        }

        return version;
    }

    /// <summary>
    /// File-scoped namespaces need C# 10. An unknown language version is assumed to be modern.
    /// </summary>
    public bool ResolveUseFileScopedNamespace(CodeOutputProjectSettings projectSettings)
    {
        int? languageVersion = _cSharpVersionDetectionService?.Detect(
            projectSettings, _projectDirectoryProvider.ProjectDirectory);

        return languageVersion == null || languageVersion >= 10;
    }

    /// <summary>
    /// Appends the attribute that runs a static registration method at startup. Unity compiles
    /// [ModuleInitializer] but never calls it, so Unity builds (which define UNITY_5_3_OR_NEWER)
    /// get Unity's earliest startup hook instead. An assembly with Unity's "No Engine References" still
    /// defines UNITY_5_3_OR_NEWER but cannot see UnityEngine, so it defines GUM_NO_UNITY_ENGINE to take the
    /// [ModuleInitializer] branch. The same file works in all three kinds of project.
    /// </summary>
    private static void AppendStartupInitializerAttribute(StringBuilder builder, string tabs, string moduleInitializerAttribute)
    {
        builder.AppendLine(tabs + "#if UNITY_5_3_OR_NEWER && !GUM_NO_UNITY_ENGINE");
        builder.AppendLine(tabs + "[global::UnityEngine.RuntimeInitializeOnLoadMethod(global::UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]");
        builder.AppendLine(tabs + "#else");
        builder.AppendLine(tabs + moduleInitializerAttribute);
        builder.AppendLine(tabs + "#endif");
    }

    #region Using Statements

    private void GenerateUsingStatements(CodeGenerationContext context)
    {
        HashSet<string> debugOnlyNamespaces = new HashSet<string>();
        IReadOnlyList<string> neededUsings = CollectUsingNamespaces(
            context.Element,
            context.ElementSettings,
            context.CodeOutputProjectSettings,
            context.ResolvedSyntaxVersion,
            debugOnlyNamespaces);

        foreach (var neededUsing in neededUsings)
        {
            context.StringBuilder.AppendLine($"using {neededUsing};");
        }

        foreach (string debugOnlyUsing in debugOnlyNamespaces.OrderBy(item => item, StringComparer.InvariantCulture))
        {
            using (DebugOnlyElementLogic.Begin(context.StringBuilder, active: true))
            {
                context.StringBuilder.AppendLine($"using {debugOnlyUsing};");
            }
        }
    }

    /// <summary>
    /// Builds the sorted set of namespaces that <see cref="GenerateUsingStatements"/> emits
    /// <c>using X;</c> lines for. Includes the runtime-library defaults, the namespaces of any
    /// non-standard instances, the element's own non-standard BaseType namespace, animation
    /// namespaces when applicable, and the user-supplied project/element using statements.
    /// </summary>
    internal IReadOnlyList<string> CollectUsingNamespaces(
        ElementSave element,
        CodeOutputElementSettings? elementSettings,
        CodeOutputProjectSettings projectSettings,
        int resolvedSyntaxVersion) =>
        CollectUsingNamespaces(element, elementSettings, projectSettings, resolvedSyntaxVersion, new HashSet<string>());

    /// <param name="debugOnlyNamespaces">
    /// Receives the namespaces that only Debug Only elements (instances or the base type) provide. They are left out of
    /// the returned list, since a <c>using</c> of a namespace that does not exist in a release build would not compile.
    /// </param>
    internal IReadOnlyList<string> CollectUsingNamespaces(
        ElementSave element,
        CodeOutputElementSettings? elementSettings,
        CodeOutputProjectSettings projectSettings,
        int resolvedSyntaxVersion,
        HashSet<string> debugOnlyNamespaces)
    {
        // This code is used to automatially add needed using statements:
        // https://github.com/vchelaru/Gum/issues/598
        HashSet<string> neededUsings = new HashSet<string>();
        neededUsings.Add("GumRuntime");
        neededUsings.Add("System.Linq");

        if (UsesUnifiedGumRuntime(projectSettings.OutputLibrary) ||
            projectSettings.OutputLibrary == OutputLibrary.GumForms)
        {
            neededUsings.Add(GetGumServiceNamespace(resolvedSyntaxVersion));
            neededUsings.Add(GetGueDerivingNamespace(resolvedSyntaxVersion, isSkia: false));
        }

        if (projectSettings.OutputLibrary == OutputLibrary.Skia)
        {
            // https://github.com/vchelaru/Gum/issues/895
            neededUsings.Add(GetGueDerivingNamespace(resolvedSyntaxVersion, isSkia: true));
        }

        foreach (var instance in element.Instances.Where(item => !IsInstanceBlockedByEngineProfile(item)))
        {
            var instanceElement = ObjectFinder.Self.GetElementSave(instance);

            if (instanceElement != null && instanceElement is not StandardElementSave)
            {
                var elementNamespace = GetReferencedElementNamespace(instanceElement, element, elementSettings, projectSettings);

                if (!string.IsNullOrEmpty(elementNamespace))
                {
                    (_debugOnlyLogic.IsDebugOnly(instanceElement) ? debugOnlyNamespaces : neededUsings).Add(elementNamespace);
                }
            }
        }

        // The component's own BaseType may resolve to a non-standard element in a different
        // namespace than any of its instances (or the component may have no instances at all).
        // Without this, components that inherit from another user-defined component fail to
        // compile because the base type is unresolved. See: BubbleGumTheme FloatingLabel : Label.
        if (!string.IsNullOrEmpty(element.BaseType))
        {
            var baseElement = ObjectFinder.Self.GetElementSave(element.BaseType);

            if (baseElement != null && baseElement is not StandardElementSave)
            {
                var baseNamespace = GetReferencedElementNamespace(baseElement, element, elementSettings, projectSettings);

                if (!string.IsNullOrEmpty(baseNamespace))
                {
                    (_debugOnlyLogic.IsDebugOnly(baseElement) ? debugOnlyNamespaces : neededUsings).Add(baseNamespace);
                }
            }
        }

        // Add using statements for AnimationRuntime and GetAnimation extension method if element has animations
        if (GetElementAnimationsSave(element) != null)
        {
            neededUsings.Add("Gum.StateAnimation.Runtime");
            neededUsings.Add("Gum.Wireframe");
        }

        // The regex's here fix this bug:
        // https://github.com/vchelaru/Gum/issues/242
        if (!string.IsNullOrWhiteSpace(projectSettings?.CommonUsingStatements))
        {
            var originalString = TranslateLegacyUsingStatements(projectSettings!.CommonUsingStatements, resolvedSyntaxVersion);

            string result = Regex.Replace(originalString, @"(?<!\r)\n", "\r\n");

            var splitUsings = result.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

            AddUsings(splitUsings);
        }

        if (!string.IsNullOrEmpty(elementSettings?.UsingStatements))
        {
            string originalString = TranslateLegacyUsingStatements(elementSettings!.UsingStatements, resolvedSyntaxVersion);
            string result = Regex.Replace(originalString, @"(?<!\r)\n", "\r\n");

            var splitUsings = result.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

            AddUsings(splitUsings);
        }

        void AddUsings(string[] splitUsings)
        {
            foreach (var item in splitUsings)
            {
                var itemCopy = item;
                if (itemCopy.StartsWith("using "))
                {
                    itemCopy = item.Substring("using ".Length);
                }

                if (itemCopy.EndsWith(";"))
                {
                    itemCopy = itemCopy.Substring(0, itemCopy.Length - 1);
                }
                neededUsings.Add(itemCopy);
            }
        }

        // A namespace some non-debug source also needs stays a plain using.
        debugOnlyNamespaces.ExceptWith(neededUsings);

        // Invariant so every machine generates the same order; not ordinal, to keep the order
        // existing generated files were written in.
        return neededUsings.OrderBy(item => item, StringComparer.InvariantCulture).ToList();
    }

    /// <summary>
    /// Translates legacy runtime namespaces in user-supplied using statements (the .codsj
    /// <c>CommonUsingStatements</c> and an element's <c>UsingStatements</c>) to the neutral
    /// <c>Gum.*</c> names, at the same syntax versions where <see cref="GetGueDerivingNamespace"/> and
    /// <see cref="GetGumServiceNamespace"/> switch to them. Below those versions the statements are
    /// returned unchanged, so projects on an older runtime keep compiling. Only the generated output
    /// changes; the saved settings are never rewritten. A translated line is dropped when its
    /// target namespace is already imported by another line.
    /// </summary>
    internal static string TranslateLegacyUsingStatements(string usingStatements, int resolvedSyntaxVersion)
    {
        if (resolvedSyntaxVersion < 1 || string.IsNullOrEmpty(usingStatements))
        {
            return usingStatements;
        }

        string[] lines = usingStatements.Split('\n');
        string?[] translated = new string?[lines.Length];
        HashSet<string> imported = new HashSet<string>();

        for (int i = 0; i < lines.Length; i++)
        {
            string namespaceName = GetUsingNamespace(lines[i]);
            translated[i] = GetNeutralUsingNamespace(namespaceName, resolvedSyntaxVersion);

            if (translated[i] == null && namespaceName.Length > 0)
            {
                imported.Add(namespaceName);
            }
        }

        List<string> result = new List<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            string? neutral = translated[i];
            if (neutral == null)
            {
                result.Add(lines[i]);
            }
            else if (imported.Add(neutral))
            {
                string indent = lines[i].Substring(0, lines[i].Length - lines[i].TrimStart().Length);
                string lineEnding = lines[i].EndsWith('\r') ? "\r" : string.Empty;
                result.Add($"{indent}using {neutral};{lineEnding}");
            }
        }

        return string.Join("\n", result);
    }

    private static string GetUsingNamespace(string line)
    {
        string trimmed = line.Trim();
        if (trimmed.StartsWith("using "))
        {
            trimmed = trimmed.Substring("using ".Length);
        }

        if (trimmed.EndsWith(';'))
        {
            trimmed = trimmed.Substring(0, trimmed.Length - 1);
        }

        return trimmed.Trim();
    }

    private static string? GetNeutralUsingNamespace(string namespaceName, int resolvedSyntaxVersion)
    {
        if (resolvedSyntaxVersion >= 1 &&
            (namespaceName == "MonoGameGum.GueDeriving" || namespaceName == "SkiaGum.GueDeriving"))
        {
            return GetGueDerivingNamespace(resolvedSyntaxVersion, isSkia: false);
        }

        if (resolvedSyntaxVersion >= 3 && namespaceName == "MonoGameGum")
        {
            return GetGumServiceNamespace(resolvedSyntaxVersion);
        }

        return null;
    }

    #endregion

    #region Namespace

    /// <summary>
    /// The namespace <paramref name="referenced"/>'s class is generated into. Its own settings decide it, never
    /// those of the element whose code references it (#9172). <paramref name="generating"/> is the element whose
    /// code is being written and <paramref name="generatingSettings"/> its settings, used when it references itself
    /// since they may be newer than its .codsj.
    /// </summary>
    private string GetReferencedElementNamespace(ElementSave referenced, ElementSave? generating,
        CodeOutputElementSettings? generatingSettings, CodeOutputProjectSettings projectSettings)
    {
        CodeOutputElementSettings? settings = referenced == generating ? generatingSettings : GetSavedElementSettings(referenced);
        return GetElementNamespace(referenced, settings, projectSettings);
    }

    /// <summary>The settings saved in <paramref name="element"/>'s .codsj, read once per generation.</summary>
    private CodeOutputElementSettings GetSavedElementSettings(ElementSave element)
    {
        if (!_savedElementSettings.TryGetValue(element, out CodeOutputElementSettings? settings))
        {
            settings = _elementSettingsManager.LoadOrCreateSettingsFor(element);
            _savedElementSettings[element] = settings;
        }
        return settings;
    }

    /// <summary>
    /// The name generated code writes for an element class in qualified form: <c>global::NS.Type</c>, or
    /// <c>global::Type</c> with no namespace. A bare name can bind to an inherited member of the same name
    /// (ComboBox.ListBox), and NS.Type can bind NS to a nested namespace of the generated code's namespace.
    /// </summary>
    internal static string ToQualifiedElementName(string namespaceName, string className) =>
        string.IsNullOrWhiteSpace(namespaceName) ? "global::" + className : "global::" + namespaceName + "." + className;

    /// <summary>
    /// The namespace <paramref name="element"/>'s class is generated into, read from its saved .codsj. For callers
    /// outside a generation pass, such as the custom code header.
    /// </summary>
    public string GetSavedElementNamespace(ElementSave element, CodeOutputProjectSettings projectSettings) =>
        GetElementNamespace(element, _elementSettingsManager.LoadOrCreateSettingsFor(element), projectSettings);

    public string GetElementNamespace(ElementSave element, CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings projectSettings)
    {
        return GetElementNamespace(element.Name, element.GetType(), elementSettings, projectSettings);
    }

    public string GetElementNamespace(string elementName, Type elementType, CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings projectSettings) =>
        ComputeElementNamespace(elementName, elementType, elementSettings, projectSettings);

    private static string ComputeElementNamespace(string elementName, Type elementType, CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings projectSettings)
    {
        var namespaceName = elementSettings?.Namespace ?? string.Empty;

        if (string.IsNullOrEmpty(namespaceName) && !string.IsNullOrWhiteSpace(projectSettings.RootNamespace))
        {
            namespaceName = projectSettings.RootNamespace;
            if (elementType == typeof(ScreenSave))
            {
                namespaceName += ".Screens";
            }
            else if (elementType == typeof(ComponentSave))
            {
                namespaceName += ".Components";
            }
            else // standard element
            {
                namespaceName += ".Standards";
            }

            if(projectSettings.AppendFolderToNamespace)
            {
                var splitElementName = elementName.Replace("\\", "/").Split('/').ToArray();
                var splitPrefix = splitElementName.Take(splitElementName.Length - 1).Select(NameRules.ToCSharpIdentifier).ToArray();
                var whatToAppend = string.Join(".", splitPrefix);
                if (!string.IsNullOrEmpty(whatToAppend))
                {
                    namespaceName += "." + whatToAppend;
                }
            }
        }

        return namespaceName;
    }

    #endregion

    #region Class Name and Header, Inheritance

    private void GenerateClassHeader(CodeGenerationContext context)
    {
        //const string access = "public";
        // According to this:https://github.com/vchelaru/Gum/issues/581
        // We should not provide any access, an dinstead should
        // default to internal so that users can control their class
        // scope in the generated code.
        const string accessWithSpace = "";

        var header =
            $"{accessWithSpace}partial class {GetClassNameForType(context.Element, context.VisualApi, context)}";

        if (context.CodeOutputProjectSettings.InheritanceLocation == InheritanceLocation.InGeneratedCode)
        {
            var inheritance = GetInheritance(context.Element, context.CodeOutputProjectSettings, context.ResolvedSyntaxVersion, _codeGenerationNameVerifier, context.BehaviorsDisabled,
                baseElement => GetReferencedElementNamespace(baseElement, context.Element, context.ElementSettings, context.CodeOutputProjectSettings));
            header += " : " + inheritance;
        }

        if (EmitsGumElementLink(context))
        {
            // The Forms type this class registers as the default visual for, so game code that creates that
            // control (new Button()) roots this element too.
            string? formsType = GetDefaultFormsTemplateType(context.Element, context.BehaviorsDisabled);
            string formsTypeArgument = formsType == null ? "" : $", FormsType = typeof({formsType})";
            context.StringBuilder.AppendLine(context.Tabs + $"[global::Gum.DataTypes.GumElement(\"{context.Element.Name}\"{formsTypeArgument})]");
        }
        context.StringBuilder.AppendLine(context.Tabs + header);
    }

    /// <summary>
    /// Syntax version 7 added <c>GumElementAttribute</c> and <c>ObjectFinder.GetRequiredElementSave</c>,
    /// which the Gum Forms and unified-runtime output use to link a class to its element.
    /// </summary>
    private static bool EmitsGumElementLink(CodeGenerationContext context) =>
        context.ResolvedSyntaxVersion >= 7
        && (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms
            || UsesUnifiedGumRuntime(context.CodeOutputProjectSettings.OutputLibrary));

    private static string GetElementLookup(CodeGenerationContext context, ElementSave element) =>
        EmitsGumElementLink(context)
            ? $"ObjectFinder.Self.GetRequiredElementSave(\"{element.Name}\")"
            : $"ObjectFinder.Self.GetElementSave(\"{element.Name}\") ?? throw new global::System.InvalidOperationException(\"Could not find an element named {element.Name} - did you forget to load a Gum project?\")";
    
    /// <returns>
    /// The corresponding class name, or <c>null</c> if that type couldn't be found.
    /// </returns>
    public string? GetClassNameForType(InstanceSave instanceSave, VisualApi visualApi, CodeGenerationContext context, bool isFullyQualified = false)
    {
        var element = ObjectFinder.Self.GetElementSave(instanceSave);
        return element == null ? null : GetClassNameForType(element, visualApi, context, isFullyQualified);
    }
    
    public string? GetClassNameForType(IStateContainer container, VisualApi visualApi, CodeGenerationContext context, bool isFullyQualified = false) =>
        GetClassNameForType(container, visualApi, context, out _, isFullyQualified);

    public string? GetClassNameForType(IStateContainer container, VisualApi visualApi, CodeGenerationContext context, out bool isPrefixed, bool isFullyQualified = false)
    {
        string? className = GetClassNameForType(container.Name, container.GetType(), visualApi, context, out isPrefixed);

        if (isFullyQualified && container is ElementSave element && className != null)
        {
            string prefixNamespace = GetReferencedElementNamespace(element, context.Element, context.ElementSettings, context.CodeOutputProjectSettings);
            className = ToQualifiedElementName(prefixNamespace, className);
        }

        return className;
    }

    public string? GetClassNameForType(string gumName, Type elementType, VisualApi visualApi, CodeGenerationContext context, out bool isPrefixed)
    {
        isPrefixed = false;
        
        string? className = null;
        var specialHandledCase = false;

        if (visualApi == VisualApi.XamarinForms)
        {
            switch (gumName)
            {
                case "Text":
                    className = "Label";
                    specialHandledCase = true;
                    break;
            }
        }

        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
        {
            // see if it's a forms object:
            if (elementType == typeof(ScreenSave) || elementType == typeof(ComponentSave))
            {
                var strippedType = gumName;
                if (strippedType.Contains("/"))
                {
                    strippedType = strippedType.Substring(strippedType.LastIndexOf("/") + 1);
                }
                if (strippedType.Contains("\\"))
                {
                    strippedType = strippedType.Substring(strippedType.LastIndexOf("\\") + 1);
                }

                className = strippedType;
                specialHandledCase = true;
            }
        }

        if (!specialHandledCase)
        {

            var strippedType = gumName;
            if (strippedType.Contains("/"))
            {
                strippedType = strippedType.Substring(strippedType.LastIndexOf("/") + 1);
            }
            if (strippedType.Contains("\\"))
            {
                strippedType = strippedType.Substring(strippedType.LastIndexOf("\\") + 1);
            }

            string suffix = visualApi == VisualApi.Gum ? "Runtime" : "";

            // #2775 — at syntax version >= 3 the legacy single-color shape standards emit the
            // collapsed two-slot runtimes. Standard elements only: a component could legally
            // share a legacy shape's name.
            string? collapsedName = null;
            if (visualApi == VisualApi.Gum &&
                typeof(StandardElementSave).IsAssignableFrom(elementType) &&
                _collapsedShapeLogic.ShouldCollapse(strippedType, context.ResolvedSyntaxVersion, context.CodeOutputProjectSettings))
            {
                collapsedName = _collapsedShapeLogic.TryGetCollapsedRuntimeName(strippedType);
            }

            className = _codeGenerationNameVerifier.ToCSharpName(collapsedName ?? $"{strippedType}{suffix}", out isPrefixed);
        }

        className = className == null ? string.Empty : _codeGenerationNameVerifier.ToCSharpName(className);

        return className;
    }

    public static string? GetInheritance(ElementSave element, CodeOutputProjectSettings projectSettings, int resolvedSyntaxVersion = 0, CodeGenerationNameVerifier? nameVerifier = null, bool behaviorsDisabled = false,
        Func<ElementSave, string>? getElementNamespace = null)
    {
        string? inheritance = null;
        if (element is ScreenSave)
        {
            string fallback = projectSettings.OutputLibrary == OutputLibrary.GumForms
                ? "global::Gum.Forms.Controls.FrameworkElement"
                : "global::Gum.Wireframe.GraphicalUiElement";

            if (!string.IsNullOrEmpty(element.BaseType))
            {
                // A generated base is inherited by its class name; a hand-written one, or one this
                // project does not know, keeps the name as written.
                inheritance = GetGeneratedBaseClassName(element, projectSettings, nameVerifier, getElementNamespace) ?? element.BaseType;
            }
            else if (!string.IsNullOrEmpty(projectSettings.DefaultScreenBase))
            {
                inheritance = projectSettings.DefaultScreenBase;
            }
            else
            {
                inheritance = fallback;
            }
        }
        else if (element.BaseType == "XamarinForms/SkiaGumCanvasView")
        {
            inheritance = "global::SkiaGum.SkiaGumCanvasView";
        }
        else if (element.BaseType == "Container" && UsesUnifiedGumRuntime(projectSettings.OutputLibrary))
        {
            inheritance = "ContainerRuntime";
        }

        else if (element.BaseType == "Container" ||

            // This allows forms controls like Label to inherit directly from Text, yet still
            // be a Forms control:
            ObjectFinder.Self.GetStandardElement(element.BaseType) != null)
        {
            if (projectSettings.OutputLibrary == OutputLibrary.GumForms)
            {
                GetFormsTypeFromBehaviors(element, behaviorsDisabled, out string? gumFormsType, out _);

                if (string.IsNullOrEmpty(gumFormsType))
                {
                    // if it inherits from a standard element that is not a container, and it doesn't have any Forms behaviors
                    if (element.BaseType == "Container")
                    {
                        gumFormsType = "global::Gum.Forms.Controls.FrameworkElement";
                    }
                    // else it is something like a NineSlice-inheriting object, so don't return a forms inheritance
                    else if (ObjectFinder.Self.GetStandardElement(element.BaseType) != null)
                    {
                        inheritance = GetUnsupportedFormsBaseTypeMessage(element);
                    }
                }

                if (!string.IsNullOrEmpty(gumFormsType))
                {
                    inheritance = gumFormsType;
                }
            }
            else if(UsesUnifiedGumRuntime(projectSettings.OutputLibrary))
            {
                var standardElement = ObjectFinder.Self.GetStandardElement(element.BaseType);
                if(standardElement != null)
                {
                    // Constructed locally because GetInheritance is static and cannot use the
                    // injected _collapsedShapeLogic.
                    ICollapsedShapeCodeGenLogic collapsedShapeLogic = new CollapsedShapeCodeGenLogic();
                    string runtimeName = collapsedShapeLogic.ShouldCollapse(element.BaseType, resolvedSyntaxVersion, projectSettings)
                        ? collapsedShapeLogic.TryGetCollapsedRuntimeName(element.BaseType)!
                        : element.BaseType + "Runtime";
                    inheritance = "global::" + GetGueDerivingNamespace(resolvedSyntaxVersion, isSkia: false) + "." + runtimeName;
                }
                else
                {
                    inheritance = element.BaseType + "Runtime";
                }
            }
            else
            {
                inheritance = "global::" + GetGueDerivingNamespace(resolvedSyntaxVersion, isSkia: true) + ".ContainerRuntime";
            }
        }
        else
        {
            inheritance = element.BaseType;
            if (inheritance?.Contains("/") == true)
            {
                inheritance = inheritance.Substring(inheritance.LastIndexOf('/') + 1);
            }
            if (GetGeneratedBaseClassName(element, projectSettings, nameVerifier, getElementNamespace) is string generatedBaseName)
            {
                inheritance = generatedBaseName;
            }
            else if (UsesUnifiedGumRuntime(projectSettings.OutputLibrary))
            {
                // Append "Runtime" even for a base this project does not know: a component
                // (such as MessageBox) could inherit from UserControl, which generates UserControlRuntime.
                inheritance = inheritance + "Runtime";
            }
        }

        return inheritance;
    }

    /// <summary>
    /// The class name the generator gives <paramref name="element"/>'s base element, which a derived class
    /// must inherit: folder stripped, plus "Runtime" unless Gum Forms or the base is a Xamarin Forms control
    /// (what <c>GetClassNameForType(isFullyQualified: true)</c> returns for the base, sanitized by <paramref name="nameVerifier"/> when given). Null when the base is not generated here: no
    /// base, one this project does not contain, a standard element, or one listed in
    /// <see cref="CodeOutputProjectSettings.BaseTypesNotCodeGenerated"/>.
    /// </summary>
    private static string? GetGeneratedBaseClassName(ElementSave element, CodeOutputProjectSettings projectSettings, CodeGenerationNameVerifier? nameVerifier,
        Func<ElementSave, string>? getElementNamespace)
    {
        if (string.IsNullOrEmpty(element.BaseType) || IsBaseTypeNotCodeGenerated(element.BaseType, projectSettings))
        {
            return null;
        }

        ElementSave? baseElement = ObjectFinder.Self.GetElementSave(element.BaseType);
        if (baseElement == null || baseElement is StandardElementSave || baseElement.DefaultState == null)
        {
            return null;
        }

        string name = baseElement.Name;
        name = name.Substring(name.LastIndexOfAny(new[] { '/', '\\' }) + 1);

        bool hasRuntimeSuffix = projectSettings.OutputLibrary != OutputLibrary.GumForms &&
            ResolveVisualApi(baseElement) == VisualApi.Gum;
        string className = hasRuntimeSuffix ? name + "Runtime" : name;

        // The declaration sanitizes the name (spaces, leading digit, keyword); the inherited name must match.
        string sanitized = nameVerifier == null ? className : nameVerifier.ToCSharpName(className);

        // Qualified with the base's own namespace, so the custom half (InCustomCode) needs no using for it.
        // Without a namespace lookup, the project settings alone decide the namespace.
        string baseNamespace = getElementNamespace?.Invoke(baseElement)
            ?? ComputeElementNamespace(baseElement.Name, baseElement.GetType(), elementSettings: null, projectSettings);
        return ToQualifiedElementName(baseNamespace, sanitized);
    }

    private static bool IsBaseTypeNotCodeGenerated(string baseType, CodeOutputProjectSettings? projectSettings) =>
        projectSettings?.BaseTypesNotCodeGenerated?.Split('\n').Select(item => item.Trim()).Contains(baseType) == true;

    /// <summary>
    /// Returns the message explaining why <paramref name="element"/> has no valid Forms base class, or
    /// null when it does. A component built on a non-Container standard (Sprite, NineSlice, ...) needs a
    /// Forms behavior to say which Forms control it is; <see cref="GetInheritance"/> writes this message
    /// into the generated class when it is missing, and <see cref="FormsCodegenBaseTypeErrorSource"/>
    /// reports it so codegen skips the element instead.
    /// </summary>
    public static string? GetUnsupportedFormsBaseTypeError(ElementSave element, CodeOutputProjectSettings projectSettings, bool behaviorsDisabled = false)
    {
        if (projectSettings.OutputLibrary != OutputLibrary.GumForms ||
            element is ScreenSave ||
            element.BaseType == "Container" ||
            ObjectFinder.Self.GetStandardElement(element.BaseType) == null)
        {
            return null;
        }

        GetFormsTypeFromBehaviors(element, behaviorsDisabled, out string? gumFormsType, out _);
        return string.IsNullOrEmpty(gumFormsType) ? GetUnsupportedFormsBaseTypeMessage(element) : null;
    }

    /// <summary>
    /// Returns the message explaining why <paramref name="element"/>'s categories cannot be generated, or null
    /// when they can. A category writes a nested enum named like it and a <c>&lt;Category&gt;State</c> property,
    /// so neither may take the generated class's name (CS0542, which depends on the output library: the legacy
    /// runtime classes end in <c>Runtime</c>) or repeat another category's enum or property name (CS0102).
    /// Both are public API, so the element is reported instead of renamed the way instance and variable
    /// members are. <see cref="CategoryNameCollisionErrorSource"/> reports it to <c>gumcli codegen</c>.
    /// </summary>
    public string? GetCategoryNameCollisionError(ElementSave element, CodeOutputProjectSettings projectSettings)
    {
        if (element is StandardElementSave || element.Categories.Count == 0)
        {
            return null;
        }

        CodeGenerationContext context = new CodeGenerationContext(_codeGenerationNameVerifier, element) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
        context.CodeOutputProjectSettings = projectSettings;
        context.ResolvedSyntaxVersion = ResolveSyntaxVersion(projectSettings);
        string? className = GetClassNameForType(element, GetVisualApiForElement(element), context);

        Dictionary<string, string> declaredBy = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(className))
        {
            declaredBy[className!.TrimStart('@')] = "the generated class of this element";
        }

        foreach (StateSaveCategory category in element.Categories)
        {
            string enumName = _codeGenerationNameVerifier.ToCSharpName(category.Name).TrimStart('@');
            foreach ((string name, string description) in new[]
            {
                (enumName, $"the enum of category \"{category.Name}\""),
                (enumName + "State", $"the state property of category \"{category.Name}\""),
            })
            {
                if (declaredBy.TryGetValue(name, out string? existing))
                {
                    return $"Category \"{category.Name}\" generates {description} named \"{name}\", which is also the name of " +
                        $"{existing}, so the generated code cannot compile. Rename the category or the element.";
                }

                declaredBy[name] = description;
            }
        }

        return null;
    }

    private static string GetUnsupportedFormsBaseTypeMessage(ElementSave element) =>
        $"Invalid inheritance - When using Forms codegen, {element.Name} must either inherit from Container, or must have Forms behaviors. It currently inherits from {element.BaseType}.";

    #endregion

    #region BindingBehavior Enum
    enum BindingBehavior
    {
        NoBinding,
        BindablePropertyWithEventAssignment,
        BindablePropertyWithBoundInstance
    }

    #endregion

    #region Variables Properties (Exposed and "new")

    private void FillWithNewVariables(CodeGenerationContext context)
    {
        var variables = context.Element.DefaultState!.Variables;

        var stringBuilder = context.StringBuilder;

        // GumForms generates a Gum.Forms.Controls.FrameworkElement-derived class (see
        // GetInheritance), which raises property-changed notifications through OnPropertyChanged
        // rather than GraphicalUiElement's NotifyPropertyChanged.
        var notifyMethodName = context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms
            ? "OnPropertyChanged"
            : "NotifyPropertyChanged";

        foreach (var variable in variables)
        {
            if (variable.IsCustomVariable)
            {
                var type = variable.Type;
                var name = _codeGenerationNameVerifier.ToCSharpMemberName(variable.Name);
                // Backed by a field (rather than a bare auto-property) so the setter can raise a
                // property-changed notification, matching every other generated/hand-written
                // property - otherwise it never fires for a custom variable, whether it's set
                // directly in C# or through SetProperty (issue #4911).
                // ToCSharpName escapes a reserved keyword with a leading '@' (e.g. "object" ->
                // "@object"); strip it before deriving the field name, since '@' is only legal as
                // the first character of an identifier.
                var unescapedName = name.StartsWith("@") ? name.Substring(1) : name;
                var fieldName = "_" + char.ToLowerInvariant(unescapedName[0]) + unescapedName.Substring(1);
                stringBuilder.AppendLine(context.Tabs + $"private {type} {fieldName};");
                stringBuilder.AppendLine(context.Tabs + $"public {type} {name}");
                stringBuilder.AppendLine(context.Tabs + "{");
                context.TabCount++;
                stringBuilder.AppendLine(context.Tabs + $"get => {fieldName};");
                stringBuilder.AppendLine(context.Tabs + "set");
                stringBuilder.AppendLine(context.Tabs + "{");
                context.TabCount++;
                stringBuilder.AppendLine(context.Tabs + $"{fieldName} = value;");
                stringBuilder.AppendLine(context.Tabs + $"{notifyMethodName}();");
                context.TabCount--;
                stringBuilder.AppendLine(context.Tabs + "}");
                context.TabCount--;

                stringBuilder.AppendLine(context.Tabs + "}");
            }
        }
    }

    #region Exposed shader vectors

    private sealed record ExposedShaderVector(string InstanceName, string BaseName, string ParameterName, List<VariableSave> Components);

    /// <summary>
    /// The float vector shader parameters <paramref name="element"/> exposes whole: every component of one instance's
    /// parameter exposed as <c>&lt;Base&gt;__X</c> to <c>&lt;Base&gt;__W</c> under one base. The file keeps N ordinary exposed
    /// floats (older tools and runtimes see those); code generation shows them as one vector property. A parameter with
    /// a missing or differently named component stays N float properties.
    /// </summary>
    private static List<ExposedShaderVector> GetExposedShaderVectors(ElementSave element)
    {
        string[] letters = { "X", "Y", "Z", "W" };
        List<ExposedShaderVector> vectors = new List<ExposedShaderVector>();
        IEnumerable<IGrouping<(string?, string), VariableSave>> candidates = element.DefaultState!.Variables
            .Where(item => !string.IsNullOrEmpty(item.ExposedAsName) && !string.IsNullOrEmpty(item.SourceObject) &&
                ShaderParameterMarker.TryParse(item.ShaderParameter, out ShaderParameterMarker marker) && marker.IsComponent)
            .GroupBy(item =>
            {
                ShaderParameterMarker.TryParse(item.ShaderParameter, out ShaderParameterMarker marker);
                return ((string?)item.SourceObject, marker.Parameter);
            });

        foreach (IGrouping<(string?, string), VariableSave> group in candidates)
        {
            ShaderParameterMarker.TryParse(group.First().ShaderParameter, out ShaderParameterMarker first);
            int count = first.ComponentCount;
            List<VariableSave> ordered = new List<VariableSave>();
            string? baseName = null;
            for (int i = 0; i < count; i++)
            {
                VariableSave? component = group.FirstOrDefault(item =>
                    ShaderParameterMarker.TryParse(item.ShaderParameter, out ShaderParameterMarker marker) &&
                    marker.ComponentIndex == i && marker.ComponentCount == count);
                string suffix = "__" + letters[i];
                if (component == null || !component.ExposedAsName!.EndsWith(suffix, StringComparison.Ordinal))
                {
                    ordered.Clear();
                    break;
                }
                string componentBase = component.ExposedAsName.Substring(0, component.ExposedAsName.Length - suffix.Length);
                if (baseName != null && baseName != componentBase)
                {
                    ordered.Clear();
                    break;
                }
                baseName = componentBase;
                ordered.Add(component);
            }

            if (ordered.Count == count && baseName != null && baseName.Length > 0)
            {
                vectors.Add(new ExposedShaderVector(group.Key.Item1!, baseName, first.Parameter, ordered));
            }
        }
        return vectors;
    }

    private static string GetVectorTypeName(int count) => "global::System.Numerics.Vector" + count;

    private void FillWithExposedShaderVector(ExposedShaderVector vector, CodeGenerationContext context)
    {
        string instanceName = _codeGenerationNameVerifier.ToCSharpMemberName(vector.InstanceName);
        string[] letters = { "X", "Y", "Z", "W" };
        StringBuilder stringBuilder = context.StringBuilder;
        int tabCount = context.TabCount;

        // The runtime has no property of the parameter name, so the property goes through SetProperty and is write-only.
        stringBuilder.AppendLine(ToTabs(tabCount) + $"public {GetVectorTypeName(vector.Components.Count)} {_codeGenerationNameVerifier.ToCSharpMemberName(vector.BaseName)}");
        stringBuilder.AppendLine(ToTabs(tabCount) + "{");
        stringBuilder.AppendLine(ToTabs(tabCount + 1) + "set");
        stringBuilder.AppendLine(ToTabs(tabCount + 1) + "{");
        for (int i = 0; i < vector.Components.Count; i++)
        {
            stringBuilder.AppendLine(ToTabs(tabCount + 2) +
                $"{instanceName}.SetProperty(\"{vector.Components[i].GetRootName()}\", value.{letters[i]});");
        }
        stringBuilder.AppendLine(ToTabs(tabCount + 1) + "}");
        stringBuilder.AppendLine(ToTabs(tabCount) + "}");
    }

    /// <summary>
    /// Replaces the per-component assignments of an exposed vector on <paramref name="instance"/> with one vector
    /// assignment (a component the container does not set takes the value the exposing element saved).
    /// </summary>
    private void FillWithExposedShaderVectorAssignments(List<VariableSave> variablesToAssignValues, InstanceSave instance, CodeGenerationContext context)
    {
        ElementSave? instanceElement = ObjectFinder.Self.GetElementSave(instance);
        if (instanceElement == null)
        {
            return;
        }

        string instanceCodeName = _codeGenerationNameVerifier.ToCSharpMemberName(instance.Name);
        foreach (ExposedShaderVector vector in GetExposedShaderVectors(instanceElement))
        {
            List<VariableSave?> assigned = vector.Components
                .Select(component => variablesToAssignValues.FirstOrDefault(item => item.GetRootName() == component.ExposedAsName))
                .ToList();
            if (assigned.All(item => item == null))
            {
                continue;
            }

            List<string> values = new List<string>();
            for (int i = 0; i < vector.Components.Count; i++)
            {
                float component = Convert.ToSingle(assigned[i]?.Value ?? vector.Components[i].Value ?? 0f, CultureInfo.InvariantCulture);
                values.Add(component.ToString(CultureInfo.InvariantCulture) + "f");
            }
            context.StringBuilder.AppendLine(context.Tabs +
                $"{instanceCodeName}.{_codeGenerationNameVerifier.ToCSharpMemberName(vector.BaseName)} = new {GetVectorTypeName(vector.Components.Count)}({string.Join(", ", values)});");
            variablesToAssignValues.RemoveAll(item => assigned.Contains(item));
        }
    }

    #endregion

    private void FillWithExposedVariables(CodeGenerationContext context)
    {
        var exposedVariables = context.Element.DefaultState!.Variables
            .Where(item => !string.IsNullOrEmpty(item.ExposedAsName) && !IsVariableSourceBlockedByEngineProfile(context.Element, item))
            .ToArray();
        List<ExposedShaderVector> exposedVectors = GetExposedShaderVectors(context.Element);

        foreach (var exposedVariable in exposedVariables)
        {
            ExposedShaderVector? vector = exposedVectors.FirstOrDefault(item => item.Components.Contains(exposedVariable));
            if (vector != null && vector.Components[0] != exposedVariable)
            {
                // The first component writes the whole vector property.
                continue;
            }

            var instanceName = exposedVariable.SourceObject;
            context.Instance = context.Element.GetInstance(instanceName);
            using (GuardIfDebugOnly(context.StringBuilder, context.Instance))
            {
                if (vector != null)
                {
                    FillWithExposedShaderVector(vector, context);
                }
                else
                {
                    FillWithExposedVariable(exposedVariable, context);
                }
                context.StringBuilder.AppendLine();
            }
        }

        context.Instance = null;
    }

    private void FillWithExposedVariable(VariableSave exposedVariable, CodeGenerationContext context)
    {
        var container = context.Element;
        var stringBuilder = context.StringBuilder;
        var tabCount = context.TabCount;

        // if both the container and the instance are xamarin forms objects, then we can try to do some bubble-up binding
        var foundInstance = container.GetInstance(exposedVariable.SourceObject);
        ///////////////Early Out//////////////////////
        if (foundInstance == null)
        {
            return;
        }
        //////////////End Early Out///////////////////

        ///////////////Early Out//////////////////////
        // If the base Forms control already defines this property, skip generation
        // so the generated code does not hide the inherited member.
        if (GetIfExposedVariableIsDefinedOnFormsBase(exposedVariable, context))
        {
            return;
        }
        //////////////End Early Out///////////////////

        if (FindExposedFormsProperty(container, exposedVariable.ExposedAsName!, context.CodeOutputProjectSettings.OutputLibrary) is { } formsProperty)
        {
            // The class already has the property when its control has one of that name, or when a base element exposes it too.
            ElementSave? baseElement = ObjectFinder.Self.GetBaseElement(container);
            bool isInherited = HasFormsControlMember(container, exposedVariable.ExposedAsName!) ||
                (baseElement != null && ElementSaveExtensionMethods.FindExposedVariable(baseElement, exposedVariable.ExposedAsName!, out _) != null);
            if (!isInherited)
            {
                using DebugOnlyElementLogic.DebugGuard debugGuard = GuardIfExposedFromDebugOnly(context.StringBuilder, container, exposedVariable.ExposedAsName!);
                FillWithExposedFormsProperty(exposedVariable, formsProperty.Property, context);
            }
            return;
        }

        var sourceObject = exposedVariable.SourceObject!;

        var bindingBehavior = GetBindingBehavior(container, sourceObject);

        var name = _codeGenerationNameVerifier.ToCSharpMemberName(exposedVariable.ExposedAsName!);
        var instanceName = _codeGenerationNameVerifier.ToCSharpMemberName(sourceObject);
        var type = exposedVariable.Type;

        if(type == nameof(PositionUnitType))
        {
            // at runtime we use the general unit type:
            type = "global::Gum.Converters.GeneralUnitType";
        }

        var isState = exposedVariable.IsState(container, out ElementSave? stateContainer, out StateSaveCategory? category);

        var shouldGenerate = true;

        if (isState)
        {
            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms && stateContainer is StandardElementSave)
            {
                shouldGenerate = false;
            }
            // Uncategorized states (the "State" variable) have no generated enum to type the property with.
            else if (category == null || stateContainer == null)
            {
                shouldGenerate = false;
            }
        }

        if (shouldGenerate)
        {
            if (isState && category != null && stateContainer != null)
            {
                string stateContainerType;
                VisualApi visualApi = GetVisualApiForElement(stateContainer);
                stateContainerType = GetClassNameForType(stateContainer, visualApi, context) ?? string.Empty;
                type = $"{stateContainerType}.{category.Name}?";
            }

            if (bindingBehavior == BindingBehavior.BindablePropertyWithBoundInstance)
            {
                var containerClassName = GetClassNameForType(container, VisualApi.XamarinForms, context);
                stringBuilder.AppendLine($"{ToTabs(tabCount)}public static readonly BindableProperty {name}Property = " +
                    $"BindableProperty.Create(nameof({name}),typeof({type}),typeof({containerClassName}), defaultBindingMode: BindingMode.TwoWay);");

                stringBuilder.AppendLine(ToTabs(tabCount) + $"public {type} {name}");
                stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                tabCount++;
                stringBuilder.AppendLine(ToTabs(tabCount) + $"get => ({type})GetValue({name}Property);");
                stringBuilder.AppendLine(ToTabs(tabCount) + $"set => SetValue({name}Property, value);");
                tabCount--;
                stringBuilder.AppendLine(ToTabs(tabCount) + "}");
            }
            else if (bindingBehavior == BindingBehavior.BindablePropertyWithEventAssignment)
            {
                var rcv = new RecursiveVariableFinder(container.DefaultState!);
                var defaultValue = rcv.GetValue(exposedVariable.Name);
                var defaultValueAsString = VariableValueToGumCodeValue(exposedVariable, context, forcedValue: defaultValue);
                var containerClassName = GetClassNameForType(container, VisualApi.XamarinForms, context);

                string? defaultAssignmentWithComma = null;

                if (!string.IsNullOrEmpty(defaultValueAsString))
                {
                    defaultAssignmentWithComma = $", defaultValue:{defaultValueAsString}";
                }

                stringBuilder.AppendLine($"{ToTabs(tabCount)}public static readonly BindableProperty {name}Property = " +
                    $"BindableProperty.Create(nameof({name}),typeof({type}),typeof({containerClassName}), defaultBindingMode: BindingMode.TwoWay, propertyChanged:Handle{name}PropertyChanged{defaultAssignmentWithComma});");

                stringBuilder.AppendLine(ToTabs(tabCount) + $"public {type} {name}");
                stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                tabCount++;
                stringBuilder.AppendLine(ToTabs(tabCount) + $"get => ({type})GetValue({name}Property);");
                stringBuilder.AppendLine(ToTabs(tabCount) + $"set => SetValue({name}Property, value);");
                tabCount--;
                stringBuilder.AppendLine(ToTabs(tabCount) + "}");

                stringBuilder.AppendLine(ToTabs(tabCount) + $"private static void Handle{name}PropertyChanged(BindableObject bindable, object oldValue, object newValue)");
                stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                tabCount++;
                stringBuilder.AppendLine(ToTabs(tabCount) + $"var casted = bindable as {containerClassName};");

                if (!string.IsNullOrWhiteSpace(instanceName))
                {
                    VariableSave? mauiRootVariable = ObjectFinder.Self.GetRootVariable(exposedVariable.Name, context.Element);
                    string targetName = mauiRootVariable == null
                        ? exposedVariable.GetRootName()
                        : GetExposedRootVariableCodeName(mauiRootVariable, foundInstance, context);
                    stringBuilder.AppendLine(ToTabs(tabCount) + $"casted.{instanceName}.{targetName} = ({type})newValue;");
                    stringBuilder.AppendLine(ToTabs(tabCount) + $"casted.{instanceName}?.EffectiveManagers?.InvalidateSurface();");
                }
                else
                {
                    stringBuilder.AppendLine(ToTabs(tabCount) + $"casted.{name} = ({type})newValue;");
                }

                tabCount--;
                stringBuilder.AppendLine(ToTabs(tabCount) + "}");
            }
            else
            {

                var shouldSetStateByString = false;

                // see if the state is defined by a standard element. If so, we 
                var rootVariable = ObjectFinder.Self.GetRootVariable(exposedVariable.Name, context.Element);
                var isStateOnVisual = false;
                if (isState && UsesUnifiedGumRuntime(context.CodeOutputProjectSettings.OutputLibrary))
                {
                    isStateOnVisual = rootVariable != null && ObjectFinder.Self.GetContainerOf(rootVariable) is StandardElementSave;
                    if (isStateOnVisual)
                    {
                        shouldSetStateByString = true;
                    }
                }

                // if there is no root variable, then this could be an orphan variable assignment which can happen if the user changes
                // the type of an instance. Consumers skip the same variables (see GetIfExposedVariableResolves):
                string? exposedVariableSkipReason = GetExposedVariableSkipReason(rootVariable, context.CodeOutputProjectSettings.OutputLibrary);
                if (exposedVariableSkipReason != null)
                {
                    stringBuilder.AppendLine(context.Tabs + $"// Could not generate variable {exposedVariable} because {exposedVariableSkipReason}");
                }
                else //if (rootVariable != null)
                {
                    if (shouldSetStateByString)
                    {
                        type = "string";
                    }
                    else if (ObjectFinder.Self.GetContainerOf(rootVariable) is StandardElementSave)
                    {
                        type = GetRuntimePropertyTypeOverride(rootVariable.Name, context.CodeOutputProjectSettings.OutputLibrary) ?? type;
                    }

                    string sourceObjectCSharpName = _codeGenerationNameVerifier.ToCSharpMemberName(sourceObject);
                    string? sourceObjectCast = null;
                    string rootVariableCodeName = GetExposedRootVariableCodeName(rootVariable, foundInstance, context);

                    ElementSave? sourceInstanceElement = null;
                    string? textRuntimeCast = null;

                    if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
                    {
                        // only if the object is not a standard element
                        sourceInstanceElement = ObjectFinder.Self.GetElementSave(foundInstance);
                        if (sourceInstanceElement is not StandardElementSave)
                        {
                            // We need to check if the variable should be on .Visual:
                            // It is on visual only if the instance 
                            var setDirect = GetIfShouldSetDirectlyOnInstance(exposedVariable, context.Element, context);
                            if (!setDirect)
                            {
                                if (isState == false || isStateOnVisual)
                                {
                                    sourceObjectCSharpName += ".Visual";

                                    if (GetRootStandardName(sourceInstanceElement) == "Text")
                                    {
                                        // A Label's Visual is typed InteractiveGue, but Text-only members live on TextRuntime.
                                        textRuntimeCast = context.TextRuntimeTypeName;
                                    }
                                }
                            }
                            sourceObjectCast = setDirect ? null : textRuntimeCast ?? GetVisualCast(exposedVariable, context.Element, context);
                        }
                    }

                    var isOverride = GetIfExposedVariableIsOverride(exposedVariable, context);

                    string possibleVirtual = isOverride
                        ? "override "
                        : string.Empty;



                    stringBuilder.AppendLine(ToTabs(tabCount) + $"public {possibleVirtual}{type} {name}");
                    stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                    tabCount++;
                    //TryWriteExposedVariableGetter(exposedVariable, context, stringBuilder, tabCount, isState, rootVariable);

                    var hasGetter = true;
                    if (isState)
                    {
                        if (UsesUnifiedGumRuntime(context.CodeOutputProjectSettings.OutputLibrary))
                        {
                            hasGetter = false;
                        }
                    }
                    if (rootVariable?.Name == "SourceFile")
                    {
                        // SourceFileName has no getter by default
                        hasGetter = false;
                    }
                    else if (rootVariable?.Name == "SourceShaderFile")
                    {
                        // ContainerRuntime.SourceShaderFile is write-only
                        hasGetter = false;
                    }

                    // A shader parameter is no property of the runtime: it is only reachable by name through
                    // SetProperty, so the exposed property is write-only.
                    bool isShaderParameter = !string.IsNullOrEmpty(rootVariable?.ShaderParameter);
                    // The project's Parent is the name of an instance, which only SetProperty looks up. The runtime's
                    // Parent property is the object.
                    bool isParent = rootVariable?.Name == "Parent" && !IsXamarinFormsFamily(context.CodeOutputProjectSettings.OutputLibrary);
                    if (isShaderParameter || isParent)
                    {
                        hasGetter = false;
                    }

                    // See if this is an exposed variable:
                    InstanceSave? instance = context.Instance;
                    ElementSave? instanceElement = null;
                    if (instance != null)
                    {
                        instanceElement = ObjectFinder.Self.GetElementSave(instance);
                    }

                    // see if this has an exposed variable with the name of this variable
                    var exposedVariableOnInstanceElement = instanceElement?.DefaultState!.GetVariableRecursive(exposedVariable.GetRootName());
                    if(exposedVariableOnInstanceElement?.ExposedAsName != exposedVariable.GetRootName())
                    {
                        exposedVariableOnInstanceElement = null;
                    }

                    if (hasGetter)
                    {
                        var variableNameAfterDot = exposedVariableOnInstanceElement?.ExposedAsName ?? rootVariableCodeName;

                        if (sourceObjectCast != null)
                        {
                            stringBuilder.AppendLine(ToTabs(tabCount) + $"get => (({sourceObjectCast}) {sourceObjectCSharpName}).{variableNameAfterDot};");
                        }
                        else
                        {
                            stringBuilder.AppendLine(ToTabs(tabCount) + $"get => {sourceObjectCSharpName}.{variableNameAfterDot};");
                        }
                    }


                    if (shouldSetStateByString)
                    {
                        var rightSide = $"{sourceObjectCSharpName}.SetProperty(\"{exposedVariable.GetRootName()}\", value?.ToString())";
                        stringBuilder.AppendLine(ToTabs(tabCount) + $"set => {rightSide};");
                    }
                    else if (isShaderParameter || (isParent && exposedVariable.GetRootName() == "Parent"))
                    {
                        stringBuilder.AppendLine(ToTabs(tabCount) + $"set => {sourceObjectCSharpName}.SetProperty(\"{exposedVariable.GetRootName()}\", value);");
                    }
                    else
                    {
                        // In Gum, it's "SourceFile",
                        // but in code the standard elements
                        // have the variable "SourceFileName".
                        // However, we only want to assign "SourceFileName"
                        // if variable on the element of the instance is not
                        // itself an exposed variable. Svg and LottieAnimation
                        // are named SourceFile in code too.

                        var shouldAssignSourceFileName = 
                            rootVariable?.Name == "SourceFile" &&
                            exposedVariableOnInstanceElement == null &&
                            !HasOnlySourceFile(context);

                        if(shouldAssignSourceFileName)
                        {
                            var variableName = sourceObjectCSharpName + ".SourceFileName";
                            stringBuilder.AppendLine(ToTabs(tabCount) + $"set => {variableName} = value;");
                        }

                        else
                        {

                            var variableNameAfterDot = exposedVariableOnInstanceElement?.ExposedAsName ?? rootVariableCodeName;

                            if (sourceObjectCast != null)
                            {
                                stringBuilder.AppendLine(ToTabs(tabCount) + $"set => (({sourceObjectCast}){sourceObjectCSharpName}).{variableNameAfterDot} = value;");
                            }
                            else
                            {
                                stringBuilder.AppendLine(ToTabs(tabCount) + $"set => {sourceObjectCSharpName}.{variableNameAfterDot} = value;");
                            }
                        }
                    }

                    tabCount--;

                    stringBuilder.AppendLine(ToTabs(tabCount) + "}");
                }
            }
        }


    }

    private static bool IsXamarinFormsFamily(OutputLibrary library) =>
        library == OutputLibrary.XamarinForms || library == OutputLibrary.Maui;

    /// <summary>
    /// Returns the C# type of the runtime property for variables whose project type differs from it,
    /// or null when the project type can be used as is. Exposed properties must match the runtime
    /// property's type or the generated forwarding getter/setter does not compile.
    /// </summary>
    private static string? GetRuntimePropertyTypeOverride(string rootVariableName, OutputLibrary library)
    {
        // The XamarinForms/Maui visuals are not Gum runtimes.
        if (IsXamarinFormsFamily(library))
        {
            return null;
        }

        switch (rootVariableName)
        {
            // The project stores the sibling instance's name as a string, but the runtime property
            // is an IRenderableIpso.
            case "RenderTargetTextureSource":
                return "global::RenderingLibrary.Graphics.IRenderableIpso";
            // The project's "Blend" type name binds to the unrelated Gum.Blend in generated code.
            case "Blend":
                return "global::Gum.RenderingLibrary.Blend?";
            // Generated files have no using for the RenderingLibrary namespace.
            case "ClipMode":
                return "global::RenderingLibrary.ClipMode";
            // The project stores an int; the runtime property is a float.
            case "FontSize":
                return "float";
            default:
                return null;
        }
    }

    /// <summary>
    /// Returns why a container does not generate the property for an exposed variable whose root variable is
    /// <paramref name="rootVariable"/>, or null when it does. The exposing instance's type may have changed
    /// (Text to Container) since the variable was exposed; Gum keeps such variables, so this is not an error.
    /// </summary>
    private static string? GetExposedVariableSkipReason(VariableSave? rootVariable, OutputLibrary library)
    {
        if (rootVariable == null)
        {
            return "it references a variable that doesn't exist";
        }
        if (!GetIfRuntimeHasPropertyForVariable(rootVariable, library))
        {
            return "the runtime type has no property for it";
        }
        return null;
    }

    /// <summary>
    /// Returns whether <paramref name="element"/> has a variable called <paramref name="name"/> that code can
    /// assign. This is the consumer side of the filter the container applies when it generates an exposed
    /// property (<see cref="GetExposedVariableSkipReason"/>): a variable exposed by the element is only there
    /// when it still resolves to a variable of the exposing instance's current type, otherwise the property
    /// was not generated and an assignment would not compile. Nothing is reported: the tool removes such a variable when
    /// the type changes, but a project saved by an earlier Gum still holds it.
    /// </summary>
    private static bool GetIfExposedVariableResolves(RecursiveVariableFinder finder, ElementSave element, string name, OutputLibrary library)
    {
        VariableSave? found = finder.GetVariable(name);
        if (found == null)
        {
            return false;
        }

        // The exposure can be on a base, and a derived element can also hold its own value under the exposed
        // name, which is why the lookup is by the exposing element and not by what the finder returned.
        ElementSave? exposingElement = null;
        if (HasExposureNamed(element, name))
        {
            exposingElement = element;
        }
        else
        {
            foreach (ElementSave baseElement in ObjectFinder.Self.GetBaseElements(element))
            {
                if (HasExposureNamed(baseElement, name))
                {
                    exposingElement = baseElement;
                    break;
                }
            }
        }

        return exposingElement == null ||
            GetExposedVariableSkipReason(ObjectFinder.Self.GetRootVariable(name, exposingElement), library) == null;
    }

    private static bool HasExposureNamed(ElementSave element, string name) =>
        element.DefaultState?.Variables.Any(item => item.ExposedAsName == name) == true;

    /// <summary>
    /// Returns false when the root variable is defined by a standard element whose runtime type has no
    /// property for it, so an exposed property forwarding to it cannot compile.
    /// </summary>
    private static bool GetIfRuntimeHasPropertyForVariable(VariableSave rootVariable, OutputLibrary library)
    {
        if (IsXamarinFormsFamily(library))
        {
            return true;
        }

        // Read by the project loader to pick a generic type; no runtime has a property for it.
        if (rootVariable.Name == "ContainedType")
        {
            return false;
        }

        if (rootVariable.Name == "HasEvents" || rootVariable.Name == "ExposeChildrenEvents" || rootVariable.Name == "RaiseChildrenEventsOutsideOfBounds")
        {
            // These live on InteractiveGue. Sprite derives from GraphicalUiElement in every runtime, and
            // the Gum runtimes' Circle and Rectangle do too (SkiaGum's shapes are InteractiveGue).
            string? standardName = (ObjectFinder.Self.GetContainerOf(rootVariable) as StandardElementSave)?.Name;
            switch (standardName)
            {
                case "Sprite":
                    return false;
                case "Circle":
                case "Rectangle":
                    return library == OutputLibrary.Skia;
            }
        }

        return true;
    }

    private bool GetIfExposedVariableIsOverride(VariableSave exposedVariable, CodeGenerationContext context)
    {
        if(exposedVariable.ExposedAsName != null)
        {
            var type = GetFormsPlaceholderType(context.Element, context.CodeOutputProjectSettings);
            var property = type?.GetProperty(exposedVariable.ExposedAsName);
            var setter = property?.GetSetMethod();
            var isVirtual = setter?.IsVirtual == true && !setter.IsFinal;
            var doTypesMatch =
                _typeStringResolver?.GetTypeFromString(exposedVariable.Type) == property?.PropertyType;
            return isVirtual && doTypesMatch;
        }
        return false;
    }

    /// <summary>
    /// Returns the placeholder type (see FormsControlPlaceholders.cs) standing in for the Forms
    /// control the element derives from, or null when the output library is not GumForms
    /// or no placeholder exists for the control.
    /// </summary>
    private Type? GetFormsPlaceholderType(ElementSave element, CodeOutputProjectSettings settings)
    {
        if(settings.OutputLibrary != OutputLibrary.GumForms)
        {
            return null;
        }

        GetFormsTypeFromBehaviors(element, AreBehaviorsDisabledByEngineProfile, out string? formsType, out _);
        if(formsType == null)
        {
            return null;
        }

        if(formsType.StartsWith("global::"))
        {
            formsType = formsType.Substring("global::".Length);
        }
        return this.GetType().Assembly.GetType(formsType);
    }

    /// <summary>
    /// Whether the base Forms control declares a member with the given name that a generated
    /// member of the same name would hide.
    /// </summary>
    private bool GetIfNameHidesFormsBaseMember(string name, ElementSave element, CodeOutputProjectSettings settings)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        return GetFormsPlaceholderType(element, settings)?.GetMember(name, flags).Length > 0;
    }

    /// <summary>
    /// Checks whether the exposed variable matches a property already defined on the
    /// base Forms control type. When true, the generated code should skip emitting
    /// the property so it does not hide the inherited member.
    /// </summary>
    private bool GetIfExposedVariableIsDefinedOnFormsBase(VariableSave exposedVariable, CodeGenerationContext context)
    {
        if(exposedVariable.ExposedAsName != null)
        {
            var type = GetFormsPlaceholderType(context.Element, context.CodeOutputProjectSettings);
            return type?.GetProperty(exposedVariable.ExposedAsName) != null;
        }
        return false;
    }

    #endregion

    #region Instance Properties (like ColoredRectangleInstance or ButtonInstance)

    private void FillWithInstanceDeclaration(CodeGenerationContext context)
    {
        VisualApi visualApi = VisualApi.Gum;

        var instance = context.Instance!;
        
        var defaultState = context.Element.DefaultState!;
        var isXamForms = defaultState.GetValueRecursive($"{instance.Name}.IsXamarinFormsControl") as bool?;
        if (isXamForms == true)
        {
            visualApi = VisualApi.XamarinForms;
        }


        string? className = GetClassNameForType(instance, visualApi, context);

        const bool isPublic = true;
        string accessString = isPublic ? "public " : "";

        var isOverride = (defaultState.GetValueRecursive($"{instance.Name}.IsOverrideInCodeGen") as bool?) ?? false;
        if (isOverride)
        {
            accessString += "override ";
        }
        
        if (className == null)
        {
            string message = $"Could not find instance {_codeGenerationNameVerifier.ToCSharpName(instance.Name)} Gum type." +
                             "Check if it is an instance of a deleted Gum component.";
            context.StringBuilder.AppendLine($"{context.Tabs}// {message}");
            return;
        }
        
        // If this is private, it cannot override anything. Therefore, we'll mark the setter as protected:
        //stringBuilder.AppendLine($"{tabs}{accessString}{className} {instance.Name} {{ get; private set; }}");
        context.StringBuilder.AppendLine($"{context.Tabs}{accessString}{className} {_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)} {{ get; protected set; }}");
    }
    
    #endregion

    #region Initialize

    private static bool DoesElementInheritFromCodeGeneratedElement(ElementSave element, CodeOutputProjectSettings projectSettings)
    {
        var foundBase = ObjectFinder.Self.GetElementSave(element.BaseType);
        var isDerived = foundBase != null && (foundBase is StandardElementSave) == false;

        if (isDerived && IsBaseTypeNotCodeGenerated(element.BaseType, projectSettings))
        {
            isDerived = false;
        }

        return isDerived;
    }

    /// <summary>
    /// The Gum Forms FullyInCode constructor that takes an existing visual points the fields at that
    /// visual's children instead of creating a second, detached set.
    /// </summary>
    private void GenerateInitializeInstancesFromVisualMethod(CodeGenerationContext context)
    {
        if (!IsGumFormsFullyInCode(context))
        {
            return;
        }

        bool isDerived = DoesElementInheritFromCodeGeneratedElement(context.Element, context.CodeOutputProjectSettings);
        context.StringBuilder.AppendLine(context.Tabs +
            (isDerived ? "protected override void InitializeInstancesFromVisual()" : "protected virtual void InitializeInstancesFromVisual()"));
        context.StringBuilder.AppendLine(context.Tabs + "{");
        context.TabCount++;
        if (isDerived)
        {
            context.StringBuilder.AppendLine(context.Tabs + "base.InitializeInstancesFromVisual();");
        }
        foreach (InstanceSave instance in context.Element.Instances.Where(item => !IsInstanceBlockedByEngineProfile(item)))
        {
            if (!instance.DefinedByBase)
            {
                context.Instance = instance;
                using (GuardIfDebugOnly(context.StringBuilder, instance))
                {
                    AddFindByNameAssignment(context);
                }
            }
        }
        context.Instance = null;
        context.TabCount--;
        context.StringBuilder.AppendLine(context.Tabs + "}");
    }

    private void GenerateInitializeInstancesMethod(CodeGenerationContext context)
    {
        var isDerived = DoesElementInheritFromCodeGeneratedElement(context.Element, context.CodeOutputProjectSettings);

        bool isFullyInstantiatingInCode =
            context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode;

        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
        {
            if (isFullyInstantiatingInCode)
            {
                var virtualOrOverride = isDerived
                    ? "override"
                    : "virtual";
                var line = $"protected {virtualOrOverride} void InitializeInstances()";
                context.StringBuilder.AppendLine(context.Tabs + line);

            }
            else
            {
                var line = $"protected override void ReactToVisualChanged()";
                context.StringBuilder.AppendLine(context.Tabs + line);

            }

        }
        else
        {
            if (isFullyInstantiatingInCode)
            {
                var virtualOrOverride = isDerived
                    ? "override"
                    : "virtual";

                var line = $"protected {virtualOrOverride} void InitializeInstances()";
                context.StringBuilder.AppendLine(context.Tabs + line);
            }
            else
            {
                var line = $"public override void AfterFullCreation()";
                context.StringBuilder.AppendLine(context.Tabs + line);
            }
        }

        context.StringBuilder.AppendLine(context.Tabs + "{");

        context.TabCount++;
        context.Instance = null;

        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms &&
            // if it is fully instantiated in code, then it already has its 
            // visual assigned by this point. Instead, we should call RefreshInternalVisualReferences
            isFullyInstantiatingInCode == false)
        {
            context.StringBuilder.AppendLine(context.Tabs + "base.ReactToVisualChanged();");
        }

        if (isDerived)
        {
            if (isFullyInstantiatingInCode)
            {
                context.StringBuilder.AppendLine(context.Tabs + "base.InitializeInstances();");
            }
            else
            {
                if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
                {
                    // July 17, 2025
                    // I don't think this
                    // is needed for Forms-first
                    // codegen
                    //context.StringBuilder.AppendLine(context.Tabs + "Visual?.AfterFullCreation();");
                }
                else
                {
                    context.StringBuilder.AppendLine(context.Tabs + "base.AfterFullCreation();");
                }

            }
        }


        // Vic asks 
        // March 14 2025
        // Why are we doing
        // this Forms generation
        // only in find by name? 
        // Because if this is fully
        // instantiated in code, then
        // the instances will not yet be
        // attached to this, so the Forms
        // control that searches for items 
        // by name will not be able to find
        // the needed instances. Therefore, this
        // must be done in the constructor after instnaces
        // are attached.
        if (!isFullyInstantiatingInCode)
        {
            TryInstantiateForms(context, onlyIfRequestedInConstructor: true);
        }

        foreach (var instance in context.Element.Instances.Where(item => !IsInstanceBlockedByEngineProfile(item)))
        {
            if (!instance.DefinedByBase)
            {
                context.Instance = instance;

                using (GuardIfDebugOnly(context.StringBuilder, instance))
                {
                    if (isFullyInstantiatingInCode)
                    {
                        FillWithInstanceInstantiation(context);
                    }
                    else
                    {
                        AddFindByNameAssignment(context);
                    }
                }
            }
            context.Instance = null;
        }

        // Initialize animation fields
        GenerateAnimationFieldInitializations(context);

        if (!isFullyInstantiatingInCode)
        {
            context.StringBuilder.AppendLine(context.Tabs + "CustomInitialize();");
        }

        context.TabCount--;
        context.StringBuilder.AppendLine(context.Tabs + "}");
    }

    // FindByName builds the Forms control in AfterFullCreation, which has no access to the
    // constructor's tryCreateFormsObject, so the constructor stores it in this field.
    const string TryCreateFormsObjectField = "_tryCreateFormsObject";

    private static void TryInstantiateForms(CodeGenerationContext context, bool onlyIfRequestedInConstructor = false)
    {
        if (UsesUnifiedGumRuntime(context.CodeOutputProjectSettings.OutputLibrary))
        {
            GetFormsTypeFromBehaviors(context.Element, context.BehaviorsDisabled, out string? gumFormsType, out _);
            if (gumFormsType != null)
            {
                // A Forms control constructed on a generated visual (new Button() through
                // DefaultFormsTemplates) asks for no control here, and becomes the visual's control itself.
                string requestCheck = onlyIfRequestedInConstructor ? $" && {TryCreateFormsObjectField}" : "";
                context.StringBuilder.AppendLine($"{context.Tabs}if (FormsControl == null{requestCheck})");
                context.StringBuilder.AppendLine($"{context.Tabs}{{");
                {
                    context.TabCount++;
                    context.StringBuilder.AppendLine($"{context.Tabs}FormsControlAsObject = new {gumFormsType}(this);");
                    context.TabCount--;
                }
                context.StringBuilder.AppendLine($"{context.Tabs}}}");
            }

        }
    }

    private void AddFindByNameAssignment(CodeGenerationContext context)
    {
        var isGeneratingFormsControls = context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms;

        var instance = context.Instance;

        if (instance == null)
        {
            throw new NullReferenceException("context.Instance should not be null here");
        }

        if (isGeneratingFormsControls)
        {

            var element = ObjectFinder.Self.GetElementSave(instance);

            var isInstanceFormsForms = element is ComponentSave;

            if (isInstanceFormsForms)
            {

                var classNameString = GetClassNameForType(instance, context.VisualApi, context);

                // FindFormsControl<T>(name) shipped mid syntax-version-0 (2026 May release,
                // before the version-1 bump in June), so gate on >= 1 to guarantee the target
                // runtime has it rather than matching its exact introduction — see
                // gum-runtime-syntax-version's "Gate on a safe floor" section.
                if (context.ResolvedSyntaxVersion >= 1)
                {
                    context.StringBuilder.AppendLine(
                        $"{context.Tabs}{_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)} = " +
                        $"global::Gum.Forms.GraphicalUiElementFormsExtensions.FindFormsControl<{classNameString}>(this.Visual,\"{instance.Name}\");");
                }
                else
                {
                    context.StringBuilder.AppendLine(
                        $"{context.Tabs}{_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)} = " +
                        $"global::Gum.Forms.GraphicalUiElementFormsExtensions.TryGetFrameworkElementByName<{classNameString}>(this.Visual,\"{instance.Name}\");");
                }
            }
            else
            {
                string? className = GetClassNameForType(instance, context.VisualApi, context);
                if (className == null) return;
                
                context.StringBuilder.AppendLine(
                    $"{context.Tabs}{_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)} = this.Visual?.GetGraphicalUiElementByName(\"{instance.Name}\") as " +
                    $"global::{GetGueDerivingNamespace(context.ResolvedSyntaxVersion, isSkia: false)}.{className};");
            }
        }
        else
        {
            var isStandardElement = ObjectFinder.Self.GetStandardElement(instance.BaseType) != null;
            if(isStandardElement)
            {
                context.StringBuilder.AppendLine(
                    $"{context.Tabs}{_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)} = this.GetGraphicalUiElementByName(\"{instance.Name}\") as " +
                    $"global::{GetGueDerivingNamespace(context.ResolvedSyntaxVersion, isSkia: false)}.{GetClassNameForType(instance, context.VisualApi, context)};");

            }
            else
            {
                string? className = GetClassNameForType(instance, context.VisualApi, context, isFullyQualified:true);
                if (className == null) return;
                
                context.StringBuilder.AppendLine(
                    $"{context.Tabs}{_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)} = this.GetGraphicalUiElementByName(\"{instance.Name}\") as " +
                    // do not prefix global::MonoGameGum... because this is a custom component
                    $"{className};");
            }
        }
    }

    // Variable assignments skip these, and only InteractiveGue has them as properties, so a standard's default sets
    // them apart from the other values. Each maps to the value InteractiveGue's constructor gives it.
    private static readonly Dictionary<string, bool> StandardDefaultsSetByName = new Dictionary<string, bool>
    {
        ["HasEvents"] = false, ["ExposeChildrenEvents"] = true, ["RaiseChildrenEventsOutsideOfBounds"] = false,
    };

    // The standards whose runtime is an InteractiveGue on every backend, and those whose runtime never is. Circle
    // and Rectangle are one only on Skia.
    internal static readonly HashSet<string> AlwaysInteractiveStandards = new HashSet<string> { "Container", "NineSlice", "Text" };
    private static readonly HashSet<string> NeverInteractiveStandards = new HashSet<string> { "Sprite" };

    // instanceName is the child, or the root visual when context.Instance is null.
    private void FillWithStandardDefaultsInCode(List<VariableSave> defaults, string instanceName, string standardName,
        CodeGenerationContext context, VisualApi visualApi)
    {
        string tabs = context.Tabs;
        context.StringBuilder.AppendLine($"{tabs}if ({instanceName}.ElementSave != null)");
        context.StringBuilder.AppendLine($"{tabs}{{");
        context.TabCount++;
        string local = (context.Instance == null ? "root" : _codeGenerationNameVerifier.ToCSharpMemberName(context.Instance.Name)) + "Interactive";
        var setsIfInteractive = new List<string>();
        foreach (VariableSave variable in defaults.Where(item => StandardDefaultsSetByName.ContainsKey(item.GetRootName())))
        {
            string name = variable.GetRootName();
            bool value = true.Equals(variable.Value);
            string valueText = value ? "true" : "false";
            // StandardConstructorBaseline already left out the values these constructors hold.
            if (AlwaysInteractiveStandards.Contains(standardName))
            {
                context.StringBuilder.AppendLine($"{context.Tabs}{context.CodePrefixNoTabs}.{name} = {valueText};");
            }
            // On a runtime without the member, a set by name only records the value for a variable reference to
            // read, and a reference reading an unrecorded value falls back to the authored one, which is this value.
            // Where Circle and Rectangle are InteractiveGue (Skia), their constructor leaves its default untouched.
            else if (NeverInteractiveStandards.Contains(standardName) || StandardDefaultsSetByName[name] == value)
            {
                continue;
            }
            else
            {
                setsIfInteractive.Add($"{local}.{name} = {valueText};");
            }
        }
        if (setsIfInteractive.Count > 0)
        {
            string sets = setsIfInteractive.Count == 1 ? setsIfInteractive[0] : "{ " + string.Join(" ", setsIfInteractive) + " }";
            context.StringBuilder.AppendLine($"{context.Tabs}if ((object){context.CodePrefixNoTabs} is global::Gum.Wireframe.InteractiveGue {local}) {sets}");
        }
        List<VariableSave> typed = defaults.Where(item => !StandardDefaultsSetByName.ContainsKey(item.GetRootName())).ToList();
        if (context.Instance != null)
        {
            FillWithVariableAssignments(context, context.StringBuilder, typed);
        }
        else
        {
            FillWithRootVariableAssignments(typed, visualApi, context.StringBuilder, context);
        }
        context.TabCount--;
        context.StringBuilder.AppendLine($"{tabs}}}");
    }

    // A generated root starts from its base standard's default state, as a by-name build does (#8646): typed sets
    // where GetStandardDefaultsToSetInCode can make them, otherwise the standard's default state applied by name.
    // A root deriving from a generated class gets them from its base class's constructor.
    private void FillWithRootStandardDefaults(VisualApi visualApi, string rootVisual, CodeGenerationContext context)
    {
        ElementSave element = context.Element;
        if (context.ResolvedSyntaxVersion < 9 || element is not ComponentSave ||
            DoesElementInheritFromCodeGeneratedElement(element, context.CodeOutputProjectSettings) ||
            ObjectFinder.Self.GetRootStandardElementSave(element) is not StandardElementSave standard)
        {
            return;
        }
        // An InteractiveGue holding a Sprite or shape renderable (#8707) gets none of the values that standard's
        // runtime constructor sets, so it takes the whole default state by name, as a by-name build does.
        List<VariableSave>? defaults = context.RootNonInteractiveStandardName != null
            ? null
            : GetStandardDefaultsToSetInCode(standard, null, context);
        if (defaults == null)
        {
            string tabs = context.Tabs;
            context.StringBuilder.AppendLine($"{tabs}if ({rootVisual}.ElementSave != null)");
            context.StringBuilder.AppendLine($"{tabs}{{");
            context.StringBuilder.AppendLine($"{tabs}    var standardElement = ObjectFinder.Self.GetStandardElement(\"{standard.Name}\");");
            context.StringBuilder.AppendLine($"{tabs}    if (standardElement?.DefaultState != null) " +
                $"global::GumRuntime.ElementSaveExtensions.SetVariablesRecursively({rootVisual}, standardElement, standardElement.DefaultState);");
            context.StringBuilder.AppendLine($"{tabs}}}");
        }
        else if (defaults.Count > 0)
        {
            // A Gum Forms Visual is typed InteractiveGue, which lacks setters some Container values need
            // (IsRenderTarget); this constructor created it as a ContainerRuntime.
            string? previousThisPrefix = context.ThisPrefix;
            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms && standard.Name == "Container")
            {
                context.ThisPrefix = $"((global::{GetGueDerivingNamespace(context.ResolvedSyntaxVersion, isSkia: false)}.ContainerRuntime){rootVisual})";
            }
            FillWithStandardDefaultsInCode(defaults, rootVisual, standard.Name, context, visualApi);
            context.ThisPrefix = previousThisPrefix;
        }
    }

    // From syntax version 9, a standard child gets its standard's default state as typed sets instead of
    // SetInitialState(), which applies the state by name (#8615). The sets leave out the values every runtime's
    // constructor already produces: a variable StandardConstructorBaseline lists, holding its stock value. Null keeps
    // SetInitialState(): an older runtime, a standard without a baseline, a state with a non-empty variable list
    // (references, polygon points), or a variable the stock state does not have (a legacy project), which may have
    // no typed property.
    private static List<VariableSave>? GetStandardDefaultsToSetInCode(StandardElementSave standard, InstanceSave? instance, CodeGenerationContext context)
    {
        StateSave? state = standard.DefaultState;
        StateSave? stock = StandardElementsManager.Self.TryGetDefaultStateFor(standard.Name, throwExceptionOnMissing: false);
        if (context.ResolvedSyntaxVersion < 9 || state == null || stock == null ||
            state.VariableLists.Any(list => list.ValueAsIList?.Count > 0) ||
            !global::GumRuntime.StandardConstructorBaseline.SetByConstructor.TryGetValue(standard.Name, out HashSet<string>? setByConstructor))
        {
            return null;
        }
        var toSet = new List<VariableSave>();
        foreach (VariableSave variable in state.Variables)
        {
            // Tool-only flags older projects still save; the runtime has no member for them, and an instance's
            // assignment of them is skipped too (GetCodeLine).
            // A variable newer than the target runtime has no member to set (#8587).
            // A null is left out even for a nullable type: a constructed standard already holds null there (#7662).
            if (!variable.SetsValue || variable.Value == null ||
                variable.Name == "IsOverrideInCodeGen" || variable.Name == "IsXamarinFormsControl" ||
                !IsRootNameSupportedBySyntaxVersion(variable.Name, context.ResolvedSyntaxVersion))
            {
                continue;
            }
            VariableSave? stockVariable = stock.GetVariableSave(variable.Name);
            if (stockVariable == null || !string.IsNullOrEmpty(variable.SourceObject))
            {
                return null;
            }
            if (setByConstructor.Contains(variable.Name) &&
                global::GumRuntime.StandardDefaultDelta.ValuesMatch(stockVariable.Value, variable.Value))
            {
                continue;
            }
            toSet.Add(new VariableSave
            {
                Name = instance == null ? variable.Name : instance.Name + "." + variable.Name,
                Type = variable.Type,
                Value = variable.Value,
                SetsValue = true,
            });
        }
        return toSet;
    }

    private void FillWithInstanceInstantiation(CodeGenerationContext context)
    {
        var instance = context.Instance!;

        var baseElement = Gum.Managers.ObjectFinder.Self.GetElementSave(instance);

        ///////////////////////Early Out//////////////////////////////
        if(baseElement == null)
        {
            return;
        }
        //////////////////////End Early Out///////////////////////////
        var instanceName = _codeGenerationNameVerifier.ToCSharpMemberName(instance.Name);

        var strippedType = instance.BaseType;
        if (strippedType.Contains("/"))
        {
            strippedType = strippedType.Substring(strippedType.LastIndexOf("/") + 1);
        }

        var visualApi = GetVisualApiForInstance(instance, context.Element);

        var tabs = context.Tabs;

        var isInstanceStandard = ObjectFinder.Self.GetStandardElement(instance.BaseType) != null;
        if(context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Skia)
        {
            if(isInstanceStandard)
            {
                context.StringBuilder.AppendLine($"{tabs}{instanceName} = new global::{GetGueDerivingNamespace(context.ResolvedSyntaxVersion, isSkia: true)}.{GetClassNameForType(instance, visualApi, context)}();");
            }
            else
            {
                context.StringBuilder.AppendLine($"{tabs}{instanceName} = new {GetClassNameForType(instance, visualApi, context, isFullyQualified:true)}();");
            }
        }
        else
        {
            if(isInstanceStandard)
            {
                context.StringBuilder.AppendLine($"{tabs}{instanceName} = new global::{GetGueDerivingNamespace(context.ResolvedSyntaxVersion, isSkia: false)}.{GetClassNameForType(instance, visualApi, context)}();");
            }
            else
            {
                // todo - eventually we may want to prefix the expected namespace?
                context.StringBuilder.AppendLine($"{tabs}{instanceName} = new {GetClassNameForType(instance, visualApi, context, isFullyQualified:true)}();");
            }

        }

        if (context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
        {
            var instanceElement = ObjectFinder.Self.GetElementSave(instance);
            if (instanceElement is StandardElementSave)
            {
                // We could do some kind of caching to speed this up? Fortunately there aren't a lot of ElementSaves in a typical project
                context.StringBuilder.AppendLine($"{tabs}{instanceName}.ElementSave = ObjectFinder.Self.GetStandardElement(\"{instanceElement.Name}\");");
                // Background.AddStatesAndCategoriesRecursivelyToGue(Background.ElementSave);
                context.StringBuilder.AppendLine($"{tabs}if ({instanceName}.ElementSave != null) {instanceName}.AddStatesAndCategoriesRecursivelyToGue({instanceName}.ElementSave);");

                List<VariableSave>? defaultsInCode = GetStandardDefaultsToSetInCode((StandardElementSave)instanceElement, instance, context);
                if (defaultsInCode == null)
                {
                    context.StringBuilder.AppendLine($"{tabs}if ({instanceName}.ElementSave != null) {instanceName}.SetInitialState();");
                }
                else if (defaultsInCode.Count > 0)
                {
                    FillWithStandardDefaultsInCode(defaultsInCode, instanceName, instanceElement.Name, context, visualApi);
                }

                // #2775 — SetInitialState applies the legacy default state, whose single-color
                // variables route to the stroke slot on the collapsed runtimes (#2938 semantics).
                // Re-establish the legacy shape's default visual; explicit instance variables
                // follow in ApplyDefaultVariables and override these.
                if (instanceElement is StandardElementSave standardInstanceElement &&
                    _collapsedShapeLogic.ShouldCollapse(standardInstanceElement.Name, context.ResolvedSyntaxVersion, context.CodeOutputProjectSettings))
                {
                    bool effectiveIsFilled = _collapsedShapeLogic.GetEffectiveIsFilled(context.Element, instance, standardInstanceElement);
                    foreach (string assignment in _collapsedShapeLogic.GetBaselineAssignments(standardInstanceElement.Name, effectiveIsFilled))
                    {
                        context.StringBuilder.AppendLine($"{tabs}{instanceName}.{assignment}");
                    }
                }
            }

            if (BuildsLikeByName(context))
            {
                // Like a by-name build: the child is fully created, knows the element containing it and is
                // tagged with its InstanceSave, so references inside the component reach it (#8629, #8630).
                // A component instance's own constructor has already ended it fully created.
                bool isStandard = instanceElement is StandardElementSave;
                bool isFormsObject = !isStandard && context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms;
                string instanceVisual = isFormsObject ? instanceName + ".Visual" : instanceName;
                string rootVisual = GetRootVisual(context);
                if (isStandard)
                {
                    context.StringBuilder.AppendLine($"{tabs}{instanceVisual}.AfterFullCreation();");
                }
                context.StringBuilder.AppendLine($"{tabs}{instanceVisual}.Tag = {rootVisual}.ElementSave?.GetInstance(\"{instance.Name}\");");
                context.StringBuilder.AppendLine($"{tabs}{instanceVisual}.ElementGueContainingThis = {rootVisual};");
            }
        }

        var shouldSetBinding =
            visualApi == VisualApi.XamarinForms && context.Element.DefaultState!.Variables.Any(item => !string.IsNullOrEmpty(item.ExposedAsName) && item.SourceObject == instance.Name);
        // If it's xamarin forms and we have exposed variables, then let's set up binding to this
        if (shouldSetBinding)
        {
            context.StringBuilder.AppendLine($"{tabs}{instanceName}.BindingContext = this;");
        }


        if (visualApi == VisualApi.Gum && baseElement != null)
        {
            // Use instance.Name so it is "raw"
            context.StringBuilder.AppendLine($"{tabs}{instanceName}.Name = \"{instance.Name}\";");
        }

        if (visualApi == VisualApi.XamarinForms)
        {
            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui || context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.XamarinForms)
            {
                // If defined by base, then the automation ID will already be set there, and 
                // Xamarin.Forms doesn't like an automation ID being set 2x
                if (instance.DefinedByBase == false)
                {
                    // Use instance.Name so it is "raw"
                    context.StringBuilder.AppendLine($"{tabs}{instanceName}.AutomationId = \"{instance.Name}\";");
                }

                if (IsOfXamarinFormsType(instance, "ActivityIndicator"))
                {
                    // If we don't do this, it is invisible which is confusing for the user...
                    context.StringBuilder.AppendLine($"{tabs}{instanceName}.IsRunning = true;");
                }
            }
        }
    }

    #endregion

    #region Register (MonoGame)

    private void RegisterRuntimeType(CodeGenerationContext context)
    {

        var outputLibrary = context.CodeOutputProjectSettings.OutputLibrary;

        if (outputLibrary == OutputLibrary.GumForms)
        {
            var builder = context.StringBuilder;

            AppendStartupInitializerAttribute(builder, context.Tabs, "[global::System.Runtime.CompilerServices.ModuleInitializer]");
            var registerRuntimeTypeBase = ObjectFinder.Self.GetElementSave(context.Element.BaseType);
            var registerRuntimeTypeNewModifier = registerRuntimeTypeBase is ComponentSave ? "new " : "";
            builder.AppendLine(context.Tabs + $"public static {registerRuntimeTypeNewModifier}void RegisterRuntimeType()");
            builder.AppendLine(context.Tabs + "{");
            context.TabCount++;



            var className = GetClassNameForType(context.Element, context.VisualApi, context);




            builder.AppendLine(context.Tabs + "var template = new global::Gum.Forms.VisualTemplate((vm, createForms) =>");
            builder.AppendLine(context.Tabs + "{");
            context.TabCount++;

            if(context.BaseStandardRuntimeTypeName is string rootRuntimeTypeName)
            {
                builder.AppendLine(context.Tabs + $"var visual = new {rootRuntimeTypeName}();");
            }
            else if (context.RootNonInteractiveStandardName != null)
            {
                // No renderable yet, so SetGraphicalUiElement creates the Sprite or shape one, as a by-name build
                // does for its DefaultFromFile runtime (#8707).
                builder.AppendLine(context.Tabs + "var visual = new global::Gum.Wireframe.InteractiveGue();");
            }
            else
            {
                builder.AppendLine(context.Tabs + $"var visual = new global::{GetGueDerivingNamespace(context.ResolvedSyntaxVersion, isSkia: false)}.ContainerRuntime();");
            }


            if (context.Element is ScreenSave)
            {
                // A screen only holds its children, so by default it must not claim the cursor over its empty
                // area (#8682). Set before the file's variables and the Forms constructor (CustomInitialize),
                // so a HasEvents either of them sets wins (#8750).
                builder.AppendLine(context.Tabs + "visual.HasEvents = false;");
            }

            builder.AppendLine(context.Tabs + $"var element = {GetElementLookup(context, context.Element)};");


            builder.AppendLine(context.Tabs +
                $"element.SetGraphicalUiElement(visual, global::RenderingLibrary.SystemManagers.Default);");

            if (context.Element is ScreenSave)
            {
                // Set after the file's variables, so a screen fills its parent whatever size its file has, and
                // before the Forms constructor (CustomInitialize), so a size set there wins (#9472).
                builder.AppendLine(context.Tabs + "visual.Width = 0;");
                builder.AppendLine(context.Tabs + "visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
                builder.AppendLine(context.Tabs + "visual.Height = 0;");
                builder.AppendLine(context.Tabs + "visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
            }

            builder.AppendLine(context.Tabs +
                $"if(createForms) visual.FormsControlAsObject = new {className}(visual);");

            builder.AppendLine(context.Tabs + "return visual;");

            context.TabCount--;
            builder.AppendLine(context.Tabs + "});");

            builder.AppendLine(context.Tabs +
                $"global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates" +
                $"[typeof({className})] = template;");

            string? formsType = GetDefaultFormsTemplateType(context.Element, context.BehaviorsDisabled);
            if (formsType != null)
            {
                builder.AppendLine(context.Tabs +
                    $"global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof({formsType})] = template;");
            }
            if (IsDefaultSubmenuPopupComponent(context))
            {
                builder.AppendLine(context.Tabs +
                    "global::Gum.Forms.Controls.MenuItem.DefaultSubmenuPopupTemplate = template;");
            }

            builder.AppendLine(context.Tabs +
                $"ElementSaveExtensions.RegisterGueInstantiation(\"{context.Element.Name}\", () => ");
            builder.AppendLine(context.Tabs + "{");
            context.TabCount++;

            builder.AppendLine(context.Tabs + "var gue = template.CreateContent(null, true) as InteractiveGue;");
            builder.AppendLine(context.Tabs + "return gue;");

            context.TabCount--;
            builder.AppendLine(context.Tabs + "});");

            context.TabCount--;
            builder.AppendLine(context.Tabs + "}");
        }

        else if (UsesUnifiedGumRuntime(outputLibrary)
            // Other objects could still be instantiating this object by component, so let's register the type no matter
            // how it's generated:
            // && context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FindByName
            )
        {
            var builder = context.StringBuilder;

            AppendStartupInitializerAttribute(builder, context.Tabs, "[global::System.Runtime.CompilerServices.ModuleInitializer]");
            var registerRuntimeTypeBase = ObjectFinder.Self.GetElementSave(context.Element.BaseType);
            var registerRuntimeTypeNewModifier = registerRuntimeTypeBase is ComponentSave ? "new " : "";
            builder.AppendLine(context.Tabs + $"public static {registerRuntimeTypeNewModifier}void RegisterRuntimeType()");
            builder.AppendLine(context.Tabs + "{");
            context.TabCount++;

            var className = GetClassNameForType(context.Element, context.VisualApi, context);

            builder.AppendLine(context.Tabs + $"global::GumRuntime.ElementSaveExtensions.RegisterGueInstantiationType(\"{context.Element.Name}\", typeof({className}));");

            string? formsType = GetDefaultFormsTemplateType(context.Element, context.BehaviorsDisabled);
            if (formsType != null)
            {
                // DefaultFormsComponents is obsolete and reflects the constructor (not trim-safe), so
                // syntax version 1+ gets a template that calls the same (bool, bool) constructor directly.
                if (context.ResolvedSyntaxVersion >= 1)
                {
                    builder.AppendLine(context.Tabs +
                        $"global::Gum.Forms.Controls.FrameworkElement.DefaultFormsTemplates[typeof({formsType})] = " +
                        $"new global::Gum.Forms.VisualTemplate((vm, createForms) => new {className}(fullInstantiation: true, tryCreateFormsObject: createForms));");
                }
                else
                {
                    builder.AppendLine(context.Tabs +
                        $"global::Gum.Forms.Controls.FrameworkElement.DefaultFormsComponents[typeof({formsType})] = typeof({className});");
                }
            }
            if (IsDefaultSubmenuPopupComponent(context))
            {
                builder.AppendLine(context.Tabs +
                    "global::Gum.Forms.Controls.MenuItem.DefaultSubmenuPopupTemplate = " +
                    $"new global::Gum.Forms.VisualTemplate((vm, createForms) => new {className}(fullInstantiation: true, tryCreateFormsObject: createForms));");
            }

            context.TabCount--;
            builder.AppendLine(context.Tabs + "}");
        }
    }

    #endregion

    #region Gum Forms (MonoGame)

    private static void GetFormsTypeFromBehaviors(ElementSave element, bool behaviorsDisabled, out string? formsType, out ElementBehaviorReference? behavior)
    {
        if (behaviorsDisabled)
        {
            formsType = null;
            behavior = null;
            return;
        }

        GetGumFormsTypeFromBehaviors(element, out formsType, out behavior);
    }

    internal static void GetGumFormsTypeFromBehaviors(ElementSave element, out string? formsType, out ElementBehaviorReference? behavior)
    {
        formsType = null;
        behavior = null;
        var behaviors = element?.Behaviors;

        if (behaviors != null)
        {
            foreach (var possibleBehavior in behaviors)
            {
                if (possibleBehavior.BehaviorName != null && BehaviorGumFormsTypes.ContainsKey(possibleBehavior.BehaviorName))
                {
                    formsType = BehaviorGumFormsTypes[possibleBehavior.BehaviorName];
                    behavior = possibleBehavior;
                    break;
                }
            }
        }
    }

    // The Forms type an element registers itself as the default template for: the type its behavior maps to,
    // when the element is that behavior's default implementation. Null when it registers nothing.
    private static string? GetDefaultFormsTemplateType(ElementSave element, bool behaviorsDisabled)
    {
        GetFormsTypeFromBehaviors(element, behaviorsDisabled, out string? formsType, out ElementBehaviorReference? behaviorReference);
        if (formsType == null || BehaviorsWithoutDefaultFormsTemplate.Contains(behaviorReference!.BehaviorName!))
        {
            return null;
        }
        BehaviorSave? behavior = ObjectFinder.Self.GetBehavior(behaviorReference);
        return behavior?.DefaultImplementation == element.Name ? formsType : null;
    }

    // True for the MenuItemSubmenuPopupBehavior's default implementation, which generated code makes the
    // popup of every MenuItem (#6741). Older runtimes have no MenuItem.DefaultSubmenuPopupTemplate.
    private static bool IsDefaultSubmenuPopupComponent(CodeGenerationContext context)
    {
        if (context.ResolvedSyntaxVersion < 6)
        {
            return false;
        }
        GetFormsTypeFromBehaviors(context.Element, context.BehaviorsDisabled, out _, out ElementBehaviorReference? behaviorReference);
        if (behaviorReference?.BehaviorName != StandardFormsBehaviorNames.MenuItemSubmenuPopupBehaviorName)
        {
            return false;
        }
        return ObjectFinder.Self.GetBehavior(behaviorReference)?.DefaultImplementation == context.Element.Name;
    }

    // Behaviors whose component derives from a Forms type without being that type's default visual. A
    // MenuItemSubmenuPopup is ScrollViewer-backed, but registering it for typeof(ScrollViewer) would replace
    // the project's ScrollViewer component for every ScrollViewer (#6730).
    static readonly HashSet<string> BehaviorsWithoutDefaultFormsTemplate = new HashSet<string>
    {
        StandardFormsBehaviorNames.MenuItemSubmenuPopupBehaviorName,
    };

    static Dictionary<string, string> BehaviorGumFormsTypes = new Dictionary<string, string>()
    {
        { StandardFormsBehaviorNames.ButtonBehaviorName, "global::Gum.Forms.Controls.Button" },
        { StandardFormsBehaviorNames.CheckBoxBehaviorName, "global::Gum.Forms.Controls.CheckBox" },
        { StandardFormsBehaviorNames.ColorPickerBehaviorName, "global::Gum.Forms.Controls.ColorPicker" },
        { StandardFormsBehaviorNames.ComboBoxBehaviorName, "global::Gum.Forms.Controls.ComboBox" },
        { StandardFormsBehaviorNames.DialogBoxBehaviorName, "global::Gum.Forms.Controls.Games.DialogBox" },
        { StandardFormsBehaviorNames.ExpanderBehaviorName, "global::Gum.Forms.Controls.Expander" },
        { StandardFormsBehaviorNames.ItemsControlBehaviorName, "global::Gum.Forms.Controls.ItemsControl" },
        { StandardFormsBehaviorNames.LabelBehaviorName, "global::Gum.Forms.Controls.Label" },
        { StandardFormsBehaviorNames.ListBoxBehaviorName, "global::Gum.Forms.Controls.ListBox" },
        { StandardFormsBehaviorNames.ListBoxItemBehaviorName, "global::Gum.Forms.Controls.ListBoxItem" },
        { StandardFormsBehaviorNames.MenuBehaviorName, "global::Gum.Forms.Controls.Menu" },
        { StandardFormsBehaviorNames.MenuItemBehaviorName, "global::Gum.Forms.Controls.MenuItem" },
        { StandardFormsBehaviorNames.MenuItemSubmenuPopupBehaviorName, "global::Gum.Forms.Controls.ScrollViewer" },
        { StandardFormsBehaviorNames.PanelBehaviorName, "global::Gum.Forms.Controls.Panel" },
        { StandardFormsBehaviorNames.PasswordBoxBehaviorName, "global::Gum.Forms.Controls.PasswordBox" },
        { StandardFormsBehaviorNames.ProgressBarBehaviorName, "global::Gum.Forms.Controls.ProgressBar" },
        { StandardFormsBehaviorNames.RadioButtonBehaviorName, "global::Gum.Forms.Controls.RadioButton" },
        { StandardFormsBehaviorNames.ScrollBarBehaviorName, "global::Gum.Forms.Controls.ScrollBar" },
        { StandardFormsBehaviorNames.ScrollViewerBehaviorName, "global::Gum.Forms.Controls.ScrollViewer" },
        { StandardFormsBehaviorNames.SliderBehaviorName, "global::Gum.Forms.Controls.Slider" },
        { StandardFormsBehaviorNames.SplitterBehaviorName, "global::Gum.Forms.Controls.Splitter" },
        { StandardFormsBehaviorNames.StackPanelBehaviorName, "global::Gum.Forms.Controls.StackPanel" },
        { StandardFormsBehaviorNames.TabControlBehaviorName, "global::Gum.Forms.Controls.TabControl" },
        { StandardFormsBehaviorNames.TabItemBehaviorName, "global::Gum.Forms.Controls.TabItem" },
        { StandardFormsBehaviorNames.TabPageBehaviorName, "global::Gum.Forms.Controls.TabPage" },
        { StandardFormsBehaviorNames.TextBoxBehaviorName, "global::Gum.Forms.Controls.TextBox" },
        { StandardFormsBehaviorNames.ToggleBehaviorName, "global::Gum.Forms.Controls.ToggleButton" },
        { StandardFormsBehaviorNames.TooltipBehaviorName, "global::Gum.Forms.Controls.Tooltip" },
        { StandardFormsBehaviorNames.UserControlBehaviorName, "global::Gum.Forms.Controls.UserControl" },
        { StandardFormsBehaviorNames.WindowBehaviorName, "global::Gum.Forms.Window" },
    };

    static void AddGumFormsMembers(CodeGenerationContext context)
    {
        if (!UsesUnifiedGumRuntime(context.CodeOutputProjectSettings.OutputLibrary)) return;

        GetFormsTypeFromBehaviors(context.Element, context.BehaviorsDisabled, out string? gumFormsType, out _);

        if (gumFormsType == null) return;

        var stringBuilder = context.StringBuilder;

        stringBuilder.AppendLine($"{context.Tabs}public {gumFormsType} FormsControl => FormsControlAsObject as {gumFormsType};");
        if (context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FindByName)
        {
            stringBuilder.AppendLine($"{context.Tabs}private bool {TryCreateFormsObjectField} = true;");
        }
    }

    #endregion

    #region Position / Size

    private static void ProcessXamarinFormsPositionAndSize(List<VariableSave> variablesToConsider, StateSave state, InstanceSave? instance, ElementSave container, StringBuilder stringBuilder, CodeGenerationContext context)
    {
        //////////////////Early out/////////////////////
        if (container is ScreenSave && instance == null)
        {
            // screens can't be positioned
            return;
        }
        /////////////// End Early Out/////////////
        
        string variablePrefix = instance?.Name == null ? "" : "" + instance.Name + ".";

        bool setsAny = GetIfStateSetsAnyPositionValues(state, variablePrefix, variablesToConsider);

        InstanceSave? parent = null;
        if (instance != null)
        {
            var parentName = state.GetValueRecursive(instance.Name + ".Parent") as string;
            if (!string.IsNullOrEmpty(parentName))
            {
                parent = container.GetInstance(parentName);
            }
        }

        string? parentType = parent?.BaseType;
        if (parent == null)
        {
            if (instance == null && context.VisualApi == VisualApi.XamarinForms)
            {
                // The most common layout is in a XamForms absolute layout so let's use that. This may also
                // contain values whcih are okay for stacklayout
                parentType = "/AbsoluteLayout";
            }
            else if (container is ScreenSave)
            {
                parentType = "/AbsoluteLayout";
            }
            else
            {
                parentType = container.BaseType;
            }
        }

        // Only run this code if any of the properties are set or if we're in default. Otherwise
        // categorized states may screw up the positioning of an object.
        if (setsAny || state == container.DefaultState)
        {
            var isParentAbsoluteLayout =
                parentType?.EndsWith("/AbsoluteLayout") == true;

            if (!isParentAbsoluteLayout && !string.IsNullOrEmpty(parentType))
            {
                var parentElementSave = ObjectFinder.Self.GetElementSave(parentType);
                if (parentElementSave != null)
                {

                    isParentAbsoluteLayout = IsOfXamarinFormsType(parentElementSave, "AbsoluteLayout");
                }
            }

            if (isParentAbsoluteLayout)
            {
                SetXamarinFormsLayoutPosition(variablesToConsider, state, context, stringBuilder, parentType);
            }
            else //if(parent?.BaseType?.EndsWith("/StackLayout") == true)
            {
                SetNonAbsoluteLayoutPosition(variablesToConsider, state, context, stringBuilder, parentType);
            }
        }

    }



    private static void SetNonAbsoluteLayoutPosition(List<VariableSave> variablesToConsider, StateSave defaultState, CodeGenerationContext context,
        StringBuilder stringBuilder, string? parentBaseType)
    {
        var variableFinder = new RecursiveVariableFinder(defaultState);

        var variablePrefix = context.GumVariablePrefix;

        bool setsAny = GetIfStateSetsAnyPositionValues(defaultState, variablePrefix, variablesToConsider);

        var isVariableOwnerAbsoluteLayout = false;
        if (context.Instance != null)
        {
            isVariableOwnerAbsoluteLayout = IsOfXamarinFormsType(context.Instance, "AbsoluteLayout");
        }
        else
        {
            isVariableOwnerAbsoluteLayout = IsOfXamarinFormsType(context.Element, "AbsoluteLayout");
        }
        var isContainedInStackLayout = parentBaseType?.EndsWith("/StackLayout") == true;

        #region Get recursive values for position and size
        var x = variableFinder.GetValue<float>(variablePrefix + "X");
        var y = variableFinder.GetValue<float>(variablePrefix + "Y");
        var width = variableFinder.GetValue<float>(variablePrefix + "Width");
        var height = variableFinder.GetValue<float>(variablePrefix + "Height");

        var xUnits = variableFinder.GetValue<PositionUnitType>(variablePrefix + "XUnits");
        var yUnits = variableFinder.GetValue<PositionUnitType>(variablePrefix + "YUnits");
        var widthUnits = variableFinder.GetValue<DimensionUnitType>(variablePrefix + "WidthUnits");
        var heightUnits = variableFinder.GetValue<DimensionUnitType>(variablePrefix + "HeightUnits");

        var xOrigin = variableFinder.GetValue<HorizontalAlignment>(variablePrefix + "XOrigin");
        var yOrigin = variableFinder.GetValue<VerticalAlignment>(variablePrefix + "YOrigin");

        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "X");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "Y");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "Width");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "Height");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "XUnits");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "YUnits");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "WidthUnits");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "HeightUnits");

        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "XOrigin");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "YOrigin");

        #endregion

        var codePrefix = context.CodePrefix;

        float leftMargin = 0;
        float rightMargin = 0;
        float topMargin = 0;
        float bottomMargin = 0;

        float leftPadding = 0;
        float rightPadding = 0;
        float topPadding = 0;
        float bottomPadding = 0;

        #region Apply WidthUnits

        if (widthUnits == DimensionUnitType.Absolute || widthUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            var multiple = "1.0f";
            if (widthUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
            {
                multiple = "global::RenderingLibrary.SystemManagers.GlobalFontScale";
            }
            if (AdjustPixelValuesForDensity)
            {
                multiple += "/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
            }
            stringBuilder.AppendLine(
                $"{codePrefix}.WidthRequest = {width.ToString(CultureInfo.InvariantCulture)}f * {multiple};");
        }

        // In MAUI it seems like we need to -1 the WidthRequest if we are going to depend on the container and use margins:
        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
        {
            if (widthUnits == DimensionUnitType.RelativeToParent)
            {
                stringBuilder.AppendLine($"{codePrefix}.WidthRequest = -1;");
            }
        }

        #endregion

        #region Apply HeightUnits

        if (heightUnits == DimensionUnitType.Absolute || heightUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            var multiple = "1.0f";

            if (heightUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
            {
                multiple = "global::RenderingLibrary.SystemManagers.GlobalFontScale";
            }
            if (AdjustPixelValuesForDensity)
            {
                multiple += "/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
            }

            stringBuilder.AppendLine(
                $"{codePrefix}.HeightRequest = {height.ToString(CultureInfo.InvariantCulture)}f * {multiple};");
        }
        else if (heightUnits == DimensionUnitType.RelativeToChildren)
        {
            if (isVariableOwnerAbsoluteLayout)
            {
                stringBuilder.AppendLine(context.Tabs + $"Intentional error: The object {context.Instance?.Name ?? "this"} height depends on its children, but it is an absolute layout. Use a StackLayout instead!");
            }
        }

        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
        {
            if (heightUnits == DimensionUnitType.RelativeToParent)
            {
                stringBuilder.AppendLine($"{codePrefix}.HeightRequest = -1;");
            }
        }

        // If it's in a stack layout and it uses a height request of RelativeToParent, generate a compile error. This is not allowed!
        if (heightUnits == DimensionUnitType.RelativeToParent && isContainedInStackLayout)
        {
            stringBuilder.AppendLine(context.Tabs +
                $"Intentional compile error - the object {context.Instance?.Name ?? context.Element.Name} has a parent which is not an absolute layout, but its height is RelativeToContainer. This is not allowed in Xamarin Forms. The parent should be an Absolute layout in this case.");
        }
        #endregion



        #region Apply XUnits

        if (xUnits == PositionUnitType.PixelsFromLeft)
        {
            leftMargin = x;
        }
        if (xUnits == PositionUnitType.PixelsFromLeft && widthUnits == DimensionUnitType.RelativeToParent)
        {
            rightMargin = -width - x;
        }
        if (xUnits == PositionUnitType.PixelsFromCenterX &&
            xOrigin == HorizontalAlignment.Center)
        {
            if (widthUnits == DimensionUnitType.RelativeToParent)
            {
                leftMargin = x - width / 2.0f;
                rightMargin = -x - width / 2.0f;
            }
            else if (widthUnits == DimensionUnitType.Absolute ||
                widthUnits == DimensionUnitType.RelativeToChildren ||
                widthUnits == DimensionUnitType.AbsoluteMultipliedByFontScale ||
                widthUnits == DimensionUnitType.MaintainFileAspectRatio ||
                widthUnits == DimensionUnitType.PercentageOfOtherDimension ||
                widthUnits == DimensionUnitType.PercentageOfSourceFile ||
                widthUnits == DimensionUnitType.Ratio
                )
            {
                // Vic says - not sure why but we have to 2x the margin here...
                leftMargin = x * 2;
            }
        }
        else if (xUnits == PositionUnitType.PixelsFromRight && xOrigin == HorizontalAlignment.Right)
        {
            rightMargin = -x;
            if (widthUnits == DimensionUnitType.RelativeToParent)
            {
                leftMargin = -width;
            }
        }

        #endregion

        #region Apply YUnits

        if (yUnits == PositionUnitType.PixelsFromTop)
        {
            topMargin = y;
            if (heightUnits == DimensionUnitType.RelativeToChildren)
            {
                if (isContainedInStackLayout == false)
                {
                    // If it's a stack layout, we don't want to subtract from here.
                    // Update Feb 14, 2022
                    // Not sure why we subtract the height...
                    //bottomMargin = -height - y;
                    // If a Gum object is relative to children with
                    // a height of 10, that means it should be 10 units
                    // bigger than its children, so we should add 10
                    // Update November 16, 2022
                    // Why do we subtract the Y value? Shouldn't it just be
                    // whatever the extra height? Not sure if it should be in all situations
                    // or only when YOrigin is top, so let's be safe and check to only change the
                    // one case:
                    if (yOrigin == VerticalAlignment.Top)
                    {
                        bottomMargin = height;
                    }
                    else
                    {
                        bottomMargin = height - y;
                    }
                }
                else
                {
                    // in a stack layout, so give the margin according to the y origin:
                    if (yOrigin == VerticalAlignment.Top)
                    {
                        // Adding a margin will move the next item after this, but it doesn't make "this" bigger...
                        //bottomMargin = height;
                        //... so instead, we use padding
                        bottomPadding = height;
                    }
                    else if (yOrigin == VerticalAlignment.Center)
                    {
                        // does this need padding...?
                        topMargin += height / 2.0f;
                        bottomMargin = height / 2.0f;
                    }
                    else if (yOrigin == VerticalAlignment.Bottom)
                    {
                        //... or this?
                        topMargin += height;
                    }
                }
            }
        }
        if (yUnits == PositionUnitType.PixelsFromCenterY &&
            yOrigin == VerticalAlignment.Center)
        {
            if (heightUnits == DimensionUnitType.RelativeToParent)
            {
                topMargin = y - height / 2.0f;
                bottomMargin = -y - height / 2.0f;
            }
            // else - should we copy the code above for width units?
        }

        #endregion

        if (isVariableOwnerAbsoluteLayout && heightUnits == DimensionUnitType.RelativeToChildren)
        {
            stringBuilder.AppendLine($"Error: The object {context.Instance?.ToString() ?? context.Element?.ToString()} uses a HeightUnits of RelativeToChildren, but it is an AbsoluteLayout which is not supported in Xamarin.Forms");
        }

        if (setsAny)
        {
            if (AdjustPixelValuesForDensity)
            {
                stringBuilder.AppendLine($"{codePrefix}.Margin = new Thickness(" +
                    $"{leftMargin.ToString(CultureInfo.InvariantCulture)}/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density, " +
                    $"{topMargin.ToString(CultureInfo.InvariantCulture)}/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density, " +
                    $"{rightMargin.ToString(CultureInfo.InvariantCulture)}/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density, " +
                    $"{bottomMargin.ToString(CultureInfo.InvariantCulture)}/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density);");

            }
            else
            {
                stringBuilder.AppendLine($"{codePrefix}.Margin = new Thickness(" +
                    $"{leftMargin.ToString(CultureInfo.InvariantCulture)}, " +
                    $"{topMargin.ToString(CultureInfo.InvariantCulture)}, " +
                    $"{rightMargin.ToString(CultureInfo.InvariantCulture)}, " +
                    $"{bottomMargin.ToString(CultureInfo.InvariantCulture)});");
            }
        }

        #region Write Padding
        var hasPadding = topPadding != 0 || leftPadding != 0 || rightPadding != 0 || bottomPadding != 0;
        if (hasPadding)
        {
            stringBuilder.AppendLine($"{codePrefix}.Padding = new Thickness(" +
                $"{leftPadding.ToString(CultureInfo.InvariantCulture)}, " +
                $"{topPadding.ToString(CultureInfo.InvariantCulture)}, " +
                $"{rightPadding.ToString(CultureInfo.InvariantCulture)}, " +
                $"{bottomPadding.ToString(CultureInfo.InvariantCulture)});");
        }
        #endregion

        #region Write HorizontalOptions
        if (widthUnits == DimensionUnitType.Absolute || widthUnits == DimensionUnitType.RelativeToChildren || widthUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            if (setsAny)
            {
                if (xUnits == PositionUnitType.PixelsFromCenterX && xOrigin == HorizontalAlignment.Center)
                {
                    stringBuilder.AppendLine(
                        $"{codePrefix}.HorizontalOptions = LayoutOptions.Center;");
                }
                else if (xUnits == PositionUnitType.PixelsFromRight && xOrigin == HorizontalAlignment.Right)
                {
                    stringBuilder.AppendLine(
                        $"{codePrefix}.HorizontalOptions = LayoutOptions.End;");
                }
                else
                {
                    stringBuilder.AppendLine(
                        $"{codePrefix}.HorizontalOptions = LayoutOptions.Start;");

                }
            }
        }
        else if (widthUnits == DimensionUnitType.RelativeToParent ||
            widthUnits == DimensionUnitType.PercentageOfParent)
        {
            stringBuilder.AppendLine(
                $"{codePrefix}.HorizontalOptions = LayoutOptions.Fill;");
        }

        #endregion

        #region Write Vertical Options

        if (heightUnits == DimensionUnitType.Absolute || heightUnits == DimensionUnitType.RelativeToChildren || heightUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            if (yUnits == PositionUnitType.PixelsFromCenterY && xOrigin == HorizontalAlignment.Center)
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.VerticalOptions = LayoutOptions.Center;");
            }
            else
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.VerticalOptions = LayoutOptions.Start;");
            }
        }
        else if (heightUnits == DimensionUnitType.RelativeToParent ||
            heightUnits == DimensionUnitType.PercentageOfParent)
        {
            stringBuilder.AppendLine(
                $"{codePrefix}.VerticalOptions = LayoutOptions.Fill;");
        }

        #endregion

        bool isVariableOwnerSkiaGumCanvasView = IsVariableOwnerSkiaGumCanvasView(ref context);

        if (isVariableOwnerSkiaGumCanvasView)
        {
            var generateAfterAutoSizeChanged = false;
            if (heightUnits == DimensionUnitType.RelativeToChildren)
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.AutoSizeHeightAccordingToContents = true;");

                if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
                {
                    // In maui if it's not at least 1 pixel height, it won't ever call its update call so it never gets resized
                    // We may want to have some kind of explicit call that resizes it outside of rendering, but this hooks into the
                    // existing system, so let's just do that:
                    stringBuilder.AppendLine($"{codePrefix}.HeightRequest = 1;");

                    // On IOS there's a bug where the page needs to be forcefully refreshed to handle the resize. This is a workaround. Not sure if we'll ever test this in the future to see  if it's fixed:
                    // This is Tula-specific so this will have to be generalized if anyone else uses this:
                    generateAfterAutoSizeChanged = true;
                }
            }
            if (widthUnits == DimensionUnitType.RelativeToChildren)
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.AutoSizeWidthAccordingToContents = true;");
                if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
                {
                    stringBuilder.Append($"{codePrefix}.WidthRequest = 1;");
                    generateAfterAutoSizeChanged = true;

                }
            }
            if (generateAfterAutoSizeChanged)
            {
                stringBuilder.AppendLine($"{codePrefix}.AfterAutoSizeChanged += () => (BioCheck.DependencyInjection.DiCommon.TryGet<BioCheck.Managers.BioCheckNavigation>().NavigationStack.LastOrDefault() as BioCheck.Pages.BioCheckPage).CallInvalidateMeasure();");
            }
        }
    }

    #region Const values
    const string WidthProportionalFlag = "AbsoluteLayoutFlags.WidthProportional";
    const string HeightProportionalFlag = "AbsoluteLayoutFlags.HeightProportional";
    const string XProportionalFlag = "AbsoluteLayoutFlags.XProportional";
    const string YProportionalFlag = "AbsoluteLayoutFlags.YProportional";
    #endregion

    private static void SetXamarinFormsLayoutPosition(List<VariableSave> variablesToConsider, StateSave state, CodeGenerationContext context, StringBuilder stringBuilder, string? parentBaseType)
    {
        var variableFinder = new RecursiveVariableFinder(state);

        var variablePrefix = context.GumVariablePrefix;

        // October 18, 2022
        // If an instance has
        // its position controlled
        // by a state, then the state
        // is responsible for doing the
        // layout. However, if we always
        // append the bounds text, then we
        // will overwrite the state setting.
        // Therefore, we should only do it if
        // a position-related value is set:
        bool setsAny = GetIfStateSetsAnyPositionValues(state, variablePrefix, variablesToConsider);

        var isVariableOwnerAbsoluteLayout = false;
        if (context.Instance != null)
        {
            isVariableOwnerAbsoluteLayout = IsOfXamarinFormsType(context.Instance, "AbsoluteLayout");
        }
        else
        {
            isVariableOwnerAbsoluteLayout = IsOfXamarinFormsType(context.Element, "AbsoluteLayout");
        }

        #region Get recursive values for position and size

        var x = variableFinder.GetValue<float>(variablePrefix + "X");
        var y = variableFinder.GetValue<float>(variablePrefix + "Y");
        var width = variableFinder.GetValue<float>(variablePrefix + "Width");
        var height = variableFinder.GetValue<float>(variablePrefix + "Height");
        var originalHeight = height;

        var xUnits = variableFinder.GetValue<PositionUnitType>(variablePrefix + "XUnits");
        var yUnits = variableFinder.GetValue<PositionUnitType>(variablePrefix + "YUnits");
        var widthUnits = variableFinder.GetValue<DimensionUnitType>(variablePrefix + "WidthUnits");
        var heightUnits = variableFinder.GetValue<DimensionUnitType>(variablePrefix + "HeightUnits");

        var xOrigin = variableFinder.GetValue<HorizontalAlignment>(variablePrefix + "XOrigin");
        var yOrigin = variableFinder.GetValue<VerticalAlignment>(variablePrefix + "YOrigin");

        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "X");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "Y");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "Width");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "Height");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "XUnits");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "YUnits");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "WidthUnits");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "HeightUnits");

        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "XOrigin");
        variablesToConsider.RemoveAll(item => item.Name == variablePrefix + "YOrigin");
        #endregion

        var codePrefix = context.CodePrefix;

        var proportionalFlags = new HashSet<string>();

        int leftMargin = 0;
        int topMargin = 0;
        int rightMargin = 0;
        int bottomMargin = 0;

        float leftPadding = 0;
        float rightPadding = 0;
        float topPadding = 0;
        float bottomPadding = 0;

        #region Apply WidthUnits

        if (widthUnits == DimensionUnitType.PercentageOfParent)
        {
            width /= 100.0f;
            proportionalFlags.Add(WidthProportionalFlag);
        }
        else if (widthUnits == DimensionUnitType.RelativeToParent)
        {
            if (xOrigin == HorizontalAlignment.Center)
            {
                // we'll achieve margins with offsets
                leftMargin = MathFunctions.RoundToInt(x - width / 2);
                rightMargin = MathFunctions.RoundToInt(-x - width / 2);
            }
            else if (xOrigin == HorizontalAlignment.Right)
            {
                rightMargin = MathFunctions.RoundToInt(-x - width);
                leftMargin = MathFunctions.RoundToInt(x - width);
            }
            else
            {
                // we'll achieve margins with offsets
                rightMargin = MathFunctions.RoundToInt(-x - width);
            }
            width = 1;
            proportionalFlags.Add(WidthProportionalFlag);
        }
        else if (widthUnits == DimensionUnitType.RelativeToChildren)
        {
            // in this case we want to auto-size, which is what -1 indicates
            width = -1;
        }

        #endregion

        #region Apply HeightUnits

        if (heightUnits == DimensionUnitType.PercentageOfParent)
        {
            height /= 100.0f;
            proportionalFlags.Add(HeightProportionalFlag);
        }
        else if (heightUnits == DimensionUnitType.RelativeToParent)
        {
            // just like width units, achieve this with margins:
            if (yOrigin == VerticalAlignment.Center)
            {
                topMargin = MathFunctions.RoundToInt(y - height / 2);
                bottomMargin = MathFunctions.RoundToInt(-y - height / 2);
            }
            else
            {
                bottomMargin = MathFunctions.RoundToInt(-y - height);
            }
            height = 1;
            proportionalFlags.Add(HeightProportionalFlag);
        }
        else if (heightUnits == DimensionUnitType.RelativeToChildren)
        {
            if (isVariableOwnerAbsoluteLayout)
            {
                stringBuilder.AppendLine(context.Tabs + $"Intentional error: The object {context.Instance?.Name ?? "this"} height depends on its children, but it is an absolute layout. Use a StackLayout instead!");
            }
            // see above on width relative to container for information
            height = -1;
        }

        #endregion

        var isContainedInStackLayout = parentBaseType?.EndsWith("/StackLayout") == true;


        #region Apply XUnits

        // special case
        // If we're using the center with x=0 we'll pretend it's the same as 50% 
        if (xUnits == PositionUnitType.PixelsFromCenterX
            // why does the width unit even matter? Should be the same regardless of width unit...
            //widthUnits == DimensionUnitType.Absolute && 
            )
        {
            // Always do this (instead of only when X==0), because the margins will offset from center
            //if (x == 0)
            // treat it like it's 50%:
            if (xOrigin == HorizontalAlignment.Left)
            {
                if (widthUnits == DimensionUnitType.Absolute)
                {
                    leftMargin += (int)(width / 2.0f);
                    rightMargin -= (int)(width / 2.0f);
                }
            }
            else if (xOrigin == HorizontalAlignment.Right)
            {
                if (widthUnits == DimensionUnitType.Absolute)
                {
                    leftMargin -= (int)(width / 2.0f);
                    rightMargin += (int)(width / 2.0f);
                }
            }

            // we know the x units so just add:
            leftMargin += (int)x;
            rightMargin -= (int)x;

            // add X before setting X to .5

            x = .5f;
            proportionalFlags.Add(XProportionalFlag);
        }
        // Xamarin forms uses a weird anchoring system to combine both position and anchor into one value. Gum splits those into two values
        // We need to convert from the gum units to xamforms units:
        // for now assume it's all %'s:

        else if (xUnits == PositionUnitType.PercentageWidth)
        {
            x /= 100.0f;

            if (widthUnits == DimensionUnitType.PercentageOfParent)
            {
                var adjustedCanvasWidth = 1 - width;
                if (adjustedCanvasWidth > 0)
                {
                    x /= adjustedCanvasWidth;
                }
            }
            proportionalFlags.Add(XProportionalFlag);
        }
        else if (xUnits == PositionUnitType.PixelsFromLeft)
        {
            if (widthUnits == DimensionUnitType.RelativeToParent)
            {
                leftMargin = MathFunctions.RoundToInt(x);
                x = 0;
            }

            if (xOrigin == HorizontalAlignment.Center)
            {
                if (widthUnits == DimensionUnitType.Absolute)
                {
                    leftMargin -= (int)(width / 2.0f);
                    rightMargin += (int)(width / 2.0f);
                }
            }
            else if (xOrigin == HorizontalAlignment.Right)
            {
                if (widthUnits == DimensionUnitType.Absolute)
                {
                    leftMargin -= (int)(width);
                    rightMargin += (int)(width);
                }
            }
        }
        else if (xUnits == PositionUnitType.PixelsFromRight)
        {
            if (xOrigin == HorizontalAlignment.Right)
            {
                rightMargin = MathFunctions.RoundToInt(-x);
            }
            else if (xOrigin == HorizontalAlignment.Center)
            {
                if (widthUnits == DimensionUnitType.Absolute)
                {
                    rightMargin = MathFunctions.RoundToInt(-x - width / 2);
                    leftMargin = MathFunctions.RoundToInt(x + width / 2);
                }
            }
            else if (xOrigin == HorizontalAlignment.Left)
            {
                if (widthUnits == DimensionUnitType.Absolute)
                {
                    rightMargin = MathFunctions.RoundToInt(-x - width);
                    leftMargin = MathFunctions.RoundToInt(x + width);
                }
            }
            x = 1;
            proportionalFlags.Add(XProportionalFlag);
        }

        #endregion

        #region Apply YUnits

        if (yUnits == PositionUnitType.PixelsFromTop)
        {
            if (heightUnits == DimensionUnitType.RelativeToParent)
            {
                topMargin = MathFunctions.RoundToInt(y);
                y = 0;

                // originalHeight greater than 0 means we are going to make this bigger, but not have the 
                // inner controls be abel to use that space
                if (yOrigin == VerticalAlignment.Top && originalHeight > 0)
                {
                    bottomPadding = originalHeight;
                }

            }
            else if (heightUnits == DimensionUnitType.RelativeToChildren)
            {
                if (yOrigin == VerticalAlignment.Top && originalHeight > 0)
                {
                    bottomPadding = originalHeight;
                }

            }
        }
        else if (yUnits == PositionUnitType.PixelsFromCenterY)
        {
            if (yOrigin == VerticalAlignment.Center)
            {
                // If relative to container, it's already handled up above
                if (heightUnits != DimensionUnitType.RelativeToParent)
                {
                    topMargin = MathFunctions.RoundToInt(y);
                    bottomMargin = MathFunctions.RoundToInt(-y);
                }
                y = .5f;
                proportionalFlags.Add(YProportionalFlag);
            }
            else if (yOrigin == VerticalAlignment.Top)
            {
                // the margin should be the height of this / 2
                topMargin = MathFunctions.RoundToInt(y + height / 2.0f);
                bottomMargin = -topMargin;
                y = .5f;
                proportionalFlags.Add(YProportionalFlag);
            }
            else if (yOrigin == VerticalAlignment.Top)
            {
                // the margin should be the height of this / 2
                topMargin = MathFunctions.RoundToInt(y - height / 2.0f);
                y = .5f;
                proportionalFlags.Add(YProportionalFlag);
            }
        }

        else if (yUnits == PositionUnitType.PercentageHeight)
        {
            y /= 100.0f;
            var adjustedCanvasHeight = 1 - height;
            if (adjustedCanvasHeight > 0)
            {
                y /= adjustedCanvasHeight;
            }
            proportionalFlags.Add(YProportionalFlag);
        }
        else if (yUnits == PositionUnitType.PixelsFromBottom)
        {
            if (yOrigin == VerticalAlignment.Bottom)
            {
                bottomMargin = MathFunctions.RoundToInt(-y);
                y = 1;
                proportionalFlags.Add(YProportionalFlag);
            }
            else
            {
                // We could be smarter about this but we'll add this
                // when it's needed.
                y += CanvasHeight;
            }
        }


        #endregion

        #region Write Padding

        var hasPadding = topPadding != 0 || leftPadding != 0 || rightPadding != 0 || bottomPadding != 0;
        if (hasPadding)
        {
            stringBuilder.AppendLine($"{codePrefix}.Padding = new Thickness(" +
                $"{leftPadding.ToString(CultureInfo.InvariantCulture)}, " +
                $"{topPadding.ToString(CultureInfo.InvariantCulture)}, " +
                $"{rightPadding.ToString(CultureInfo.InvariantCulture)}, " +
                $"{bottomPadding.ToString(CultureInfo.InvariantCulture)});");
        }

        #endregion

        #region Write HorizontalOptions

        //If the object is width proportional, then it must use a .HorizontalOptions = LayoutOptions.Fill; or else the proportional width won't apply
        if (proportionalFlags.Contains(WidthProportionalFlag))
        {
            stringBuilder.AppendLine($"{context.CodePrefix}.HorizontalOptions = LayoutOptions.Fill;");
        }
        else if (widthUnits == DimensionUnitType.Absolute || widthUnits == DimensionUnitType.RelativeToChildren || widthUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            // See setsAny variable definition for discussion about this check
            if (setsAny)
            {
                if (xUnits == PositionUnitType.PixelsFromCenterX && xOrigin == HorizontalAlignment.Center)
                {
                    stringBuilder.AppendLine(
                        $"{codePrefix}.HorizontalOptions = LayoutOptions.Center;");
                }
                else if (xUnits == PositionUnitType.PixelsFromRight && xOrigin == HorizontalAlignment.Right)
                {
                    stringBuilder.AppendLine(
                        $"{codePrefix}.HorizontalOptions = LayoutOptions.End;");
                }
                else
                {
                    stringBuilder.AppendLine(
                        $"{codePrefix}.HorizontalOptions = LayoutOptions.Start;");

                }
            }
        }
        else if (widthUnits == DimensionUnitType.RelativeToParent ||
            widthUnits == DimensionUnitType.PercentageOfParent)
        {
            stringBuilder.AppendLine(
                $"{codePrefix}.HorizontalOptions = LayoutOptions.Fill;");
        }

        #endregion

        #region Write Vertical Options

        if (heightUnits == DimensionUnitType.Absolute || heightUnits == DimensionUnitType.RelativeToChildren || heightUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            if (yUnits == PositionUnitType.PixelsFromCenterY && xOrigin == HorizontalAlignment.Center)
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.VerticalOptions = LayoutOptions.Center;");
            }
            else if (yUnits == PositionUnitType.PixelsFromBottom && yOrigin == VerticalAlignment.Bottom)
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.VerticalOptions = LayoutOptions.End;");
            }
            else
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.VerticalOptions = LayoutOptions.Start;");
            }
        }
        else if (heightUnits == DimensionUnitType.RelativeToParent ||
            heightUnits == DimensionUnitType.PercentageOfParent)
        {
            stringBuilder.AppendLine(
                $"{codePrefix}.VerticalOptions = LayoutOptions.Fill;");
        }

        #endregion

        var xString = x.ToString(CultureInfo.InvariantCulture) + "f";
        var yString = y.ToString(CultureInfo.InvariantCulture) + "f";
        var widthString = width.ToString(CultureInfo.InvariantCulture) + "f";
        var heightString = height.ToString(CultureInfo.InvariantCulture) + "f";

        if (heightUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            heightString = $"({heightString} * global::RenderingLibrary.SystemManagers.GlobalFontScale)";
        }
        if (widthUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            widthString = $"({widthString} * global::RenderingLibrary.SystemManagers.GlobalFontScale)";
        }

        // When using AbsoluteLayout in XamarinForms, adding a margin will actually shrink the object. Therefore, if using margin to 
        // position an object relative to its right or bottom edges, the object's width and height should be increased by the offset amount.

        if (xUnits == PositionUnitType.PixelsFromRight && xOrigin == HorizontalAlignment.Right)
        {
            if (widthUnits == DimensionUnitType.RelativeToChildren)
            {
                widthString = $"({widthString})";
            }
            // Vic asks - do we still want to do this? Isn't this handled by the margins above:
            //else
            else if (widthUnits != DimensionUnitType.RelativeToParent)
            {
                widthString = $"({widthString} + {rightMargin})";
            }
        }
        if (yUnits == PositionUnitType.PixelsFromBottom && yOrigin == VerticalAlignment.Bottom)
        {
            if (heightUnits == DimensionUnitType.RelativeToChildren)
            {
                heightString = $"({heightString})";
            }
            else
            {
                heightString = $"({heightString} + {bottomMargin})";
            }
        }

        if (AdjustPixelValuesForDensity)
        {
            if (proportionalFlags.Contains(XProportionalFlag) == false)
            {
                xString += "/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
            }
            if (proportionalFlags.Contains(YProportionalFlag) == false)
            {
                yString += "/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
            }
            if (proportionalFlags.Contains(WidthProportionalFlag) == false && widthUnits != DimensionUnitType.RelativeToChildren)
            {
                widthString += "/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
            }
            if (proportionalFlags.Contains(HeightProportionalFlag) == false && heightUnits != DimensionUnitType.RelativeToChildren)
            {
                heightString += "/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
            }
        }

        string rectangleName = context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.XamarinForms
            ? "Rectangle"
            : "Rect";

        string boundsText =
            $"{ToTabs(context.TabCount)}AbsoluteLayout.SetLayoutBounds({context.CodePrefixNoTabs}, new {rectangleName}({xString}, {yString}, {widthString}, {heightString} ));";
        string flagsText = string.Empty;

        if (proportionalFlags.Count == 0)
        {
            // A default state could set values, we override it but don't use any porportional, we probably still want to adjust here...
            proportionalFlags.Add("AbsoluteLayoutFlags.None");
        }

        if (proportionalFlags.Count > 0)
        {
            string flagsArguments = string.Empty;
            int i = 0;
            foreach (var flag in proportionalFlags)
            {
                if (i > 0)
                {
                    flagsArguments += " | ";
                }
                flagsArguments += flag;
                i++;
            }
            flagsText = $"{ToTabs(context.TabCount)}AbsoluteLayout.SetLayoutFlags({context.CodePrefixNoTabs}, {flagsArguments});";
        }

        // See variable definition for discussion:
        if (setsAny)
        {
            if (string.IsNullOrWhiteSpace(flagsText))
            {
                stringBuilder.AppendLine(boundsText);
            }
            else
            {
                stringBuilder.AppendLine($"{boundsText}\n{flagsText}");
            }
        }

        // not sure why these apply even though we're using values on the AbsoluteLayout
        if (!proportionalFlags.Contains(WidthProportionalFlag) && (widthUnits == DimensionUnitType.RelativeToParent || widthUnits == DimensionUnitType.Absolute || widthUnits == DimensionUnitType.AbsoluteMultipliedByFontScale))
        {
            string rightSide;

            if (widthUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
            {
                rightSide = $"{width.ToString(CultureInfo.InvariantCulture)}f * global::RenderingLibrary.SystemManagers.GlobalFontScale";
            }
            else
            {
                rightSide = $"{width.ToString(CultureInfo.InvariantCulture)}f";
            }

            if (AdjustPixelValuesForDensity)
            {
                rightSide += "/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
            }

            stringBuilder.AppendLine($"{context.CodePrefix}.WidthRequest = {rightSide};");

        }
        if (!proportionalFlags.Contains(HeightProportionalFlag) && (heightUnits == DimensionUnitType.RelativeToParent || heightUnits == DimensionUnitType.Absolute || heightUnits == DimensionUnitType.AbsoluteMultipliedByFontScale))
        {
            string rightSide;

            if (heightUnits == DimensionUnitType.AbsoluteMultipliedByFontScale)
            {
                rightSide = $"{height.ToString(CultureInfo.InvariantCulture)}f * global::RenderingLibrary.SystemManagers.GlobalFontScale";
            }
            else
            {
                rightSide = $"{height.ToString(CultureInfo.InvariantCulture)}f";
            }

            if (AdjustPixelValuesForDensity)
            {
                rightSide += "/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
            }

            stringBuilder.AppendLine($"{context.CodePrefix}.HeightRequest = {rightSide};");
        }

        // If there are no margins, we should still explicitly set them. Otherwise, states that modify margins will not properly be set back
        //if (leftMargin != 0 || rightMargin != 0 || topMargin != 0 || bottomMargin != 0)
        if (AdjustPixelValuesForDensity)
        {
            stringBuilder.AppendLine($"{context.CodePrefix}.Margin = new Thickness({leftMargin}/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density, {topMargin}/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density, {rightMargin}/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density, {bottomMargin}/Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density);");
        }
        else
        {
            stringBuilder.AppendLine($"{context.CodePrefix}.Margin = new Thickness({leftMargin}, {topMargin}, {rightMargin}, {bottomMargin});");
        }
        // should we do the same to vertical? Maybe, but waiting for a natural use case to test it

        bool isVariableOwnerSkiaGumCanvasView = IsVariableOwnerSkiaGumCanvasView(ref context);

        if (isVariableOwnerSkiaGumCanvasView)
        {
            var generateAfterAutoSizeChanged = false;
            if (heightUnits == DimensionUnitType.RelativeToChildren)
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.AutoSizeHeightAccordingToContents = true;");
                if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
                {
                    stringBuilder.AppendLine($"{codePrefix}.HeightRequest = 1;");
                    generateAfterAutoSizeChanged = true;
                }
            }
            if (widthUnits == DimensionUnitType.RelativeToChildren)
            {
                stringBuilder.AppendLine(
                    $"{codePrefix}.AutoSizeWidthAccordingToContents = true;");
                if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
                {
                    stringBuilder.AppendLine($"{codePrefix}.HeightRequest = 1;");
                    generateAfterAutoSizeChanged = true;
                }
            }

            if (generateAfterAutoSizeChanged)
            {
                stringBuilder.AppendLine($"{codePrefix}.AfterAutoSizeChanged += () => (BioCheck.DependencyInjection.DiCommon.TryGet<BioCheck.Managers.BioCheckNavigation>().NavigationStack.LastOrDefault() as BioCheck.Pages.BioCheckPage).CallInvalidateMeasure();");
            }
        }

        // In MAUI it seems like we need to -1 the WidthRequest if we are going to depend on the container and use margins:
        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
        {
            if (widthUnits == DimensionUnitType.RelativeToParent)
            {
                stringBuilder.AppendLine($"{codePrefix}.WidthRequest = -1;");
            }
            if (heightUnits == DimensionUnitType.RelativeToParent)
            {
                stringBuilder.AppendLine($"{codePrefix}.HeightRequest = -1;");
            }
        }
    }

    private static bool IsVariableOwnerSkiaGumCanvasView(ref CodeGenerationContext context)
    {
        var isVariableOwnerSkiaGumCanvasView = false;
        if (context.Instance != null)
        {
            isVariableOwnerSkiaGumCanvasView = context.Instance.BaseType?.EndsWith("/SkiaGumCanvasView") == true;

            if (!isVariableOwnerSkiaGumCanvasView && context.Instance.BaseType != null)
            {
                var element = ObjectFinder.Self.GetElementSave(context.Instance);
                return element != null && IsElementSkiaGumCanvasView(element);
            }
        }
        else
        {
            isVariableOwnerSkiaGumCanvasView = IsElementSkiaGumCanvasView(context.Element);
        }

        return isVariableOwnerSkiaGumCanvasView;
    }

    private static bool IsElementSkiaGumCanvasView(ElementSave element)
    {
        if (element.BaseType?.EndsWith("/SkiaGumCanvasView") == true)
        {
            return true;
        }
        else
        {
            return ObjectFinder.Self.GetBaseElements(element)
                .Any(item => item.BaseType?.EndsWith("/SkiaGumCanvasView") == true);
        }

    }


    #endregion

    #region Parent

    /// <summary>The instance <paramref name="parentVariable"/> names in <paramref name="container"/>, or null.</summary>
    private static InstanceSave? GetParentInstance(ElementSave container, VariableSave? parentVariable) =>
        parentVariable?.Value is string parentValue
            ? ObjectFinder.Self.GetInstanceRecursively(container, parentValue)
            : null;

    private static VariableSave? GetRecursiveParentVariable(ElementSave container, InstanceSave instance) =>
        new RecursiveVariableFinder(container.DefaultState!).GetVariable($"{instance.Name}.Parent");

    // A Parent the engine profile hides is dormant, so the instance is attached as if it had none.
    private bool IsParentDormant(ElementSave container, InstanceSave instance, VariableSave parentVariable, InstanceSave parentInstance) =>
        GetIfHiddenByEngineProfile(container, instance, parentVariable) || IsInstanceBlockedByEngineProfile(parentInstance);

    /// <summary>
    /// The line that parents <paramref name="instance"/> as <paramref name="parentVariable"/> says, or null when it
    /// names no instance (missing, or hidden or blocked by the engine profile).
    /// </summary>
    private string? GetParentAssignmentLine(ElementSave container, InstanceSave instance, VariableSave? parentVariable,
        VisualApi visualApi, StateSave state, CodeGenerationContext context)
    {
        var parentInstance = GetParentInstance(container, parentVariable);
        if (parentInstance == null || IsParentDormant(container, instance, parentVariable!, parentInstance))
        {
            return null;
        }
        return GetCodeLine(parentVariable!, container, visualApi, state, context);
    }

    /// <summary>
    /// Writes the Parent assignments of a category state. The runtime applies a state's Parent variables before
    /// its other variables, in the element's instance order (StateApplyOrder), and leaves an instance where it is
    /// when its Parent names no instance. An empty Parent puts it directly in the element.
    /// </summary>
    private void FillWithStateParentAssignments(StateSave stateSave, StringBuilder stringBuilder, int tabCount, CodeGenerationContext context)
    {
        var container = context.Element;
        var parentVariables = stateSave.Variables
            .Where(item => item.SetsValue && item.GetRootName() == "Parent" && item.SourceObject != null)
            .Select(item => (Variable: item, Instance: container.GetInstance(item.SourceObject)))
            .Where(item => item.Instance != null && ObjectFinder.Self.GetElementSave(item.Instance) != null &&
                !IsInstanceBlockedByEngineProfile(item.Instance))
            .OrderBy(item => container.Instances.IndexOf(item.Instance!))
            .ToList();

        foreach (var (variable, instance) in parentVariables)
        {
            context.Instance = instance;
            var visualApi = GetVisualApiForInstance(instance!, container);
            var codeLine = variable.Value is ""
                ? $"{GetRootVisual(context)}.AddChild({context.CodePrefixNoTabs});"
                : GetParentAssignmentLine(container, instance!, variable, visualApi, stateSave, context);
            if (!string.IsNullOrWhiteSpace(codeLine))
            {
                using var debugGuard = GuardIfDebugOnly(stringBuilder, instance);
                stringBuilder.AppendLine(ToTabs(tabCount) + codeLine);
            }
        }
        context.Instance = null;
    }

    /// <summary>
    /// The children of <paramref name="element"/> as loading it from file leaves them: every instance is added to the
    /// element in saved order, then each level's Parent variables apply, base first, in the element's own instance
    /// order (StateApplyOrder). An empty Parent puts the instance directly in the element, and one that names no instance
    /// leaves it where it is.
    /// </summary>
    private ChildPlacement GetLoadedPlacement(ElementSave element)
    {
        ChildPlacement placement = new ChildPlacement();
        List<InstanceSave> instances = GetInstancesToParent(element);
        foreach (InstanceSave instance in instances)
        {
            placement.Assign(instance, ChildPlacement.Root, parentVariable: null);
        }

        IEnumerable<ElementSave> levels = ObjectFinder.Self.GetBaseElements(element).AsEnumerable().Reverse().Append(element);
        foreach (StateSave state in levels.Select(level => level.DefaultState).OfType<StateSave>())
        {
            foreach (InstanceSave instance in instances)
            {
                string variableName = instance.Name + ".Parent";
                foreach (VariableSave variable in state.Variables.Where(item => item.SetsValue && item.Name == variableName))
                {
                    if (variable.Value is "" || GetParentInstance(element, variable) != null)
                    {
                        AssignParent(placement, element, instance, variable);
                    }
                }
            }
        }
        return placement;
    }

    // The children of the element as an AssignParents that parents the instances in order leaves them.
    private ChildPlacement GetPlacementInInstanceOrder(ElementSave element, IEnumerable<InstanceSave> instances)
    {
        ChildPlacement placement = new ChildPlacement();
        foreach (InstanceSave instance in instances)
        {
            AssignParent(placement, element, instance, GetRecursiveParentVariable(element, instance));
        }
        return placement;
    }

    private void AssignParent(ChildPlacement placement, ElementSave element, InstanceSave instance, VariableSave? parentVariable)
    {
        InstanceSave? parentInstance = GetParentInstance(element, parentVariable);
        if (parentInstance == null || IsParentDormant(element, instance, parentVariable!, parentInstance))
        {
            placement.Assign(instance, ChildPlacement.Root, parentVariable: null);
        }
        else
        {
            placement.Assign(instance, (string)parentVariable!.Value!, parentVariable);
        }
    }

    // An instance whose type is missing gets no generated code, and one left over from a base that no longer has it
    // has no generated member.
    private List<InstanceSave> GetInstancesToParent(ElementSave element)
    {
        List<ElementSave> baseElements = ObjectFinder.Self.GetBaseElements(element);
        return element.Instances
            .Where(item => !IsInstanceBlockedByEngineProfile(item) && ObjectFinder.Self.GetElementSave(item) != null &&
                (!item.DefinedByBase || baseElements.Any(baseElement => baseElement.GetInstance(item.Name) != null)))
            .ToList();
    }

    private void FillWithParentAssignments(CodeGenerationContext context)
    {
        // The recursive value, not only the element's own, so a derived element can parent every child itself.
        FillWithParentAssignments(context,
            context.Instance == null ? null : GetRecursiveParentVariable(context.Element, context.Instance));
    }

    private void FillWithParentAssignments(CodeGenerationContext context, VariableSave? parentVariable)
    {
        var instance = context.Instance;

        ////////////////////////Early Out////////////////////////////
        if(instance != null && ObjectFinder.Self.GetElementSave(instance) == null)
        {
            return;
        }
        if(instance == null)
        {
            return;
        }
        ////////////////////////////////////////////////////////////

        var container = context.Element;
        var instanceNameInCode = _codeGenerationNameVerifier.ToCSharpMemberName(instance.Name);
        //context.Instance, context.Element, context.StringBuilder, context.TabCount, context.CodeOutputProjectSettings;

        var defaultState = container.DefaultState!;

        VisualApi visualApi = GetVisualApiForInstance(instance, container);


        //FillWithVariableAssignments(instance, container, stringBuilder, tabCount, parentVariables);

        var codeLine = GetParentAssignmentLine(container, instance, parentVariable, visualApi, defaultState, context);
        var hasParent = codeLine != null;

        // the line of code could be " ", a string with a space. This happens
        // if we want to skip a variable so we dont return null or empty.
        // But we also don't want a ton of spaces generated.
        if (!string.IsNullOrWhiteSpace(codeLine))
        {
            context.StringBuilder.AppendLine(context.Tabs + codeLine);
        }

        // For scrollable GumContainers we need to have the parent assigned *after* the AbsoluteLayout rectangle:
        #region If no parent, add to "this"


        if (!hasParent)
        {
            if (visualApi == VisualApi.Gum)
            {
                // add it to "this"
                if (container is ScreenSave)
                {
                    if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
                    {
                        context.StringBuilder.AppendLine($"{context.Tabs}this.AddChild({_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)});");
                    }
                    else if (UsesUnifiedGumRuntime(context.CodeOutputProjectSettings.OutputLibrary))
                    {
                        // Children is never null - it's always at least the read-only
                        // GraphicalUiElementCollection.Empty singleton - so the previous
                        // "if(this.Children != null) ... else this.WhatThisContains.Add(...)" guard
                        // could never take its else branch. The constructor now always assigns a
                        // contained object before this runs (see GenerateConstructors), so Children
                        // is guaranteed to be a real, writable collection here.
                        context.StringBuilder.AppendLine($"{context.Tabs}this.Children.Add({_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)});");
                    }
                    else
                    {
                        context.StringBuilder.AppendLine($"{context.Tabs}this.WhatThisContains.Add({_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)});");
                    }
                }
                else
                {
                    if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
                    {
                        // A component's own instances are its Visual's structure. The control's AddChild may
                        // route content elsewhere (Window puts it in InnerPanelInstance, which is one of these).
                        context.StringBuilder.AppendLine($"{context.Tabs}this.Visual.AddChild({context.CodePrefixNoTabs});");
                    }
                    else
                    {
                        context.StringBuilder.AppendLine($"{context.Tabs}this.Children.Add({_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)});");
                    }
                }
            }
            else // forms
            {
                var instanceBaseType = instance.BaseType;
                var isContainerStackLayout = IsOfXamarinFormsType(container, "StackLayout");
                var isContainerScrollView = container.BaseType?.EndsWith("/ScrollView") == true;
                var isContainerAbsoluteLayout = IsOfXamarinFormsType(container, "AbsoluteLayout") == true;

                var instanceName = instance.Name;

                if (instanceBaseType.EndsWith("/GumCollectionView"))
                {
                    context.StringBuilder.AppendLine($"{context.Tabs}var tempFor{instanceNameInCode} = GumScrollBar.CreateScrollableAbsoluteLayout({instanceNameInCode}, ScrollableLayoutParentPlacement.Free);");
                    instanceName = $"tempFor{instanceNameInCode}";
                }

                if (isContainerStackLayout || isContainerAbsoluteLayout)
                {
                    context.StringBuilder.AppendLine($"{context.Tabs}this.Children.Add({instanceNameInCode});");
                }
                else if (DoesTypeHaveContent(container.BaseType))
                {
                    context.StringBuilder.Append($"{context.Tabs}this.Content = {instanceNameInCode};");
                }
                else
                {
                    context.StringBuilder.AppendLine($"{context.Tabs}MainLayout.Children.Add({instanceNameInCode});");
                }
            }
        }

        #endregion
    }

    private bool IsParentingDebugOnly(ElementSave container, InstanceSave instance, VariableSave? parentVariable) =>
        _debugOnlyLogic.IsInstanceDebugOnly(instance) ||
        _debugOnlyLogic.IsInstanceDebugOnly(GetParentInstance(container, parentVariable));

    /// <summary>
    /// Moves the children that base.AssignParents and the class's own assignments leave out of the loaded order.
    /// Only the moved ones are named, so a child the base gained since this class was generated keeps its place.
    /// </summary>
    private void FillWithChildMoves(CodeGenerationContext context, ChildPlacement basePlacement,
        IReadOnlyCollection<InstanceSave> assigned, ChildPlacement loaded)
    {
        List<string> GetMoveLines(Func<ChildPlacement.Entry, bool> isIncluded)
        {
            ChildPlacement target = loaded.Where(isIncluded);
            ChildPlacement current = basePlacement.Where(isIncluded);
            foreach (ChildPlacement.Entry entry in assigned.Select(loaded.GetEntry).Where(isIncluded))
            {
                current.Assign(entry.Instance, entry.Parent, entry.ParentVariable);
            }
            return current.GetMovesTo(target, assigned.Select(item => item.Name).ToHashSet())
                .Select(move => GetMoveLine(context, move)).ToList();
        }

        List<string> lines = GetMoveLines(_ => true);
        // A release build has no debug only children, so its positions differ.
        List<string> releaseLines = GetMoveLines(item => !IsParentingDebugOnly(context.Element, item.Instance, item.ParentVariable));
        bool differs = !lines.SequenceEqual(releaseLines);
        if (differs)
        {
            context.StringBuilder.AppendLine("#if DEBUG");
        }
        lines.ForEach(line => context.StringBuilder.AppendLine(context.Tabs + line));
        if (differs)
        {
            if (releaseLines.Count > 0)
            {
                context.StringBuilder.AppendLine("#else");
                releaseLines.ForEach(line => context.StringBuilder.AppendLine(context.Tabs + line));
            }
            context.StringBuilder.AppendLine("#endif");
        }
    }

    private static string GetMoveLine(CodeGenerationContext context, ChildPlacement.Move move)
    {
        context.Instance = move.Instance;
        string child = context.CodePrefixNoTabs;
        context.Instance = null;

        // The root holds only the element's instances, so its positions count from the front. Another parent can
        // start with children of its own, so its positions count from the end.
        bool isRoot = move.Parent == ChildPlacement.Root;
        string children = isRoot ? $"{GetRootVisual(context)}.Children" : $"{child}.Parent!.Children";
        string index = isRoot
            ? (move.Index == 0 ? "0" : $"global::System.Math.Min({move.Index}, {children}.Count - 1)")
            : $"global::System.Math.Max(0, {children}.Count - {move.FollowingCount + 1})";
        return $"{children}.Move({children}.IndexOf({child}), {index});";
    }

    private void GenerateAddToParentsMethod(CodeGenerationContext context)
    {
        var isDerived = DoesElementInheritFromCodeGeneratedElement(context.Element, context.CodeOutputProjectSettings);

        var virtualOrOverride = isDerived
            ? "override"
            : "virtual";

        var line = $"protected {virtualOrOverride} void AssignParents()";
        context.StringBuilder.AppendLine(context.Tabs + line);
        context.StringBuilder.AppendLine(context.Tabs + "{");
        context.TabCount++;

        List<InstanceSave> allInstances = GetInstancesToParent(context.Element);
        bool callsBase = isDerived && IsGumFormsFullyInCode(context);
        // base.AssignParents already parented a base child; it is assigned again only when this
        // level sets its parent.
        List<InstanceSave> instances = callsBase
            ? allInstances.Where(item => !item.DefinedByBase ||
                context.Element.DefaultState?.GetVariableSave(item.Name + ".Parent") != null).ToList()
            : allInstances;

        ChildPlacement? loaded = BuildsLikeByName(context) ? GetLoadedPlacement(context.Element) : null;
        IEnumerable<(InstanceSave Instance, VariableSave? ParentVariable)> assignments;
        if (callsBase && loaded != null)
        {
            assignments = instances.Select(item => (item, loaded.GetEntry(item).ParentVariable));
        }
        else if (loaded != null && !loaded.HasSameOrderAs(GetPlacementInInstanceOrder(context.Element, instances)))
        {
            assignments = loaded.GetAssignments(allInstances).Select(item => (item.Instance, item.ParentVariable));
        }
        else
        {
            assignments = instances.Select(item => (item, GetRecursiveParentVariable(context.Element, item)));
        }

        if (callsBase)
        {
            // The root constructor runs this once for the whole chain, so base children are parented first.
            context.StringBuilder.AppendLine(context.Tabs + "base.AssignParents();");
        }
        else if (isDerived)
        {
            context.StringBuilder.AppendLine(context.Tabs + "// Intentionally do not call base.AssignParents so that this class can determine the addition of order");
        }

        foreach ((InstanceSave instance, VariableSave? parentVariable) in assignments)
        {
            context.Instance = instance;
            using (DebugOnlyElementLogic.Begin(context.StringBuilder, IsParentingDebugOnly(context.Element, instance, parentVariable)))
            {
                FillWithParentAssignments(context, parentVariable);
            }
        }
        context.Instance = null;

        if (callsBase && loaded != null && ObjectFinder.Self.GetElementSave(context.Element.BaseType) is ElementSave baseElement)
        {
            FillWithChildMoves(context, GetLoadedPlacement(baseElement), instances, loaded);
        }

        context.TabCount--;
        context.StringBuilder.AppendLine(context.Tabs + "}");
    }

    #endregion

    #region Constructors

    /// <summary>
    /// FullyInCode Forms classes pass their Visual to the Forms base constructor before any child exists,
    /// so the control's reaction to it (finding named children, applying its state) waits until the
    /// constructor has built and parented the children, the order FindByName gets from a loaded Visual.
    /// </summary>
    private static bool DefersFormsVisualReaction(CodeGenerationContext context) =>
        context.Element is ComponentSave && IsGumFormsFullyInCode(context);

    /// <summary>
    /// Gum Forms FullyInCode classes build every level of an inheritance chain from the root class's
    /// constructor: InitializeInstances, ApplyDefaultVariables and AssignParents are virtual and each
    /// override calls its base first, so base children and defaults come before the derived ones.
    /// </summary>
    private static bool IsGumFormsFullyInCode(CodeGenerationContext context) =>
        context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms &&
        context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode;

    /// <summary>
    /// The element a Gum Forms FullyInCode constructor gives its Visual, so the root has the ElementSave,
    /// states and categories a by-name build gives it (#8628). Virtual because the root class's constructor
    /// builds every level, and the most derived class names the element.
    /// </summary>
    private static void GenerateGumElementSaveMethod(CodeGenerationContext context)
    {
        if (!BuildsLikeByName(context))
        {
            return;
        }

        string virtualOrOverride = DoesElementInheritFromCodeGeneratedElement(context.Element, context.CodeOutputProjectSettings)
            ? "override"
            : "virtual";
        context.StringBuilder.AppendLine(context.Tabs +
            $"protected {virtualOrOverride} global::Gum.DataTypes.ElementSave {GumElementSaveMethodName}() => " +
            $"global::Gum.Managers.ObjectFinder.Self.GetElementSave(\"{context.Element.Name}\");");
    }

    private const string GumElementSaveMethodName = "GetGumElementSave";

    private const string CreateRootVisualMethodName = "CreateRootVisual";

    // Runs as the base constructor's argument, before the generated body suspends layout (#8615).
    private static void GenerateCreateRootVisualMethod(CodeGenerationContext context)
    {
        StringBuilder stringBuilder = context.StringBuilder;
        string runtimeType = context.BaseStandardRuntimeTypeName is string rootRuntimeType && rootRuntimeType != context.ContainerRuntimeTypeName
            ? rootRuntimeType
            : "ContainerRuntime";
        // A standard whose runtime is no InteractiveGue (Sprite, the shapes) gets the InteractiveGue a by-name build
        // creates, holding the renderable the runtime's own factory makes for that standard (#8707).
        string creation = $"new {runtimeType}()";
        if (context.RootNonInteractiveStandardName is string standardName)
        {
            runtimeType = "global::Gum.Wireframe.InteractiveGue";
            creation = $"new {runtimeType}(global::GumRuntime.ElementSaveExtensions.CustomCreateGraphicalComponentFunc!(\"{standardName}\", null!))";
        }
        stringBuilder.AppendLine(context.Tabs + $"private static {runtimeType} {CreateRootVisualMethodName}()");
        stringBuilder.AppendLine(context.Tabs + "{");
        stringBuilder.AppendLine(context.Tabs + "    var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;");
        stringBuilder.AppendLine(context.Tabs + "    global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;");
        stringBuilder.AppendLine(context.Tabs + "    try");
        stringBuilder.AppendLine(context.Tabs + "    {");
        stringBuilder.AppendLine(context.Tabs + $"        return {creation};");
        stringBuilder.AppendLine(context.Tabs + "    }");
        stringBuilder.AppendLine(context.Tabs + "    finally");
        stringBuilder.AppendLine(context.Tabs + "    {");
        stringBuilder.AppendLine(context.Tabs + "        global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;");
        stringBuilder.AppendLine(context.Tabs + "    }");
        stringBuilder.AppendLine(context.Tabs + "}");
    }

    /// <summary>
    /// FullyInCode output whose root is a Gum visual (Gum Forms, legacy MonoGame and Skia) builds the
    /// way a by-name build does. Raylib and Silk have no FullyInCode (<see cref="IsFindByNameOnly"/>),
    /// and Xamarin/MAUI roots are not Gum visuals.
    /// </summary>
    private static bool BuildsLikeByName(CodeGenerationContext context) =>
        context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode &&
        context.CodeOutputProjectSettings.OutputLibrary is OutputLibrary.GumForms or OutputLibrary.MonoGame or OutputLibrary.Skia;

    // The generated class is the visual itself except for Gum Forms, where it wraps one.
    private static string GetRootVisual(CodeGenerationContext context) =>
        context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms ? "this.Visual" : "this";

    private static void GenerateDeferredFormsVisualReaction(CodeGenerationContext context)
    {
        if (!DefersFormsVisualReaction(context) ||
            DoesElementInheritFromCodeGeneratedElement(context.Element, context.CodeOutputProjectSettings))
        {
            return;
        }

        StringBuilder stringBuilder = context.StringBuilder;
        stringBuilder.AppendLine(context.Tabs + "private bool _isGeneratedVisualBuilt;");
        stringBuilder.AppendLine(context.Tabs + "protected override void ReactToVisualChanged()");
        stringBuilder.AppendLine(context.Tabs + "{");
        stringBuilder.AppendLine(context.Tabs + "    if (_isGeneratedVisualBuilt) base.ReactToVisualChanged();");
        stringBuilder.AppendLine(context.Tabs + "}");
        stringBuilder.AppendLine(context.Tabs + "private void ReactToGeneratedVisual()");
        stringBuilder.AppendLine(context.Tabs + "{");
        stringBuilder.AppendLine(context.Tabs + "    _isGeneratedVisualBuilt = true;");
        stringBuilder.AppendLine(context.Tabs + "    ReactToVisualChanged();");
        stringBuilder.AppendLine(context.Tabs + "}");
    }

    private void GenerateConstructors(CodeGenerationContext context)
    {
        var element = context.Element;
        var visualApi = context.VisualApi;
        var stringBuilder = context.StringBuilder;
        var projectSettings = context.CodeOutputProjectSettings;

        var elementClassName = GetClassNameForType(element, visualApi, context);

        if (visualApi == VisualApi.Gum)
        {
            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
            {
                stringBuilder.AppendLine(context.Tabs + $"public {elementClassName}(InteractiveGue visual) : base(visual)");
                stringBuilder.AppendLine(context.Tabs + "{");

                context.TabCount++;

                if (context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
                {
                    if (!DoesElementInheritFromCodeGeneratedElement(element, projectSettings))
                    {
                        // The visual already has its children, so the fields point at them.
                        stringBuilder.AppendLine(context.Tabs + "InitializeInstancesFromVisual();");
                        if (DefersFormsVisualReaction(context))
                        {
                            stringBuilder.AppendLine(context.Tabs + "ReactToGeneratedVisual();");
                        }
                    }
                    // as mentioned below, if not fully in code then this is handled in AfterFullCreation
                    stringBuilder.AppendLine(context.Tabs + "CustomInitialize();");
                }


                context.TabCount--;
                stringBuilder.AppendLine(context.Tabs + "}");

            }

            #region Constructor Header

            if (UsesUnifiedGumRuntime(context.CodeOutputProjectSettings.OutputLibrary))
            {
                // MonoGame expects 0 or 2-arg constructors. We'll start with 0 for now, and eventually go to 2 if we need Forms support
                // Update November 3, 2024 - there's code that is generated that expects fullInstantiation. Also the docs recommend a 2-arg
                // approach so let's do that:
                // FindByName: SetGraphicalUiElement on the most derived element builds every level, so a
                // base class must not build its own element first, and its Forms flag must reach it.
                string baseCall = projectSettings.ObjectInstantiationType == ObjectInstantiationType.FindByName &&
                    DoesElementInheritFromCodeGeneratedElement(element, projectSettings)
                    ? " : base(fullInstantiation: false, tryCreateFormsObject: tryCreateFormsObject)"
                    : "";
                stringBuilder.AppendLine(context.Tabs + $"public {elementClassName}(bool fullInstantiation = true, bool tryCreateFormsObject = true){baseCall}");
            }
            else if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
            {
                if (context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
                {
                    // A derived class gets its Visual, and every level's children, from the root class's constructor.
                    if (DoesElementInheritFromCodeGeneratedElement(element, projectSettings))
                    {
                        stringBuilder.AppendLine(context.Tabs + $"public {elementClassName}()");
                    }
                    else
                    {
                        // #8615: the root is created with layout suspended, so creating it runs no layout.
                        GenerateCreateRootVisualMethod(context);
                        stringBuilder.AppendLine(context.Tabs + $"public {elementClassName}() : base({CreateRootVisualMethodName}())");
                    }
                }
                else
                {
                    stringBuilder.AppendLine(context.Tabs + $"public {elementClassName}()");
                }
            }
            else
            {
                stringBuilder.AppendLine(context.Tabs + $"public {elementClassName}(bool fullInstantiation = true)");
            }

            stringBuilder.AppendLine(context.Tabs + "{");
            context.TabCount++;

            #endregion

            if (BuildsLikeByName(context) && !DoesElementInheritFromCodeGeneratedElement(element, projectSettings))
            {
                // Like a by-name build (ElementSaveExtensions.SetGraphicalUiElement): the whole build runs with
                // layout suspended, and one layout runs at the end (#8625, #8628). The flag is thread-wide, so
                // an exception must not leave it set; the try also covers the root's own renderable below.
                stringBuilder.AppendLine(context.Tabs + "var wasSuspended = global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended;");
                stringBuilder.AppendLine(context.Tabs + "global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = true;");
                stringBuilder.AppendLine(context.Tabs + "try");
                stringBuilder.AppendLine(context.Tabs + "{");
                context.TabCount++;
            }

            #region Gum-required constructor code

            if (UsesUnifiedGumRuntime(projectSettings.OutputLibrary) &&
                projectSettings.ObjectInstantiationType == ObjectInstantiationType.FindByName)
            {
                GetFormsTypeFromBehaviors(element, AreBehaviorsDisabledByEngineProfile, out string? findByNameFormsType, out _);
                if (findByNameFormsType != null)
                {
                    stringBuilder.AppendLine(context.Tabs + $"{TryCreateFormsObjectField} = tryCreateFormsObject;");
                }
            }

            var shouldGenerateFullInstantiation =
                UsesUnifiedGumRuntime(context.CodeOutputProjectSettings.OutputLibrary) ||
                context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Skia;

            if (shouldGenerateFullInstantiation)
            {
                stringBuilder.AppendLine(context.Tabs + "if(fullInstantiation)");
                stringBuilder.AppendLine(context.Tabs + "{");
                context.TabCount++;
            }
            if (projectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
            {
                bool isContainerNeedingOwnRenderable = element.BaseType == "Container" &&
                    // In MonoGame the Container is a ContainerRuntime which handles this already
                    (projectSettings.OutputLibrary != OutputLibrary.MonoGame && projectSettings.OutputLibrary != OutputLibrary.GumForms);

                // A Screen with no BaseType and no custom DefaultScreenBase falls back to bare
                // Gum.Wireframe.GraphicalUiElement for the unified runtime (see GetInheritance),
                // which - unlike ContainerRuntime - never assigns itself a contained renderable.
                // Without this, AssignParents() below calls AddChild() while Children is still
                // the read-only GraphicalUiElementCollection.Empty singleton.
                bool isUnifiedRuntimeScreenWithNoBase = element is ScreenSave &&
                    string.IsNullOrEmpty(element.BaseType) &&
                    string.IsNullOrEmpty(projectSettings.DefaultScreenBase) &&
                    UsesUnifiedGumRuntime(projectSettings.OutputLibrary);

                if (isContainerNeedingOwnRenderable || isUnifiedRuntimeScreenWithNoBase)
                {
                    stringBuilder.AppendLine(context.Tabs + "this.SetContainedObject(new InvisibleRenderable());");
                }
            }
            else
            {
                if (UsesUnifiedGumRuntime(projectSettings.OutputLibrary))
                {

                    if (EmitsGumElementLink(context))
                    {
                        context.StringBuilder.AppendLine(context.Tabs + $"var element = {GetElementLookup(context, element)};");
                        context.StringBuilder.AppendLine(context.Tabs +
                            "element.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);");
                    }
                    else
                    {
                        context.StringBuilder.AppendLine(context.Tabs +
                            $"var element = ObjectFinder.Self.GetElementSave(\"{element.Name}\");");

                        context.StringBuilder.AppendLine(context.Tabs +
                            "element?.SetGraphicalUiElement(this, global::RenderingLibrary.SystemManagers.Default);");
                    }

                    // March 8, 2025
                    // This is not needed
                    // because it's called
                    // internally in element.SetGraphicalUiElement
                    // I'm not sure why I put it here in the first place...
                    //context.StringBuilder.AppendLine(context.Tabs +
                    //"AfterFullCreation();");
                }
                else if (projectSettings.OutputLibrary == OutputLibrary.GumForms)
                {
                    // This is handled in the register function 
                }
            }

            if (shouldGenerateFullInstantiation)
            {
                context.TabCount--;
                stringBuilder.AppendLine(context.Tabs + "}");

            }

            stringBuilder.AppendLine();

            #endregion
        }
        else // xamarin forms
        {
            #region Constructor Header

            stringBuilder.AppendLine(context.Tabs + $"public {elementClassName}(bool fullInstantiation = true)");

            stringBuilder.AppendLine(context.Tabs + "{");
            context.TabCount++;

            #endregion

            #region XamarinForms-required constructor code

            stringBuilder.AppendLine(context.Tabs + "var wasSuspended = GraphicalUiElement.IsAllLayoutSuspended;");
            stringBuilder.AppendLine(context.Tabs + "GraphicalUiElement.IsAllLayoutSuspended = true;");

            var elementBaseType = element.BaseType;
            var baseElements = ObjectFinder.Self.GetBaseElements(element);

            var isThisAbsoluteLayout = IsOfXamarinFormsType(element, "AbsoluteLayout");
            var isStackLayout = IsOfXamarinFormsType(element, "StackLayout");
            var isSkiaCanvasView = IsOfXamarinFormsType(element, "SkiaGumCanvasView");

            if (isThisAbsoluteLayout)
            {
                // August 4, 2023 - why is it "var"? That seems like a mistake...
                //stringBuilder.AppendLine(ToTabs(tabCount) + "var MainLayout = this;");
                stringBuilder.AppendLine(context.Tabs + "MainLayout = this;");
            }
            else if (!isSkiaCanvasView && !isStackLayout)
            {
                bool shouldAddMainLayout = GetIfShouldAddMainLayout(element, projectSettings);

                if (shouldAddMainLayout)
                {
                    stringBuilder.AppendLine(context.Tabs + "MainLayout = new AbsoluteLayout();");
                    stringBuilder.AppendLine(context.Tabs + "BaseGrid.Children.Add(MainLayout);");
                }
            }
            #endregion
        }

        context.Instance = null;

        bool isDerivedGumFormsFullyInCode = IsGumFormsFullyInCode(context) &&
            DoesElementInheritFromCodeGeneratedElement(element, projectSettings);
        bool isRootBuiltLikeByName = BuildsLikeByName(context) && !DoesElementInheritFromCodeGeneratedElement(element, projectSettings);
        string rootVisual = GetRootVisual(context);

        if (isRootBuiltLikeByName)
        {
            // The suspend and the try were opened at the top of the constructor body.
            stringBuilder.AppendLine(context.Tabs + $"var elementSave = {GumElementSaveMethodName}();");
            stringBuilder.AppendLine(context.Tabs + "if (elementSave != null)");
            stringBuilder.AppendLine(context.Tabs + "{");
            stringBuilder.AppendLine(context.Tabs + $"    {rootVisual}.Tag = elementSave;");
            stringBuilder.AppendLine(context.Tabs + $"    {rootVisual}.ElementSave = elementSave;");
            stringBuilder.AppendLine(context.Tabs + $"    global::GumRuntime.ElementSaveExtensions.AddStatesAndCategoriesRecursivelyToGue({rootVisual}, elementSave);");
            stringBuilder.AppendLine(context.Tabs + "}");
            FillWithRootStandardDefaults(visualApi, rootVisual, context);
        }

        // A generated base screen's constructor already set it, before its own variables.
        if (!DoesElementInheritFromCodeGeneratedElement(element, projectSettings))
        {
            GenerateScreenHasEventsDefault(context);
        }

        if (context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode &&
            !AreRootVariablesAssignedInApplyDefaultVariables(context))
        {
            FillWithVariableAssignments(visualApi, stringBuilder, context);
        }

        stringBuilder.AppendLine();

        if (!DoesElementInheritFromCodeGeneratedElement(element, projectSettings))
        {
            if (context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
            {
                stringBuilder.AppendLine(context.Tabs + "InitializeInstances();");
            }
        }

        stringBuilder.AppendLine();



        // fill with variable binding after the instances have been created
        if (visualApi == VisualApi.XamarinForms)
        {
            FillWithVariableBinding(element, stringBuilder, context.TabCount);
        }

        if (context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
        {
            // this may not be necessary anymore:
            //stringBuilder.AppendLine(context.Tabs + "if(fullInstantiation)");
            //stringBuilder.AppendLine(context.Tabs + "{");
            //context.TabCount++;
            if (!isDerivedGumFormsFullyInCode)
            {
                stringBuilder.AppendLine(context.Tabs + "ApplyDefaultVariables();");
            }
            //context.TabCount--;
            //stringBuilder.AppendLine(context.Tabs + "}");

            if (!DoesElementInheritFromCodeGeneratedElement(element, projectSettings))
            {
                // AssignParents doesn't call base so that the derived can control the ultimate order.
                // However, it overrides and the base calls AssignParents. Therefore, no need for us to
                // call it here, I don't think...
                stringBuilder.AppendLine(context.Tabs + "AssignParents();");
            }

            // By-name builds create the Forms control after the visual is fully created.
            if (isRootBuiltLikeByName)
            {
                // The values above were set before the root was fully created, so no row heard them. A by-name
                // build evaluates the element's rows after applying its state (SetVariablesRecursively).
                stringBuilder.AppendLine(context.Tabs + "if (elementSave != null)");
                stringBuilder.AppendLine(context.Tabs + "{");
                stringBuilder.AppendLine(context.Tabs + "    var referenceGraph = global::GumRuntime.VariableReferenceGraph.GetFor(elementSave);");
                stringBuilder.AppendLine(context.Tabs + $"    if (referenceGraph.HasRows) referenceGraph.ApplyAll(elementSave, {rootVisual});");
                stringBuilder.AppendLine(context.Tabs + "}");
                stringBuilder.AppendLine(context.Tabs + $"{rootVisual}.AfterFullCreation();");
            }

            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.MonoGame)
            {
                stringBuilder.AppendLine(context.Tabs + "if(tryCreateFormsObject)");
                stringBuilder.AppendLine(context.Tabs + "{");
                context.TabCount++;
                // Do this after assigning parents
                TryInstantiateForms(context);
                context.TabCount--;
                stringBuilder.AppendLine(context.Tabs + "}");
            }

            if (DefersFormsVisualReaction(context) && !isDerivedGumFormsFullyInCode)
            {
                stringBuilder.AppendLine(context.Tabs + "ReactToGeneratedVisual();");
            }

            if (isRootBuiltLikeByName)
            {
                context.TabCount--;
                stringBuilder.AppendLine(context.Tabs + "}");
                stringBuilder.AppendLine(context.Tabs + "finally");
                stringBuilder.AppendLine(context.Tabs + "{");
                stringBuilder.AppendLine(context.Tabs + "    global::Gum.Wireframe.GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;");
                stringBuilder.AppendLine(context.Tabs + "}");
                stringBuilder.AppendLine(context.Tabs + "if (!wasSuspended)");
                stringBuilder.AppendLine(context.Tabs + "{");
                stringBuilder.AppendLine(context.Tabs + $"    {rootVisual}.UpdateFontRecursive();");
                stringBuilder.AppendLine(context.Tabs + $"    {rootVisual}.UpdateLayout();");
                // References reading AbsoluteWidth and the like read zero while layout was suspended (#8635).
                if (context.ResolvedSyntaxVersion >= LiveLayoutReferencesMinimumSyntaxVersion)
                {
                    stringBuilder.AppendLine(context.Tabs + $"    {rootVisual}.ReevaluateLiveLayoutReferences();");
                }
                stringBuilder.AppendLine(context.Tabs + "}");
            }

            // If not fully in code, we do this in AfterFullCreation
            stringBuilder.AppendLine(context.Tabs + "CustomInitialize();");
        }

        if (visualApi == VisualApi.Gum)
        {
        }
        else
        {
            stringBuilder.AppendLine(context.Tabs + "GraphicalUiElement.IsAllLayoutSuspended = wasSuspended;");

        }

        DoInitialSizeUpdates(context);


        context.TabCount--;
        stringBuilder.AppendLine(context.Tabs + "}");
    }

    private void DoInitialSizeUpdates(CodeGenerationContext context)
    {
        var element = context.Element;

        foreach (var instance in element.Instances)
        {
            var isSkiaSharpCanvasView = IsOfXamarinFormsType(instance, "SkiaGumCanvasView");

            if (isSkiaSharpCanvasView)
            {
                var variableFinder = new RecursiveVariableFinder(instance, element);

                // See if its width or height units depend on children:
                var heightUnits = variableFinder.GetValue<DimensionUnitType>("HeightUnits");
                var widthUnits = variableFinder.GetValue<DimensionUnitType>("WidthUnits");

                if (heightUnits == DimensionUnitType.RelativeToChildren || widthUnits == DimensionUnitType.RelativeToChildren)
                {
                    if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
                    {
                        context.StringBuilder.AppendLine("// This hurts performance a little but it's needed because of an iOS MAUI bug where these do not behave the same as in Android");
                        if(context.Instance != null)
                        {
                            context.StringBuilder.AppendLine(context.Tabs + _codeGenerationNameVerifier.ToCSharpMemberName(context.Instance.Name) + ".ForceGumLayout();");
                            context.StringBuilder.AppendLine(context.Tabs + _codeGenerationNameVerifier.ToCSharpMemberName(context.Instance.Name) + ".UpdateDimensionsFromAutoSize();");
                        }
                    }
                }
            }
        }
    }

    private static bool GetIfShouldAddMainLayout(ElementSave element, CodeOutputProjectSettings projectSettings)
    {
        var elementBaseType = element?.BaseType;
        var isThisAbsoluteLayout = IsOfXamarinFormsType(element, "AbsoluteLayout");
        var isThisStackLayout = IsOfXamarinFormsType(element, "StackLayout");
        var isSkiaCanvasView = IsOfXamarinFormsType(element, "SkiaGumCanvasView");

        var isContainer = elementBaseType == "Container";

        var shouldAddMainLayout = !isSkiaCanvasView && !isContainer && !isThisStackLayout &&
            (projectSettings.OutputLibrary == OutputLibrary.XamarinForms || projectSettings.OutputLibrary == OutputLibrary.Maui);
        if (shouldAddMainLayout && element is ScreenSave && !string.IsNullOrEmpty(element.BaseType) && !projectSettings.BaseTypesNotCodeGenerated.Contains(element.BaseType))
        {
            shouldAddMainLayout = false;
        }

        return shouldAddMainLayout;
    }


    #endregion

    #region Top Level Methods

    /// <summary>
    /// The contents of the element's <c>.Generated.cs</c> file: the <c>//Code for</c> header line followed by
    /// <see cref="GetGeneratedCodeForElement"/>, with CRLF line endings throughout (see <see cref="GeneratedCodeText"/>).
    /// </summary>
    public string GetGeneratedFileText(ElementSave element, CodeOutputElementSettings elementSettings, CodeOutputProjectSettings projectSettings) =>
        GeneratedCodeText.ToCrLf($"//Code for {element}\n{GetGeneratedCodeForElement(element, elementSettings, projectSettings)}");

    public string GetGeneratedCodeForElement(ElementSave element, CodeOutputElementSettings elementSettings, CodeOutputProjectSettings projectSettings)
    {
        _debugOnlyLogic.ClearCache();
        _savedElementSettings.Clear();
        string code = GetGeneratedCodeForElementCore(element, elementSettings, projectSettings);

        // A Debug Only element (or one that inherits from one) has its whole generated file left out of release builds.
        if (_debugOnlyLogic.IsDebugOnly(element, elementSettings))
        {
            code = "#if DEBUG" + Environment.NewLine + code + "#endif" + Environment.NewLine;
        }
        return code;
    }

    private string GetGeneratedCodeForElementCore(ElementSave element, CodeOutputElementSettings elementSettings, CodeOutputProjectSettings projectSettings)
    {
        AssertSupportedCombination(projectSettings);

        #region Initial Values

        AdjustPixelValuesForDensity = projectSettings.AdjustPixelValuesForDensity;
        VisualApi visualApi = GetVisualApiForElement(element);

        var context = new CodeGenerationContext(_codeGenerationNameVerifier, element) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
        context.TabCount = 0;
        context.CodeOutputProjectSettings = projectSettings;
        context.ElementSettings = elementSettings;
        context.ResolvedSyntaxVersion = ResolveSyntaxVersion(projectSettings);
        context.UseFileScopedNamespace = ResolveUseFileScopedNamespace(projectSettings);
        using IDisposable memberNames = ReserveMemberNames(element, context);

        var stringBuilder = context.StringBuilder;

        #endregion

        #region Using Statements

        GenerateUsingStatements(context);

        #endregion

        #region Namespace Header/Opening {

        string namespaceName = GetElementNamespace(element, elementSettings, projectSettings);

        bool hasBlockNamespace = !string.IsNullOrEmpty(namespaceName) && !context.UseFileScopedNamespace;

        if (hasBlockNamespace)
        {
            stringBuilder.AppendLine(context.Tabs + $"namespace {namespaceName}");
            stringBuilder.AppendLine(context.Tabs + "{");
            context.TabCount++;
        }
        else if (!string.IsNullOrEmpty(namespaceName))
        {
            stringBuilder.AppendLine(context.Tabs + $"namespace {namespaceName};");
        }

        #endregion

        #region Class Header/Opening {

        GenerateClassHeader(context);
        stringBuilder.AppendLine(context.Tabs + "{");
        context.TabCount++;
        #endregion

        #region Register

        RegisterRuntimeType(context);

        #endregion

        AddGumFormsMembers(context);

        #region States

        FillWithStateEnums(context);
        FillWithStateProperties(context);

        #endregion

        #region Instances

        foreach (var instance in element.Instances.Where(item => item.DefinedByBase == false && !IsInstanceBlockedByEngineProfile(item)))
        {
            context.Instance = instance;
            using (GuardIfDebugOnly(stringBuilder, instance))
            {
                FillWithInstanceDeclaration(context);
            }
        }

        AddAbsoluteLayoutIfNecessary(element, context.TabCount, stringBuilder, projectSettings);

        stringBuilder.AppendLine();

        #endregion

        #region Animation Fields

        GenerateAnimationProperties(context);

        #endregion

        #region Variables (Exposed and "new")

        FillWithNewVariables(context);

        FillWithExposedVariables(context);
        // -- no need for AppendLine here since FillWithExposedVariables does it after every variable --
        #endregion

        GenerateConstructors(context);

        GenerateInitializeInstancesMethod(context);
        GenerateInitializeInstancesFromVisualMethod(context);
        GenerateGumElementSaveMethod(context);

        if (context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
        {
            GenerateAddToParentsMethod(context);
            GenerateApplyDefaultVariables(context);
        }
        else
        {
            context.StringBuilder.AppendLine(context.Tabs + "//Not assigning variables because Object Instantiation Type is set to By Name rather than Fully In Code");
        }

        GenerateApplyLocalizationMethod(element, context.TabCount, stringBuilder);

        GenerateDeferredFormsVisualReaction(context);

        stringBuilder.AppendLine(context.Tabs + "partial void CustomInitialize();");

        #region Class Closing }
        context.TabCount--;
        stringBuilder.AppendLine(context.Tabs + "}");
        #endregion

        if (hasBlockNamespace)
        {
            context.TabCount--;
            stringBuilder.AppendLine(context.Tabs + "}");
        }

        return stringBuilder.ToString();
    }

    /// <summary>
    /// Generates a per-project fallback-registration file that embeds <paramref name="project"/>'s
    /// Standard Element (<see cref="StandardElementSave"/>) definitions (JSON for a <c>.gumj</c> project,
    /// XML otherwise) and registers them
    /// with <see cref="ObjectFinder.RegisterFallbackStandardElements"/> via a
    /// <see cref="ModuleInitializerAttribute"/>. Without this, Standard-Element-owned category/state
    /// assignments (e.g. a NineSlice's <c>ColorCategoryState</c>) silently no-op in code-only games,
    /// where no <see cref="GumProjectSave"/> is ever loaded so
    /// <see cref="ObjectFinder.GetStandardElement(string)"/> would otherwise return null (issue #3505).
    /// </summary>
    /// <returns>
    /// The generated C# source, or null when <paramref name="projectSettings"/>'s
    /// <see cref="CodeOutputProjectSettings.OutputLibrary"/> is <see cref="OutputLibrary.XamarinForms"/>,
    /// <see cref="OutputLibrary.WPF"/>, or <see cref="OutputLibrary.Maui"/> — those libraries don't use
    /// Gum's string-based SetProperty/state-category convention, so the fallback registry would be inert.
    /// </returns>
    public string? GenerateStandardElementsFallbackCode(GumProjectSave project, CodeOutputProjectSettings projectSettings)
    {
        if (projectSettings.OutputLibrary == OutputLibrary.XamarinForms ||
            projectSettings.OutputLibrary == OutputLibrary.WPF ||
            projectSettings.OutputLibrary == OutputLibrary.Maui)
        {
            return null;
        }

        // Embed JSON read by the source-generated (trim/AOT-safe) GumJsonFileSerializer, which every
        // runtime stamped syntax version 5 or later ships, whatever the project's own file format:
        // XmlSerializer in a [ModuleInitializer] crashes NativeAOT games before Main (#9357).
        bool embedJson = ResolveSyntaxVersion(projectSettings) >= 5;

        StringBuilder stringBuilder = new StringBuilder();
        stringBuilder.AppendLine("// This code was generated by Gum. Do not modify directly - modifications will");
        stringBuilder.AppendLine("// be lost the next time this file is generated.");
        stringBuilder.AppendLine("//");
        stringBuilder.AppendLine("// Registers the project's Standard Elements so category/state assignments on them");
        stringBuilder.AppendLine("// (e.g. NineSlice.ColorCategoryState) work in code-only games that never load a .gumx.");
        stringBuilder.AppendLine("// Do not delete this file: without it those assignments silently do nothing.");
        stringBuilder.AppendLine();
        stringBuilder.AppendLine("using Gum.DataTypes;");
        if (embedJson)
        {
            stringBuilder.AppendLine("using Gum.DataTypes.Serialization.Json;");
        }
        stringBuilder.AppendLine("using Gum.Managers;");
        stringBuilder.AppendLine("using System.Collections.Generic;");
        if (!embedJson)
        {
            stringBuilder.AppendLine("using System.IO;");
        }
        stringBuilder.AppendLine("using System.Runtime.CompilerServices;");
        if (!embedJson)
        {
            stringBuilder.AppendLine("using System.Xml.Serialization;");
        }
        stringBuilder.AppendLine();

        bool hasBlockNamespace = !string.IsNullOrEmpty(projectSettings.RootNamespace) &&
            !ResolveUseFileScopedNamespace(projectSettings);
        string indent = hasBlockNamespace ? "    " : "";

        if (hasBlockNamespace)
        {
            stringBuilder.AppendLine($"namespace {projectSettings.RootNamespace}");
            stringBuilder.AppendLine("{");
        }
        else if (!string.IsNullOrEmpty(projectSettings.RootNamespace))
        {
            stringBuilder.AppendLine($"namespace {projectSettings.RootNamespace};");
            stringBuilder.AppendLine();
        }

        stringBuilder.AppendLine(indent + "internal static class StandardElementsCodeGenRegistration");
        stringBuilder.AppendLine(indent + "{");
        AppendStartupInitializerAttribute(stringBuilder, indent + "    ", "[ModuleInitializer]");
        stringBuilder.AppendLine(indent + "    internal static void RegisterFallbackStandardElements()");
        stringBuilder.AppendLine(indent + "    {");
        if (embedJson)
        {
            AppendJsonStandardsDeserialization(project, stringBuilder, indent + "        ");
        }
        else
        {
            AppendXmlStandardsDeserialization(project, stringBuilder, indent + "        ");
        }
        stringBuilder.AppendLine(indent + "        foreach (StandardElementSave standard in standards)");
        stringBuilder.AppendLine(indent + "        {");
        stringBuilder.AppendLine(indent + "            standard.Initialize(defaultState: null, tolerateMissingDefaultStates: true);");
        stringBuilder.AppendLine(indent + "        }");
        stringBuilder.AppendLine(indent + "        ObjectFinder.Self.RegisterFallbackStandardElements(standards);");
        stringBuilder.AppendLine(indent + "    }");
        stringBuilder.AppendLine(indent + "}");

        if (hasBlockNamespace)
        {
            stringBuilder.AppendLine("}");
        }

        return stringBuilder.ToString();
    }

    private static void AppendXmlStandardsDeserialization(GumProjectSave project, StringBuilder stringBuilder, string indent)
    {
        XmlSerializer serializer = GumFileSerializer.GetCompactSerializer(typeof(List<StandardElementSave>));

        string xml;
        using (StringWriter writer = new StringWriter())
        {
            serializer.Serialize(writer, project.StandardElements.ToList());
            xml = writer.ToString();
        }

        stringBuilder.AppendLine(indent + "XmlSerializer serializer = GumFileSerializer.GetCompactSerializer(typeof(List<StandardElementSave>));");
        stringBuilder.AppendLine(indent + "string xml = @\"" + xml.Replace("\"", "\"\"") + "\";");
        stringBuilder.AppendLine(indent + "using StringReader reader = new StringReader(xml);");
        // Deserialize(TextReader) trips CA5369 even in generated files; an XmlReader (DTD processing
        // prohibited by default) is what the analyzer asks for.
        stringBuilder.AppendLine(indent + "using global::System.Xml.XmlReader xmlReader = global::System.Xml.XmlReader.Create(reader);");
        stringBuilder.AppendLine(indent + "List<StandardElementSave> standards = (List<StandardElementSave>)serializer.Deserialize(xmlReader);");
    }

    private static void AppendJsonStandardsDeserialization(GumProjectSave project, StringBuilder stringBuilder, string indent)
    {
        stringBuilder.AppendLine(indent + "string[] standardsJson =");
        stringBuilder.AppendLine(indent + "{");
        foreach (StandardElementSave standard in project.StandardElements)
        {
            string json = GumJsonFileSerializer.SerializeElement(standard);
            stringBuilder.AppendLine(indent + "    @\"" + json.Replace("\"", "\"\"") + "\",");
        }
        stringBuilder.AppendLine(indent + "};");
        stringBuilder.AppendLine(indent + "List<StandardElementSave> standards = new List<StandardElementSave>(standardsJson.Length);");
        stringBuilder.AppendLine(indent + "foreach (string json in standardsJson)");
        stringBuilder.AppendLine(indent + "{");
        stringBuilder.AppendLine(indent + "    standards.Add(GumJsonFileSerializer.DeserializeElement<StandardElementSave>(json));");
        stringBuilder.AppendLine(indent + "}");
    }

    // Methods the generator declares on every class it writes; an instance or variable of the same name would collide.
    private static readonly string[] GeneratedMethodNames =
    {
        "CustomInitialize", "InitializeInstances", "InitializeInstancesFromVisual", "AssignParents",
        "ApplyDefaultVariables", "ApplyLocalization", "ApplyState", "AfterFullCreation",
        "ReactToVisualChanged", "ReactToGeneratedVisual", "RegisterRuntimeType", GumElementSaveMethodName,
        CreateRootVisualMethodName,
    };

    private IDisposable ReserveMemberNames(ElementSave element, CodeGenerationContext context)
    {
        List<string> reserved = new List<string>(GeneratedMethodNames);
        string? className = GetClassNameForType(element, context.VisualApi, context);
        if (className != null)
        {
            reserved.Add(className);
        }
        foreach (StateSaveCategory category in element.Categories)
        {
            // The category's nested enum and its state property are both members of the class.
            reserved.Add(_codeGenerationNameVerifier.ToCSharpName(category.Name));
            reserved.Add(_codeGenerationNameVerifier.ToCSharpName(category.Name) + "State");
        }
        return _codeGenerationNameVerifier.ReserveMemberNames(reserved);
    }

    /// <summary>
    /// A C# literal for <paramref name="value"/>. A value with a line break becomes a regular literal with
    /// <c>\n</c> and <c>\r</c> escaped, because a raw line break inside a verbatim literal changes the
    /// string's value whenever the file's line endings are converted (editor, git, <see cref="GeneratedCodeText"/>).
    /// </summary>
    internal static string ToStringLiteral(string value)
    {
        if (value.IndexOfAny(new[] { '\r', '\n', '\u0085', '\u2028', '\u2029' }) < 0)
        {
            return "@\"" + value.Replace("\"", "\"\"") + "\"";
        }

        StringBuilder literal = new StringBuilder(value.Length + 8);
        literal.Append('"');
        foreach (char c in value)
        {
            literal.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\r' => "\\r",
                '\n' => "\\n",
                '\u0085' => "\\u0085",
                '\u2028' => "\\u2028",
                '\u2029' => "\\u2029",
                _ => c.ToString(),
            });
        }
        literal.Append('"');
        return literal.ToString();
    }

    public string GetCodeForInstance(InstanceSave instance, ElementSave element, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        _debugOnlyLogic.ClearCache();
        _savedElementSettings.Clear();
        var context = new CodeGenerationContext(_codeGenerationNameVerifier, element) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
        if (IsInstanceBlockedByEngineProfile(instance))
        {
            return string.Empty;
        }
        context.Instance = instance;
        context.CodeOutputProjectSettings = codeOutputProjectSettings;
        context.ElementSettings = GetSavedElementSettings(element);
        context.ResolvedSyntaxVersion = ResolveSyntaxVersion(codeOutputProjectSettings);
        using IDisposable memberNames = ReserveMemberNames(element, context);
        var stringBuilder = context.StringBuilder;

        FillWithInstanceDeclaration(context);

        FillWithInstanceInstantiation(context);

        FillWithNonParentVariableAssignments(context);

        FillWithParentAssignments(context);

        var code = stringBuilder.ToString();
        return code;
    }


    #endregion

    #region Animation Fields

    /// <summary>
    /// Gets the ElementAnimationsSave for the specified element, if it exists.
    /// </summary>
    private ElementAnimationsSave? GetElementAnimationsSave(ElementSave element)
    {
        if (element == null)
        {
            return null;
        }

        var fullPathXmlForElement = ElementFilePathHelper.GetFullPathXmlFile(element, ProjectDirectory);
        if (fullPathXmlForElement == null)
        {
            return null;
        }

        // Suffix follows the open project's own format so a .gumj project finds .ganj rather than
        // silently generating code with no animations (issue #4595).
        bool isJsonFormat = GumProjectSave.IsJsonFormat(ObjectFinder.Self.GumProjectSave?.FullFileName ?? "");
        FilePath animationFileName = fullPathXmlForElement.RemoveExtension().FullPath +
            ElementAnimationsSave.GetFileNameSuffix(isJsonFormat);

        if (!animationFileName.Exists())
        {
            return null;
        }

        try
        {
            return ElementAnimationsSave.Load(animationFileName.FullPath);
        }
        catch
        {
            // If deserialization fails, return null
            return null;
        }
    }

    /// <summary>
    /// Generates AnimationRuntime properties for all animations defined for the element.
    /// </summary>
    private void GenerateAnimationProperties(CodeGenerationContext context)
    {
        var elementAnimations = GetElementAnimationsSave(context.Element);
        
        if (elementAnimations == null || elementAnimations.Animations == null || elementAnimations.Animations.Count == 0)
        {
            return;
        }

        context.StringBuilder.AppendLine();
        context.StringBuilder.AppendLine(context.Tabs + "#region Animation Fields");

        foreach (var animation in elementAnimations.Animations)
        {
            if (string.IsNullOrEmpty(animation.Name))
            {
                continue;
            }

            var fieldName = _codeGenerationNameVerifier.ToCSharpMemberName(animation.Name);
            context.StringBuilder.AppendLine(context.Tabs + $"public AnimationRuntime {fieldName} {{get; protected set;}}");
        }

        context.StringBuilder.AppendLine(context.Tabs + "#endregion");
    }

    /// <summary>
    /// Generates initialization code for AnimationRuntime fields.
    /// </summary>
    private void GenerateAnimationFieldInitializations(CodeGenerationContext context)
    {
        var elementAnimations = GetElementAnimationsSave(context.Element);
        
        if (elementAnimations == null || elementAnimations.Animations == null || elementAnimations.Animations.Count == 0)
        {
            return;
        }

        foreach (var animation in elementAnimations.Animations)
        {
            if (string.IsNullOrEmpty(animation.Name))
            {
                continue;
            }

            var fieldName = _codeGenerationNameVerifier.ToCSharpMemberName(animation.Name);
            var animationName = animation.Name;
            context.StringBuilder.AppendLine(context.Tabs + $"{fieldName} = this.Visual.GetAnimation(\"{animationName}\");");
        }
    }

    #endregion

    #region States

    public string GetCodeForState(ElementSave container, StateSave stateSave, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        _debugOnlyLogic.ClearCache();
        var stringBuilder = new StringBuilder();

        var context = new CodeGenerationContext(_codeGenerationNameVerifier, container) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
        context.CodeOutputProjectSettings = codeOutputProjectSettings;
        context.ResolvedSyntaxVersion = ResolveSyntaxVersion(codeOutputProjectSettings);


        FillWithVariablesInState(stateSave, stringBuilder, 0, context);

        var code = stringBuilder.ToString();
        return code;
    }

    private static VariableSave[] GetVariablesToAssignOnState(StateSave stateSave)
    {
        VariableSave[] variablesToConsider = stateSave.Variables
            // Parent is written first, by FillWithStateParentAssignments (Gum Forms only).
            .Where(item => item.GetRootName() != "Parent")
            .ToArray();
        return variablesToConsider;
    }

    private void FillWithStateEnums(CodeGenerationContext context)
    {
        // for now we'll just do categories. We may need to get uncategorized at some point...
        foreach (var category in context.Element.Categories)
        {
            context.StringBuilder.AppendLine(ToTabs(context.TabCount) + $"public enum {_codeGenerationNameVerifier.ToCSharpName(category.Name)}");
            context.StringBuilder.AppendLine(ToTabs(context.TabCount) + "{");
            context.TabCount++;

            foreach (var state in category.States)
            {
                context.StringBuilder.AppendLine(ToTabs(context.TabCount) + $"{_codeGenerationNameVerifier.ToCSharpName(state.Name)},");
            }

            context.TabCount--;
            context.StringBuilder.AppendLine(ToTabs(context.TabCount) + "}");
        }
    }

    private void FillWithStateProperties(CodeGenerationContext context)
    {
        var isXamarinForms = GetVisualApiForElement(context.Element) == VisualApi.XamarinForms;
        var containerClassName = GetClassNameForType(context.Element, GetVisualApiForElement(context.Element), context);

        if(containerClassName != null)
        {
            foreach (var category in context.Element.Categories)
            {
                FillWithStatePropertiesForCategory(context.Element, context.StringBuilder, context.TabCount, context.CodeOutputProjectSettings, context.ResolvedSyntaxVersion, isXamarinForms, containerClassName, category);
            }
        }
    }

    private int FillWithStatePropertiesForCategory(ElementSave element, StringBuilder stringBuilder, int tabCount, CodeOutputProjectSettings codeProjectSettings, int resolvedSyntaxVersion, bool isXamarinForms, string containerClassName, StateSaveCategory category)
    {
        // If it's Xamarin Forms we want to have the states be bindable

        stringBuilder.AppendLine();

        string categoryName = _codeGenerationNameVerifier.ToCSharpName(category.Name);
        string enumDeclarator = categoryName + "?"; // Enum types need to be nullable because there could be no category set

        // The state property deliberately replaces a same-named member on the base Forms
        // control (MenuItem declares a MenuItemCategoryState constant), so say so explicitly.
        string possibleNew = GetIfNameHidesFormsBaseMember($"{categoryName}State", element, codeProjectSettings)
            ? "new "
            : string.Empty;

        if (codeProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
        {

            if (isXamarinForms)
            {

                stringBuilder.AppendLine($"{ToTabs(tabCount)}public static readonly BindableProperty {categoryName}StateProperty = " +
                    $"BindableProperty.Create(nameof({categoryName}State),typeof({enumDeclarator}),typeof({containerClassName}), defaultBindingMode: BindingMode.TwoWay, propertyChanged:Handle{categoryName}StatePropertyChanged);");

                stringBuilder.AppendLine(ToTabs(tabCount) + $"public {enumDeclarator} {categoryName}State");
                stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                tabCount++;
                stringBuilder.AppendLine(ToTabs(tabCount) + $"get => ({enumDeclarator})GetValue({categoryName}StateProperty);");
                stringBuilder.AppendLine(ToTabs(tabCount) + $"set => SetValue({categoryName}StateProperty, value);");
                tabCount--;
                stringBuilder.AppendLine(ToTabs(tabCount) + "}");

                stringBuilder.AppendLine(ToTabs(tabCount) + $"private static void Handle{categoryName}StatePropertyChanged(BindableObject bindable, object oldValue, object newValue)");
                stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                tabCount++;
                stringBuilder.AppendLine(ToTabs(tabCount) + $"var casted = bindable as {containerClassName};");
                stringBuilder.AppendLine(ToTabs(tabCount) + $"var value = ({enumDeclarator})newValue;");
                CodeGenerationContext context = new CodeGenerationContext(_codeGenerationNameVerifier, element) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
                context.ThisPrefix = "casted";
                context.TabCount = tabCount;
                context.CodeOutputProjectSettings = codeProjectSettings;

                AddStateApplication(context, stringBuilder, category);

                // We may need to invalidate surfaces here if any objects that have variables assigned are skia canvases
                // Update November 29, 2022
                // Currently we brute-force it by calling InvalidateSurface on all objects and their EffectiveManagers.
                // Could this be expensive? I think that this just flips a flag, and it will happen so fast that actual
                // redraws only occur 1 time. But if it's slow, we could hashset which manages have been invalidated and
                // make sure each one is only invalidated one time.
                // Update April 25, 2024
                // This is slow because it invalidates all surfaces, even if they aren't associated with the objects being
                // assigned. Therefore, we should only invalidate for instances which have variables assigned in this category.
                var instancesNamesWithVariablesAssigned = category.States.SelectMany(item => item.Variables).Select(item => item.SourceObject).Distinct().ToList();

                var instances = element.Instances.Where(item => instancesNamesWithVariablesAssigned.Contains(item.Name)).ToList();

                foreach (var item in instances)
                {
                    if (item.BaseType.EndsWith("/SkiaSharpCanvasView"))
                    {
                        stringBuilder.AppendLine(ToTabs(tabCount) + $"casted.{_codeGenerationNameVerifier.ToCSharpMemberName(item.Name)}.InvalidateSurface();");
                    }
                    else if (GetVisualApiForInstance(item, element) == VisualApi.Gum)
                    {
                        stringBuilder.AppendLine(ToTabs(tabCount) + $"casted.{_codeGenerationNameVerifier.ToCSharpMemberName(item.Name)}.EffectiveManagers?.InvalidateSurface();");
                    }
                }
                if (element.BaseType?.EndsWith("/SkiaGumCanvasView") == true)
                {
                    stringBuilder.AppendLine(ToTabs(tabCount) + $"casted.InvalidateSurface();");
                }

                tabCount--;
                stringBuilder.AppendLine(ToTabs(tabCount) + "}");

            }
            else
            {
                var categoryFieldName = char.ToLowerInvariant(category.Name[0]) + category.Name.Substring(1);
                if(categoryFieldName.StartsWith("@"))
                {
                    // remove "@" because we'll have an underscore
                    categoryFieldName = categoryFieldName.Substring(1);
                }
                if(enumDeclarator.StartsWith("_"))
                {
                    // The enum name already has an underscore, so we have to prefix another underscore.
                    // Otherwise the property and the field name will both have the same name.
                    categoryFieldName = "_" + categoryFieldName;
                }
                // The setter sets the state's values in code and records the state by name, so the getter, Forms
                // and hot reload, which apply and read states by name, all see it. Older runtimes lack both calls.
                bool readsAppliedState = resolvedSyntaxVersion >= AppliedStateGetterMinimumSyntaxVersion;
                string visualTarget = codeProjectSettings.OutputLibrary == OutputLibrary.GumForms ? "this.Visual" : "this";

                if (!readsAppliedState)
                {
                    stringBuilder.AppendLine(ToTabs(tabCount) + $"private {enumDeclarator} _{categoryFieldName}State;");
                }

                stringBuilder.AppendLine(ToTabs(tabCount) + $"public {possibleNew}{enumDeclarator} {categoryName}State");

                stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                tabCount++;
                if (!readsAppliedState)
                {
                    stringBuilder.AppendLine(ToTabs(tabCount) + $"get => _{categoryFieldName}State;");
                }
                else
                {
                    AppendAppliedStateGetter(stringBuilder, tabCount, visualTarget, category, categoryName);
                }
                stringBuilder.AppendLine(ToTabs(tabCount) + $"set");

                stringBuilder.AppendLine(ToTabs(tabCount) + "{");
                tabCount++;
                if (!readsAppliedState)
                {
                    stringBuilder.AppendLine(ToTabs(tabCount) + $"_{categoryFieldName}State = value;");
                }
                CodeGenerationContext context = new CodeGenerationContext(_codeGenerationNameVerifier, element) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
                context.TabCount = tabCount;
                context.CodeOutputProjectSettings = codeProjectSettings;
                context.ResolvedSyntaxVersion = resolvedSyntaxVersion;

                AddStateApplication(context, stringBuilder, category, readsAppliedState ? visualTarget : null);


                context.TabCount--;
                stringBuilder.AppendLine(ToTabs(context.TabCount) + "}");

                context.TabCount--;
                stringBuilder.AppendLine(ToTabs(context.TabCount) + "}");
            }
        }
        else
        {
            var propertyName = $"{categoryName}State";

            var fieldName = char.ToLowerInvariant(propertyName[0]) + propertyName.Substring(1);

            if(fieldName.StartsWith("@"))
            {
                fieldName = fieldName.Substring(1);
            }

            fieldName = "_" + fieldName;

            var categories = "Categories";
            var thisOptionalVisual = "this";
            if (codeProjectSettings.OutputLibrary == OutputLibrary.GumForms)
            {
                categories = "Visual.Categories";
                thisOptionalVisual = "this.Visual";
            }

            // The getter reads the state the visual last applied, so a state set through ApplyState or
            // SetProperty (as Forms does) reads back too. Older runtimes lack GetAppliedState.
            bool getterReadsAppliedState = resolvedSyntaxVersion >= AppliedStateGetterMinimumSyntaxVersion;

            if (!getterReadsAppliedState)
            {
                stringBuilder.AppendLine(ToTabs(tabCount) + $"{categoryName}? {fieldName};");
            }

            stringBuilder.AppendLine(ToTabs(tabCount) + $"public {possibleNew}{categoryName}? {propertyName}");

            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;

            if (!getterReadsAppliedState)
            {
                stringBuilder.AppendLine(ToTabs(tabCount) + $"get => {fieldName};");
            }
            else
            {
                AppendAppliedStateGetter(stringBuilder, tabCount, thisOptionalVisual, category, categoryName);
            }

            stringBuilder.AppendLine(ToTabs(tabCount) + $"set");

            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;

            if (!getterReadsAppliedState)
            {
                stringBuilder.AppendLine(ToTabs(tabCount) + $"{fieldName} = value;");
            }

            // A category without states has no name to apply (and a switch with only a throwing default
            // would make the code after it unreachable, CS0162).
            if (category.States.Count == 0)
            {
                tabCount--;
                stringBuilder.AppendLine(ToTabs(tabCount) + "}");
                tabCount--;
                stringBuilder.AppendLine(ToTabs(tabCount) + "}");
                return tabCount;
            }

            stringBuilder.AppendLine(ToTabs(tabCount) + $"if(value != null)");
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;

            // A switch maps the enum to the state name without allocating (a lambda capturing value and a
            // boxed ToString did, on every set). ApplyState(category, name) records the state for hot reload.
            stringBuilder.AppendLine(ToTabs(tabCount) + "string stateName;");
            stringBuilder.AppendLine(ToTabs(tabCount) + "switch (value.Value)");
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;
            foreach (var state in category.States)
            {
                stringBuilder.AppendLine(ToTabs(tabCount) +
                    $"case {categoryName}.{_codeGenerationNameVerifier.ToCSharpName(state.Name)}: stateName = {ToStringLiteral(state.Name)}; break;");
            }
            stringBuilder.AppendLine(ToTabs(tabCount) + "default: throw new global::System.ArgumentOutOfRangeException(nameof(value));");
            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");

            stringBuilder.AppendLine(ToTabs(tabCount) + $"if({categories}.ContainsKey(\"{category}\"))");
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;
            stringBuilder.AppendLine(ToTabs(tabCount) + $"{thisOptionalVisual}.ApplyState(\"{category}\", stateName);");
            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");
            stringBuilder.AppendLine(ToTabs(tabCount) + $"else");
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;

            string tagElement = codeProjectSettings.OutputLibrary == OutputLibrary.GumForms
                ? "(global::Gum.DataTypes.ElementSave)this.Visual.Tag"
                : "(global::Gum.DataTypes.ElementSave)this.Tag";

            // Tag is the most derived element, so a category defined on a base is found through the BaseType chain (#9439).
            stringBuilder.AppendLine(ToTabs(tabCount) +
                $"var category = global::Gum.DataTypes.ElementSaveExtensionMethods.GetStateSaveCategoryRecursively({tagElement}, {ToStringLiteral(category.Name)});");
            // A loop, not a lambda: a lambda capturing stateName would allocate its closure on every set.
            stringBuilder.AppendLine(ToTabs(tabCount) + "foreach (var state in category.States)");
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;
            stringBuilder.AppendLine(ToTabs(tabCount) + "if (state.Name == stateName)");
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;
            stringBuilder.AppendLine(ToTabs(tabCount) + $"{thisOptionalVisual}.ApplyState(state);");
            if (getterReadsAppliedState)
            {
                // ApplyState(StateSave) records nothing, so record the name for the getter.
                stringBuilder.AppendLine(ToTabs(tabCount) + $"{thisOptionalVisual}.RecordAppliedState(\"{category.Name}\", stateName);");
            }
            stringBuilder.AppendLine(ToTabs(tabCount) + "break;");
            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");
            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");
            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");


            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");

            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");
            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");


        }

        return tabCount;
    }

    /// <summary>
    /// Writes the body of a state property setter that applies the state's variables. A category
    /// without states has nothing to switch on (an empty switch is CS1522), so it writes nothing.
    /// </summary>
    private void AddStateApplication(CodeGenerationContext context, StringBuilder stringBuilder, StateSaveCategory category,
        string? recordAppliedStateOn = null)
    {
        if (category.States.Count > 0)
        {
            CreateStateVariableAssignmentSwitch(stringBuilder, category, context, recordAppliedStateOn);
        }
    }

    /// <summary>
    /// Writes a getter that maps the state <paramref name="target"/> last applied in the category to the enum,
    /// or null when none is applied or the name matches no state.
    /// </summary>
    private void AppendAppliedStateGetter(StringBuilder stringBuilder, int tabCount, string target, StateSaveCategory category, string categoryName)
    {
        if (category.States.Count == 0)
        {
            stringBuilder.AppendLine(ToTabs(tabCount) + "get => null;");
            return;
        }
        stringBuilder.AppendLine(ToTabs(tabCount) + "get");
        stringBuilder.AppendLine(ToTabs(tabCount) + "{");
        tabCount++;
        stringBuilder.AppendLine(ToTabs(tabCount) + $"switch ({target}.GetAppliedState(\"{category.Name}\"))");
        stringBuilder.AppendLine(ToTabs(tabCount) + "{");
        tabCount++;
        foreach (var state in category.States)
        {
            stringBuilder.AppendLine(ToTabs(tabCount) +
                $"case {ToStringLiteral(state.Name)}: return {categoryName}.{_codeGenerationNameVerifier.ToCSharpName(state.Name)};");
        }
        stringBuilder.AppendLine(ToTabs(tabCount) + "default: return null;");
        tabCount--;
        stringBuilder.AppendLine(ToTabs(tabCount) + "}");
        tabCount--;
        stringBuilder.AppendLine(ToTabs(tabCount) + "}");
    }

    private void CreateStateVariableAssignmentSwitch(StringBuilder stringBuilder, StateSaveCategory category, CodeGenerationContext context,
        string? recordAppliedStateOn = null)
    {
        stringBuilder.AppendLine(ToTabs(context.TabCount) + "switch (value)");
        stringBuilder.AppendLine(ToTabs(context.TabCount) + "{");
        context.TabCount++;

        string categoryName = _codeGenerationNameVerifier.ToCSharpName(category.Name);

        foreach (var state in category.States)
        {
            stringBuilder.AppendLine(ToTabs(context.TabCount) + $"case {categoryName}.{_codeGenerationNameVerifier.ToCSharpName(state.Name)}:");
            context.TabCount++;

            FillWithVariablesInState(state, stringBuilder, context.TabCount, context);
            if (recordAppliedStateOn != null)
            {
                stringBuilder.AppendLine(ToTabs(context.TabCount) +
                    $"{recordAppliedStateOn}.RecordAppliedState(\"{category.Name}\", {ToStringLiteral(state.Name)});");
            }

            stringBuilder.AppendLine(ToTabs(context.TabCount) + "break;");
            context.TabCount--;
        }

        context.TabCount--;
        stringBuilder.AppendLine(ToTabs(context.TabCount) + "}");
    }

    /// <summary>
    /// Variables whose runtime property only exists from a given syntax version on, keyed by root
    /// name. Codegen omits them below that version so generated code still compiles against older runtimes.
    /// </summary>
    private static readonly Dictionary<string, int> MinimumSyntaxVersionByVariableRootName = new Dictionary<string, int>
    {
        // #4880: older NineSliceRuntime/SpriteRuntime lack ColorOperation.
        ["ColorOperation"] = 5,
        // #8410: older GraphicalUiElement lacks IgnoredByParentLayout.
        ["IgnoredByParentLayout"] = 8,
        // #8587: older TextRuntime lacks LetterSpacing.
        ["LetterSpacing"] = 10,
        // #8797: older GraphicalUiElement lacks ClipMode.
        ["ClipMode"] = 10,
        // Older GraphicalUiElement lacks ReversesChildren.
        ["ReversesChildren"] = 10,
    };

    // #8263: Blend.Subtract exists only from runtime syntax version 8 on. Older runtimes get a comment
    // in place of the assignment, so the value is not dropped without a trace.
    private const int BlendSubtractMinimumSyntaxVersion = 8;

    // #8635: GraphicalUiElement.ReevaluateLiveLayoutReferences is public from runtime syntax version 9 on.
    private const int LiveLayoutReferencesMinimumSyntaxVersion = 9;

    private static string? GetUnsupportedValueComment(VariableSave variable, CodeGenerationContext context)
    {
        // Keyed on the value, not the name: an exposed variable carries it under its own name.
        if (context.ResolvedSyntaxVersion < BlendSubtractMinimumSyntaxVersion
            && variable.Value is global::Gum.RenderingLibrary.Blend.Subtract)
        {
            return $"// Blend.Subtract needs runtime syntax version {BlendSubtractMinimumSyntaxVersion}; update the Gum runtime NuGet package to generate this assignment.";
        }

        return null;
    }

    // #8605: PolygonRuntime gained the fill channels at syntax version 10; Circle and Rectangle had them before,
    // so this gate is keyed by the owner's standard type, not only the name.
    private const int PolygonFillMinimumSyntaxVersion = 10;
    private const int AppliedStateGetterMinimumSyntaxVersion = 11;

    private static readonly HashSet<string> PolygonFillVariableNames = new HashSet<string>
    {
        "IsFilled", "FillRed", "FillGreen", "FillBlue", "FillAlpha",
    };

    private static bool GetIfVariableSupportedBySyntaxVersion(VariableSave variable, CodeGenerationContext context)
    {
        string rootName = variable.GetRootName();
        if (!IsRootNameSupportedBySyntaxVersion(rootName, context.ResolvedSyntaxVersion))
        {
            return false;
        }

        if (context.ResolvedSyntaxVersion < PolygonFillMinimumSyntaxVersion &&
            PolygonFillVariableNames.Contains(rootName) &&
            GetRootStandardNameOfVariableOwner(variable, context) == "Polygon")
        {
            return false;
        }

        return true;
    }

    private static bool IsRootNameSupportedBySyntaxVersion(string rootName, int syntaxVersion) =>
        !MinimumSyntaxVersionByVariableRootName.TryGetValue(rootName, out int minimumVersion) || syntaxVersion >= minimumVersion;

    private static string? GetRootStandardNameOfVariableOwner(VariableSave variable, CodeGenerationContext context)
    {
        string? sourceObject = variable.SourceObject;
        if (sourceObject == null)
        {
            return ObjectFinder.Self.GetRootStandardElementSave(context.Element)?.Name;
        }

        InstanceSave? instance = context.Element.GetInstance(sourceObject);
        return instance == null ? null : ObjectFinder.Self.GetRootStandardElementSave(instance)?.Name;
    }

    private void FillWithVariablesInState(StateSave stateSave, StringBuilder stringBuilder, int tabCount, CodeGenerationContext context)
    {
#if DEBUG
        if (context.CodeOutputProjectSettings == null)
        {
            throw new NullReferenceException("context.CodeOutputProjectSettings should not be null");
        }
#endif
        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
        {
            FillWithStateParentAssignments(stateSave, stringBuilder, tabCount, context);
        }

        VariableSave[] variablesToConsider = GetVariablesToAssignOnState(stateSave)
            .Where(item => GetIfVariableSupportedBySyntaxVersion(item, context))
            .ToArray();
        // Like the runtime's StateApplyOrder: a value beats a state picked next to it. A pick of the element's own state
        // can set variables of any instance, so it goes ahead of all of them; an instance's pick is ordered in its group.
        if (variablesToConsider.Any(item => IsRootCategoryState(item, context.Element)))
        {
            variablesToConsider = variablesToConsider.OrderBy(item => item.IsState(context.Element) ? 0 : 1).ToArray();
        }

        var variableGroups = variablesToConsider.GroupBy(item => item.SourceObject);

        foreach (var group in variableGroups)
        {
            InstanceSave? instance = null;
            var instanceName = group.Key;

            if (instanceName != null)
            {
                instance = context.Element.GetInstance(instanceName);
            }

            // Variables assigned on an instance the engine profile does not support are dormant with it.
            if (IsInstanceBlockedByEngineProfile(instance))
            {
                continue;
            }
            context.Instance = instance;
            using var debugGuard = GuardIfDebugOnly(stringBuilder, instance);

            #region Determine visual API (Gum or Forms)

            VisualApi visualApi = VisualApi.Gum;

            var defaultState = context.Element.DefaultState!;
            bool? isXamForms = false;
            if (instance == null)
            {
                isXamForms = defaultState.GetValueRecursive($"IsXamarinFormsControl") as bool?;
            }
            else
            {
                isXamForms = defaultState.GetValueRecursive($"{instance.Name}.IsXamarinFormsControl") as bool?;
            }
            if (isXamForms == true)
            {
                visualApi = VisualApi.XamarinForms;
            }

            #endregion

            ElementSave? baseElement = null;
            if (instance == null)
            {
                baseElement = Gum.Managers.ObjectFinder.Self.GetElementSave(context.Element.BaseType) ?? context.Element;
            }
            else
            {
                baseElement = Gum.Managers.ObjectFinder.Self.GetElementSave(instance?.BaseType ?? string.Empty);
            }

            // could be null if the element references an element that doesn't exist.
            if (baseElement != null)
            {
                var baseDefaultState = baseElement.DefaultState!;
                RecursiveVariableFinder baseRecursiveVariableFinder = new RecursiveVariableFinder(baseDefaultState);


                // The element's own variables are written on its own control, the derived class itself, which
                // can have a Forms behavior its base type does not.
                ElementSave controlElement = instance == null ? context.Element : baseElement;

                List<VariableSave> variablesForThisInstance = group
                    .Where(item => GetIfVariableShouldBeIncludedForInstance(
                        instance, item, stateSave, baseRecursiveVariableFinder, baseElement, controlElement, context.Element, context.CodeOutputProjectSettings.OutputLibrary))
                    .OrderBy(item => item.IsState(context.Element) ? 0 : 1)
                    .ToList();


                List<VariableSave> variablesBeforeSetters = TakeVariablesBeforeSetters(variablesForThisInstance, stateSave, context.Element);
                if (variablesBeforeSetters.Count > 0)
                {
                    FillWithVariables(variablesBeforeSetters);
                }
                int previousTabCount = context.TabCount;
                context.TabCount = tabCount;
                if (instance != null)
                {
                    FillWithFormsPropertyAssignments(context, stringBuilder, instance, stateSave, appliesState: true);
                }
                FillWithVariables(variablesForThisInstance);

                void FillWithVariables(List<VariableSave> variables)
                {
                    ProcessVariableGroups(variables, stateSave, visualApi, stringBuilder, context);

                    // Now that they've been processed, we can process the remainder regularly
                    foreach (VariableSave variable in variables)
                    {
                        string? codeLine = GetCodeLine(variable, context.Element, visualApi, stateSave, context);
                        stringBuilder.AppendLine(ToTabs(tabCount) + codeLine);
                    }
                }

                // The runtime applies a Forms property authored in a state to the control (ApplyState hands a
                // name the visual lacks to the Forms control), so it follows the instance's visual variables
                // the way the default state's does.
                FillWithFormsPropertyAssignments(context, stringBuilder, instance, stateSave, appliesState: instance == null ? null : false);
                context.TabCount = previousTabCount;
            }

        }
    }


    #endregion

    #region Variable Assignments

    private void FillWithVariableAssignments(VisualApi visualApi, StringBuilder stringBuilder, CodeGenerationContext context)
    {
        // Like the runtime's StateApplyOrder: the category states the default picks come first, so a plain value
        // in the same default overrides what they set.
        List<VariableSave> variables = GetRootVariablesToAssign(context);
        List<VariableSave> ordered = variables.Where(item => IsRootCategoryState(item, context.Element))
            .Concat(variables.Where(item => !IsRootCategoryState(item, context.Element)))
            .ToList();
        FillWithRootVariableAssignments(ordered, visualApi, stringBuilder, context);
    }

    // A variable without an instance prefix that picks one of the element's own or inherited category states.
    private static bool IsRootCategoryState(VariableSave variable, ElementSave element) =>
        string.IsNullOrEmpty(variable.SourceObject) &&
        variable.IsState(element, out _, out StateSaveCategory? category) && category != null;

    // A root variable the element declares rather than its standard: a pick of one of its category states, or an
    // exposed or custom variable of it or a base component. In Gum Forms these live on the generated class.
    private static bool IsRootVariableDeclaredByElement(VariableSave variable, ElementSave element, OutputLibrary library) =>
        string.IsNullOrEmpty(variable.SourceObject) &&
        (IsRootCategoryState(variable, element) || IsDeclaredByComponent(element, variable.Name, library));

    // True when the element or a base component declares a custom variable under this name, or exposes one that
    // still resolves (a leftover exposure, whose source no longer has the variable, generates no property).
    private static bool IsDeclaredByComponent(ElementSave? element, string name, OutputLibrary library)
    {
        if (element == null)
        {
            return false;
        }
        List<ElementSave> components = new[] { element }.Concat(ObjectFinder.Self.GetBaseElements(element))
            .Where(item => item is not StandardElementSave)
            .ToList();
        if (components.Any(item => item.DefaultState?.Variables.Any(variable => variable.IsCustomVariable && variable.Name == name) == true))
        {
            return true;
        }
        return components.Any(item => HasExposureNamed(item, name)) &&
            GetIfExposedVariableResolves(new RecursiveVariableFinder(element.DefaultState!), element, name, library);
    }

    /// <summary>
    /// True when the element's root values are assigned in ApplyDefaultVariables, after its instances exist,
    /// instead of in the constructor before them. A category state the default picks can set instance values, so
    /// an element whose default picks one assigns there; so does a derived Gum Forms class, which assigns its own
    /// values in its override.
    /// </summary>
    private bool AreRootVariablesAssignedInApplyDefaultVariables(CodeGenerationContext context) =>
        context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode &&
        ((IsGumFormsFullyInCode(context) && DoesElementInheritFromCodeGeneratedElement(context.Element, context.CodeOutputProjectSettings)) ||
            GetRootVariablesToAssign(context).Any(item => IsRootCategoryState(item, context.Element)));

    private List<VariableSave> GetRootVariablesToAssign(CodeGenerationContext context)
    {
        var element = context.Element;

        #region Get variables to consider
        var defaultState = element.DefaultState!;

        var baseElement = ObjectFinder.Self.GetElementSave(element.BaseType);
        RecursiveVariableFinder? recursiveVariableFinder = null;

        // This is null if it's a screen, or there's some bad reference
        if (baseElement != null)
        {
            recursiveVariableFinder = new RecursiveVariableFinder(baseElement.DefaultState!);
        }

        var variablesToConsider = defaultState.Variables
            .Where(item =>
            {
                // Same rule as the runtime's ApplyState: a nullable null is assigned, every other null is not.
                var shouldInclude =
                    item.IsAppliedWhenStateApplies(defaultState) &&
                    string.IsNullOrEmpty(item.SourceObject);

                // A category state can pick one of the element's own categories, which its base lacks, so only the
                // other variables are checked against the base.
                if (shouldInclude && !IsRootCategoryState(item, element))
                {
                    if (recursiveVariableFinder != null)
                    {
                        // We want to make sure that the variable is defined in the base object. If it isn't, then
                        // it could be a leftover variable caused by having this object be of one type, using a variable
                        // specific to that type, then changing it to another type. The tool removes these variables when the
                        // type changes, but a project saved by an earlier Gum still holds them, so we have to watch for these
                        // orphan variables when generating.
                        shouldInclude = GetIfExposedVariableResolves(
                            recursiveVariableFinder, baseElement!, item.Name, context.CodeOutputProjectSettings.OutputLibrary);
                    }
                    else if (item.Name.EndsWith("State"))
                    {
                        // It names a category the element lacks.
                        shouldInclude = false;
                    }

                }
                if (shouldInclude)
                {
                    var rootName = item.GetRootName();

                    // these are excluded from codegen for now:
                    if (rootName == "ContainedType")
                    {
                        shouldInclude = false;
                    }

                    if (!GetIfVariableSupportedBySyntaxVersion(item, context))
                    {
                        shouldInclude = false;
                    }

                    if (GetIfFormsPropertyIsAssignedOnControl(element, rootName, context.CodeOutputProjectSettings.OutputLibrary) ||
                        FindExposedFormsProperty(element, rootName, context.CodeOutputProjectSettings.OutputLibrary) != null)
                    {
                        shouldInclude = false;
                    }

                    if (GetIfHiddenByEngineProfile(element, null, item))
                    {
                        shouldInclude = false;
                    }
                }

                return shouldInclude;
            })
            .ToList();

        #endregion

        return variablesToConsider;
    }

    // Assignments of variables on the element's root (names without an instance prefix).
    private void FillWithRootVariableAssignments(List<VariableSave> variables, VisualApi visualApi, StringBuilder stringBuilder, CodeGenerationContext context)
    {
        var element = context.Element;
        var defaultState = element.DefaultState!;
        var tabs = new String(' ', 4 * context.TabCount);

        ProcessVariableGroups(variables, defaultState, visualApi, stringBuilder, context);

        foreach (var variable in variables)
        {
            var codeLine = GetCodeLine(variable, element, visualApi, defaultState, context);
            stringBuilder.AppendLine(tabs + codeLine);
        }

    }

    /// <summary>
    /// Removes and returns the ones of <paramref name="variables"/> that the runtime's StateApplyOrder applies up to the last
    /// Forms property whose setter applies a category state (Orientation). What is left is assigned after that property, so
    /// it shows over the state. Empty when <paramref name="state"/> sets no such property.
    /// </summary>
    private static List<VariableSave> TakeVariablesBeforeSetters(List<VariableSave> variables, StateSave state, ElementSave element)
    {
        StateApplyOrder order = StateApplyOrder.Rent();
        try
        {
            order.Fill(state, element);
            List<VariableSave> before = order.Ordered.Take(order.SetterEnd).Where(variables.Contains).ToList();
            variables.RemoveAll(before.Contains);
            return before;
        }
        finally
        {
            StateApplyOrder.Return(order);
        }
    }

    private void FillWithNonParentVariableAssignments(CodeGenerationContext context)
    {
        if(context.Instance == null)
        {
            throw new InvalidOperationException("context.Instance should not be null");
        }

        #region Get variables to consider

        var variablesToAssignValues = GetVariablesForValueAssignmentCode(
                context.Instance, context.Element, context.CodeOutputProjectSettings.OutputLibrary)
            .Where(item => item.GetRootName() != "Parent")
            .Where(item => GetIfVariableSupportedBySyntaxVersion(item, context))
            .ToList();

        #endregion

        StateSave defaultState = context.Element.DefaultState!;
        List<VariableSave> variablesBeforeSetters = TakeVariablesBeforeSetters(variablesToAssignValues, defaultState, context.Element);
        if (variablesBeforeSetters.Count > 0)
        {
            FillWithVariableAssignments(context, context.StringBuilder, variablesBeforeSetters);
        }
        FillWithFormsPropertyAssignments(context, context.StringBuilder, context.Instance, defaultState, appliesState: true);

        FillWithVariableAssignments(context, context.StringBuilder, variablesToAssignValues);

        FillWithFormsPropertyAssignments(context, context.StringBuilder, context.Instance, defaultState, appliesState: false);

        var variableListsToAssign = context.Element.DefaultState!.VariableLists.Where(item => item.SourceObject == context.Instance.Name)
            .ToArray();

        FillWithVariableListAssignments(context, context.StringBuilder, variableListsToAssign);
    }

    private void FillWithVariableListAssignments(CodeGenerationContext context, StringBuilder stringBuilder, VariableListSave[] variableListsToAssign)
    {
        VisualApi visualApi = GetVisualApiForInstance(context.Instance!, context.Element);

        foreach (var variableList in variableListsToAssign)
        {
            AddCodeLine(variableList, context, visualApi);
        }
    }

    /// <summary>
    /// Returns a no-tabbed line of code for the argument variable
    /// </summary>
    private string GetCodeLine(VariableSave variable, ElementSave container, VisualApi visualApi, StateSave state, CodeGenerationContext context)
    {
        string? unsupportedValueComment = GetUnsupportedValueComment(variable, context);
        if (unsupportedValueComment != null)
        {
            return unsupportedValueComment;
        }

        if (visualApi == VisualApi.Gum)
        {
            var fullLineReplacement = TryGetFullGumLineReplacement(variable, context);

            if (fullLineReplacement != null)
            {
                return fullLineReplacement;
            }
            else
            {
                var variableName = GetGumVariableName(variable, context);

                bool forceSetDirectlyOnInstance = GetIfShouldSetDirectlyOnInstance(variable, container, context);

                var leftSideCast = GetVisualCast(variable, container, context);

                if (context.Instance == null && context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms &&
                    IsRootVariableDeclaredByElement(variable, container, context.CodeOutputProjectSettings.OutputLibrary))
                {
                    // The property is on the generated Forms class, not its Visual.
                    return $"this.{variableName} = {VariableValueToGumCodeValue(variable, context)};";
                }
                else if (forceSetDirectlyOnInstance)
                {
                    return $"this.{_codeGenerationNameVerifier.ToCSharpMemberName(context.Instance!.Name)}.{variableName} = {VariableValueToGumCodeValue(variable, context)};";
                }
                else if (context.IsVisualOfNonInteractiveStandard && !IsSettableInteractiveGueMember(variableName))
                {
                    // An InteractiveGue holding a Sprite or shape renderable has no typed member for the standard's
                    // values, so they go by name as a by-name build sets them (#8707).
                    return $"{context.CodePrefixNoTabs}.SetProperty(\"{variable.GetRootName()}\", {VariableValueToGumCodeValue(variable, context)});";
                }
                else
                {
                    if(leftSideCast != null && !context.PrefixCastsVisual)
                    {
                        return $"(({leftSideCast}){context.CodePrefixNoTabs}).{variableName} = {VariableValueToGumCodeValue(variable, context)};";

                    }
                    else
                    {
                        return $"{context.CodePrefixNoTabs}.{variableName} = {VariableValueToGumCodeValue(variable, context)};";
                    }
                }
            }

        }
        else // xamarin forms
        {
            string? fullLineReplacement = null;
            if (context.Instance != null)
            {
                fullLineReplacement = TryGetFullXamarinFormsLineReplacement(context.Instance, container, variable, state, context);
            }
            if (fullLineReplacement != null)
            {
                return fullLineReplacement;
            }
            else
            {
                return $"{context.CodePrefixNoTabs}.{GetXamarinFormsVariableName(variable)} = {VariableValueToXamarinFormsCodeValue(variable, container, context)};";
            }

        }
    }

    private static bool IsSettableInteractiveGueMember(string name) =>
        typeof(global::Gum.Wireframe.InteractiveGue).GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)?.CanWrite == true;

    private static readonly HashSet<string> ContainerRuntimeOnlyMembers = new HashSet<string> { "Alpha", "Blend", "ClipMode", "IsRenderTarget" };

    private string? GetVisualCast(VariableSave variable, ElementSave container, CodeGenerationContext context)
    {
        var variableName = GetGumVariableName(variable, context);
        string? toReturn = null;

        // A Forms Visual typed InteractiveGue that is a ContainerRuntime lacks these setters (#8705).
        if (context.VisualRuntimeTypeName == context.ContainerRuntimeTypeName &&
            ContainerRuntimeOnlyMembers.Contains(variableName))
        {
            return context.ContainerRuntimeTypeName;
        }

        switch (variableName)
        {
            case "HorizontalAlignment":
            case "MaxLettersToShow":
            case "MaxNumberOfLines":
            case "TextOverflowHorizontalMode":
            case "VerticalAlignment":
                toReturn = "TextRuntime";
                break;
        }

        return toReturn;
    }

    private bool GetIfShouldSetDirectlyOnInstance(VariableSave variable, ElementSave container, CodeGenerationContext context)
    {
        var variableName = GetGumVariableName(variable, context);

        var forceSetDirectlyOnInstance = false;

        ElementSave? instanceElement = null;

        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms && context.Instance != null)
        {
            // An exposed or custom variable of the instance's type, or of a base of it, lives on the generated class,
            // not on its Visual.
            instanceElement = ObjectFinder.Self.GetElementSave(context.Instance);
            forceSetDirectlyOnInstance = IsDeclaredByComponent(instanceElement, variableName, context.CodeOutputProjectSettings.OutputLibrary);
        }
        if (!forceSetDirectlyOnInstance && variable.IsState(container) && context.Instance != null && context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
        {
            // If it's a state set on an instance, set it directly on the instance and not on 
            forceSetDirectlyOnInstance = true;
        }

        if (!forceSetDirectlyOnInstance && context.Instance != null && context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
        {
            // this could be a variable like assigning "Text" on a label. Since this label inherits directly from the standard Text type, then the
            // value Text exists right on it. This is a little dangerous because it means users could assign variables that don't exist on Label. To
            // fix that, we would either have to add those variables to the generated Label type in code gen, or we suppress these variables from being
            // assigned in Gum.
            // This is a tricky situation, but either way we should support setting Text:
            instanceElement = instanceElement ?? ObjectFinder.Self.GetElementSave(context.Instance);

            string? formsType = null;

            if(instanceElement != null)
            {
                GetFormsTypeFromBehaviors(instanceElement, context.BehaviorsDisabled, out formsType, out _);
            }

            // special case for now, need to handle this in a more generalized manner:
            if (formsType == BehaviorGumFormsTypes["LabelBehavior"])
            {
                switch (variableName)
                {
                    case "Text":
                        forceSetDirectlyOnInstance = true;
                        break;
                }
            }
        }

        return forceSetDirectlyOnInstance;
    }

    private string? VariableValueToXamarinFormsCodeValue(VariableSave variable, ElementSave container, CodeGenerationContext context)
    {
        var value = variable.Value;
        var rootName = variable.GetRootName();
        var isState = variable.IsState(container, out ElementSave? categoryContainer, out StateSaveCategory? category);
        return VariableValueToXamarinFormsCodeValue(value, rootName, isState, categoryContainer, category, context);
    }

    private string? VariableValueToXamarinFormsCodeValue(VariableListSave variable, ElementSave container, CodeGenerationContext context)
    {
        var value = variable.ValueAsIList;
        var rootName = variable.GetRootName();
        var isState = false;
        return VariableValueToXamarinFormsCodeValue(value, rootName, isState, null, null, context);
    }
    
    private void AddCodeLine(VariableListSave variable, CodeGenerationContext context, VisualApi visualApi)
    {
        // for now we actually don't do anything with this - I used to think we would, but the variable lists are part of the Gum save objects, not rutnime.

        // actually polygon points are so we need those:
        var instance = context.Instance;
        if (variable.GetRootName() == "Points")
        {
            bool isPolygon = false;
            if (instance != null)
            {
                var instanceType = ObjectFinder.Self.GetElementSave(instance);
                isPolygon = (instanceType is StandardElementSave && instanceType.Name == "Polygon") ||
                    (instanceType != null && ObjectFinder.Self.GetBaseElements(instanceType).Any(item => item is StandardElementSave && item.Name == "Polygon"));

                if (isPolygon)
                {
                    context.StringBuilder.AppendLine(context.Tabs + $"this.{_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)}.SetPoints(new global::System.Numerics.Vector2[]{{");
                    context.TabCount++;
                    foreach (System.Numerics.Vector2 point in variable.ValueAsIList)
                    {
                        context.StringBuilder.AppendLine(context.Tabs + $"new global::System.Numerics.Vector2(" +
                            $"{FloatToCode(point.X)}, {FloatToCode(point.Y)}),");
                    }
                    context.TabCount--;
                    context.StringBuilder.AppendLine(context.Tabs + "});");

                }
            }
        }
    }

    private string? VariableValueToGumCodeValue(VariableSave variable, CodeGenerationContext context, object? forcedValue = null)
    {
        var value = forcedValue ?? variable.Value;
        if (value == null && variable.IsAppliedNull())
        {
            return "null";
        }
        var rootName = variable.GetRootName();
        var isState = variable.IsState(context.Element, out ElementSave? categoryContainer, out StateSaveCategory? category);

        return VariableValueToGumCode(value, rootName, isState, categoryContainer, category, context.CodeOutputProjectSettings);
    }

    private string? VariableValueToGumCodeValue(VariableListSave variable, ElementSave container, CodeOutputProjectSettings codeOutputProjectSettings, object? forcedValue = null)
    {
        var value = forcedValue ?? variable.ValueAsIList;
        var rootName = variable.GetRootName();
        var isState = false;

        return VariableValueToGumCode(value, rootName, isState, null, null, codeOutputProjectSettings);
    }

    private string? VariableValueToGumCode(object? value, string rootName, bool isState, ElementSave? categoryContainer, StateSaveCategory? category, CodeOutputProjectSettings settings)
    {
        if (value is float asFloat)
        {
            return FloatToCode(asFloat);
        }
        else if (value is string asString)
        {
            if (rootName == "Parent")
            {
                return asString;
            }
            else if (isState)
            {
                if (categoryContainer != null && category != null)
                {
                    if (categoryContainer is StandardElementSave)
                    {
                        // If it's a standard element save, this won't have the category generated as an enum, so we have to rely
                        // on the state itself having been set on the element...
                        return $"ObjectFinder.Self.GetStandardElement(\"{categoryContainer.Name}\").GetStateSaveRecursively(\"{asString}\")";
                    }
                    else
                    {
                        string containerClassName = "VariableState";
                        if (categoryContainer != null)
                        {
                            var context = new CodeGenerationContext(_codeGenerationNameVerifier, categoryContainer) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
                            context.CodeOutputProjectSettings = settings;
                            context.ElementSettings = GetSavedElementSettings(categoryContainer);

                            // We're going to make it easier for the user by getting the fully-qualified type name for their component:
                            //containerClassName = GetClassNameForType(categoryContainer.Name, VisualApi.Gum, context);
                            containerClassName = GetClassNameForType(categoryContainer, VisualApi.Gum, context, isFullyQualified:true) ?? "UnknownType";
                        }
                        return $"{containerClassName}.{category.Name}.{asString}";
                    }
                }
                else
                {
                    return null;
                }
            }
            else
            {
                return ToStringLiteral(asString);
            }
        }
        else if (value is bool asBool)
        {
            return asBool.ToString().ToLowerInvariant();
        }
        else if (value?.GetType().IsEnum == true)
        {
            var type = value.GetType();
            if (type == typeof(PositionUnitType))
            {
                var converted = UnitConverter.ConvertToGeneralUnit(value);
                return $"global::Gum.Converters.GeneralUnitType.{converted}";
            }
            else if (type == typeof(DimensionUnitType))
            {
                var valueAsString = value;
                // handle the deprecated type:
#pragma warning disable CS0618 // Type or member is obsolete
                if (value is DimensionUnitType dimensionUnitType)
                {
                    if (dimensionUnitType == DimensionUnitType.RelativeToParent)
                    {
                        valueAsString = nameof(DimensionUnitType.RelativeToParent);
                    }
                    else if (dimensionUnitType == DimensionUnitType.PercentageOfParent)
                    {
                        valueAsString = nameof(DimensionUnitType.PercentageOfParent);
                    }
                }
#pragma warning restore CS0618 // Type or member is obsolete
                return $"global::{value.GetType().FullName}.{valueAsString}";
            }
            else
            {
                return $"global::{value.GetType().FullName}.{value}";
            }
        }
        else
        {
            // Invariant: some cultures write a negative sign as U+2212, which is not valid C#.
            return ToInvariantString(value);
        }
    }

    /// <summary>
    /// A float literal; NaN and the infinities have no literal (NaNf does not compile), so they use the float constants.
    /// </summary>
    private static string FloatToCode(float value) =>
        float.IsFinite(value)
            ? value.ToString(CultureInfo.InvariantCulture) + "f"
            : "float." + (float.IsNaN(value) ? "NaN" : value > 0 ? "PositiveInfinity" : "NegativeInfinity");

    private static string? ToInvariantString(object? value) =>
        value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);

    private string? VariableValueToXamarinFormsCodeValue(object? value, string rootName, bool isState, ElementSave? categoryContainer, StateSaveCategory? category, CodeGenerationContext context)
    {
        if (value is float asFloat)
        {
            // X and Y go to PixelX and PixelY
            if (rootName == "X" || rootName == "Y")
            {
                return FloatToCode(asFloat);
            }
            else if (rootName == "CornerRadius")
            {
                if (AdjustPixelValuesForDensity)
                {
                    return $"(int)({asFloat.ToString(CultureInfo.InvariantCulture)} / Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density)";
                }
                else
                {
                    return $"(int){asFloat.ToString(CultureInfo.InvariantCulture)}";
                }
            }
            else
            {
                if (AdjustPixelValuesForDensity)
                {
                    return $"{asFloat.ToString(CultureInfo.InvariantCulture)} / Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density";
                }
                else
                {
                    return asFloat.ToString(CultureInfo.InvariantCulture);
                }
            }
        }
        else if (value is int asInt)
        {
            if (rootName == "FontSize")
            {
                if (AdjustPixelValuesForDensity)
                {
                    return $"(int)({asInt.ToString(CultureInfo.InvariantCulture)} / Xamarin.Essentials.DeviceDisplay.MainDisplayInfo.Density)";
                }
                else
                {
                    return asInt.ToString(CultureInfo.InvariantCulture);
                }
            }
        }
        else if (value is string asString)
        {
            if (rootName == "Parent")
            {
                return value.ToString();
            }
            else if (rootName == "Font")
            {
                return $"CustomFont.{value.ToString()?.Replace(" ", "_")}";
            }
            else if (isState)
            {

                var containerClassName = categoryContainer == null 
                    ? string.Empty
                    : GetClassNameForType(categoryContainer, VisualApi.XamarinForms, context);

                if (category == null)
                {
                    return $"{containerClassName}.VariableState.{value}";

                }
                else
                {
                    return $"{containerClassName}.{category.Name}.{value}";
                }
            }
            else
            {
                return "\"" + asString.Replace("\n", "\\n").Replace("\r", "\\r").Replace("\"", "\\\"") + "\"";
            }
        }
        else if (value is bool asBool)
        {
            return asBool.ToString().ToLowerInvariant();
        }
        else if (value?.GetType().IsEnum == true)
        {
            var textAlignmentPrefix = "Xamarin.Forms";

            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
            {
                textAlignmentPrefix = "Microsoft.Maui";
            }

            var type = value.GetType();
            if (type == typeof(PositionUnitType))
            {
                var converted = UnitConverter.ConvertToGeneralUnit(value);
                return $"global::Gum.Converters.GeneralUnitType.{converted}";
            }
            else if (type == typeof(HorizontalAlignment))
            {
                switch ((HorizontalAlignment)value)
                {
                    case HorizontalAlignment.Left:
                        return $"{textAlignmentPrefix}.TextAlignment.Start";
                    case HorizontalAlignment.Center:
                        return $"{textAlignmentPrefix}.TextAlignment.Center";
                    case HorizontalAlignment.Right:
                        return $"{textAlignmentPrefix}.TextAlignment.End";
                    default:
                        return "";
                }
            }
            else if (type == typeof(VerticalAlignment))
            {
                switch ((VerticalAlignment)value)
                {
                    case VerticalAlignment.Top:
                        return $"{textAlignmentPrefix}.TextAlignment.Start";
                    case VerticalAlignment.Center:
                        return $"{textAlignmentPrefix}.TextAlignment.Center";
                    case VerticalAlignment.Bottom:
                        return $"{textAlignmentPrefix}.TextAlignment.End";
                    default:
                        return "";
                }
            }
            else
            {
                return value.GetType().Name + "." + value.ToString();
            }
        }

        return ToInvariantString(value);
    }
    
    private string? TryGetFullXamarinFormsLineReplacement(InstanceSave instance, ElementSave container, VariableSave variable, StateSave state, CodeGenerationContext context)
    {
        var rootVariableName = variable.GetRootName();

        #region Handle all variables that have no direct translation in Xamarin forms

        if (
            rootVariableName == "ClipsChildren" ||
            rootVariableName == "ClipMode" ||
            rootVariableName == "ExposeChildrenEvents" ||
            rootVariableName == "RaiseChildrenEventsOutsideOfBounds" ||
            rootVariableName == "FlipHorizontal" ||
            rootVariableName == "HasEvents" ||

            rootVariableName == "IsXamarinFormsControl" ||
            rootVariableName == "IsOverrideInCodeGen" ||
            rootVariableName == "Name" ||
            rootVariableName == "ReversesChildren" ||
            rootVariableName == "WrapsChildren" ||
            rootVariableName == "XOrigin" ||
            rootVariableName == "YOrigin"
            )
        {
            return " "; // Don't do anything with these variables::
        }

        #endregion

        #region Parent

        else if (rootVariableName == "Parent")
        {
            var parentName = variable.Value as string;

            var hasContent = false;


            InstanceSave? parentInstance = null;
            if(parentName != null)
            {
                parentInstance = container.GetInstance(parentName);
            }
            if (parentName?.Contains(".") == true)
            {
                var parentNameBeforeDot = parentName.Substring(0, parentName.IndexOf("."));
                parentInstance = container.GetInstance(parentNameBeforeDot);
            }

            if (parentInstance != null)
            {
                // traverse the inheritance chain - we don't want to go to the very base because 
                // Glue has base types like Container for all components, and that's not what we want.
                // Actually we should go one above the inheritance:

                var instanceElement = ObjectFinder.Self.GetElementSave(parentInstance);

                if (instanceElement != null)
                {
                    var baseElements = ObjectFinder.Self.GetBaseElements(instanceElement);
                    string? componentType = null;
                    if (baseElements.Count > 1)
                    {
                        // don't do the "Last" because that will be container, so take all but the last:
                        var baseBeforeContainer = baseElements.Take(baseElements.Count - 1).LastOrDefault();
                        componentType = baseBeforeContainer?.Name;
                    }
                    else if (baseElements.Count == 1)
                    {
                        // this inherits from Container, so just use it's own base type:
                        componentType = instanceElement.Name;
                    }
                    else
                    {
                        // All XamForms objects are components, so all must inherit from something. This should never happen...
                    }


                    hasContent = DoesTypeHaveContent(componentType);
                }

                // Certain types of views don't support Children.Add - they only have
                // a single content. In the future we may want to formalize the way we
                // handle standard XamarinForms controls, but for now we'll hardcode some
                // checks:

                var contextInstance = context.Instance;

                if (contextInstance != null)
                {
                    var standardizedParentName = _codeGenerationNameVerifier.ToCSharpMemberName(parentName!);
                    if (IsTabControl(parentInstance))
                    {
                        var stringBuilder = new StringBuilder();
                        var tabs = "";
                        stringBuilder.AppendLine($"{tabs}{{");
                        tabs += new String(' ', 4);

                        var tabViewType = "Xamarin.CommunityToolkit.UI.Views.TabViewItem";
                        var textProperty = "Text";
                        var tabItemsProperty = "TabItems";

                        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
                        {
                            // There's no community toolkit tabview, so we'll assume it is using a TabViewItem, maybe from DevExpress:
                            tabViewType = "TabViewItem";
                            textProperty = "HeaderText";
                            tabItemsProperty = "Items";
                        }



                        stringBuilder.AppendLine($"{tabs}var tabItem = new {tabViewType}();");
                        stringBuilder.AppendLine($"{tabs}tabItem.{textProperty} = \"Tab Text\";");
                        stringBuilder.AppendLine($"{tabs}tabItem.Content = {_codeGenerationNameVerifier.ToCSharpMemberName(contextInstance.Name)};");
                        stringBuilder.AppendLine($"{tabs}{_codeGenerationNameVerifier.ToCSharpMemberName(parentInstance.Name)}.{tabItemsProperty}.Add(tabItem);");
                        tabs = tabs.Substring(4);
                        stringBuilder.AppendLine($"{tabs}}}");
                        return stringBuilder.ToString();
                    }
                    else if (hasContent)
                    {
                        return $"{standardizedParentName}.Content = {_codeGenerationNameVerifier.ToCSharpMemberName(contextInstance.Name)};";
                    }
                    else
                    {
                        return $"{standardizedParentName}.Children.Add({_codeGenerationNameVerifier.ToCSharpMemberName(contextInstance.Name)});";
                    }
                }

            }
            // parent instance is null, so attach to "this" top level object
            else
            {
                // Couldn't find anything, so don't return anything

            }

        }

        #endregion

        #region Font

        else if (rootVariableName == "Font")
        {
            return $"{context.CodePrefixNoTabs}.SetFont(CustomFont.{variable.Value?.ToString()?.Replace(" ", "_")});";
        }

        #endregion

        #region ChildrenLayout

        else if (rootVariableName == "ChildrenLayout" && variable.Value is ChildrenLayout valueAsChildrenLayout)
        {
            var isInstanceStackLayout = instance != null && IsOfXamarinFormsType(instance, "StackLayout");

            if (isInstanceStackLayout)
            {
                if (valueAsChildrenLayout == ChildrenLayout.LeftToRightStack)
                {
                    return $"{context.CodePrefix}.Orientation = StackOrientation.Horizontal;";
                }
                else
                {
                    return $"{context.CodePrefix}.Orientation = StackOrientation.Vertical;";
                }
            }
            else if (instance == null && IsOfXamarinFormsType(container, "StackLayout"))
            {
                if (valueAsChildrenLayout == ChildrenLayout.LeftToRightStack)
                {
                    return $"{context.CodePrefix}.Orientation = StackOrientation.Horizontal;";
                }
                else
                {
                    return $"{context.CodePrefix}.Orientation = StackOrientation.Vertical;";
                }
            }
            else if (valueAsChildrenLayout != ChildrenLayout.Regular)
            {
                var message = $"Error: The object {instance?.Name ?? container.Name} cannot have a layout of {valueAsChildrenLayout}.";

                if (instance != null && instance.BaseType?.EndsWith("/SkiaGumCanvasView") == true)
                {
                    message += $"\nTo stack objects in a Skia canvas, add a Container which has its ChildrenLayout set to {valueAsChildrenLayout}";
                }
                else
                {
                    message += $"\nIt should probably inherit from StackLayout to be a top-to-bottom stack";
                }

                return message;
            }
            else
            {
                // it's regular, so we just ignore it
                return string.Empty;
            }
        }

        #endregion

        else if (GetIsShouldBeLocalized(variable, context.Element.DefaultState!, _localizationService))
        {
            string assignment = GetLocalizedLine(variable, context);

            return assignment;
        }

        return null;
    }
    
    private void FillWithVariableAssignments(CodeGenerationContext context, StringBuilder stringBuilder, List<VariableSave> variablesToAssignValues)
    {
        var container = context.Element;
        var instance = context.Instance;
        if (instance == null)
        {
            throw new InvalidOperationException("Instance cannot be null");
        }
        var defaultState = context.Element.DefaultState!;
        VisualApi visualApi = GetVisualApiForInstance(instance, context.Element);

        // We used to do this, but now spacing is supported in FRB:
        //if (visualApi == VisualApi.XamarinForms && instance.BaseType?.EndsWith("/StackLayout") == true)
        //{
        //    stringBuilder.AppendLine($"{tabs}{instance.Name}.Spacing = 0;");
        //}

        // States come before anything, so run those first
        foreach (var variable in variablesToAssignValues.Where(item => item.IsState(container)))
        {
            var codeLine = GetCodeLine(variable, container, visualApi, defaultState, context);

            // the line of code could be " ", a string with a space. This happens
            // if we want to skip a variable so we dont return null or empty.
            // But we also don't want a ton of spaces generated.
            if (!string.IsNullOrWhiteSpace(codeLine))
            {
                stringBuilder.AppendLine(context.Tabs + codeLine);
            }
        }
        variablesToAssignValues.RemoveAll(item => item.IsState(container));

        // sometimes variables have to be processed in groups. For example, RGB values
        // have to be assigned all at once in a Color value in XamForms;
        // An exposed vector shader parameter is one assignment of its vector property.
        FillWithExposedShaderVectorAssignments(variablesToAssignValues, instance, context);

        ProcessVariableGroups(variablesToAssignValues, container.DefaultState!, visualApi, stringBuilder, context);

        foreach (var variable in variablesToAssignValues)
        {
            var innerVisualApi = GetVisualApiForVariable(variable, context) ?? visualApi;
            var codeLine = GetCodeLine(variable, container, innerVisualApi, defaultState, context);

            // the line of code could be " ", a string with a space. This happens
            // if we want to skip a variable so we dont return null or empty.
            // But we also don't want a ton of spaces generated.
            if (!string.IsNullOrWhiteSpace(codeLine))
            {
                stringBuilder.AppendLine(context.Tabs + codeLine);
            }
        }
    }

    private static VisualApi? GetVisualApiForVariable(VariableSave variable, CodeGenerationContext context)
    {
        if (context.Instance != null)
        {
            // If this element is ignored in codegen, then we don't go inside to find the variable:
            var isIgnoredInCodeGen = context.CodeOutputProjectSettings?.BaseTypesNotCodeGenerated?.Contains(context.Instance.BaseType) == true;

            if (!isIgnoredInCodeGen)
            {
                var instanceElement = ObjectFinder.Self.GetElementSave(context.Instance);


                var variableRoot = variable.GetRootName();

                var matchingExposed = instanceElement?.DefaultState!.Variables.FirstOrDefault(item => item.ExposedAsName == variableRoot);
                if (matchingExposed != null && matchingExposed.SourceObject != null)
                {
                    var instanceInInstanceElement = instanceElement!.GetInstance(matchingExposed.SourceObject);

                    if (instanceInInstanceElement != null)
                    {
                        return GetVisualApiForInstance(instanceInInstanceElement, instanceElement);
                    }
                }
            }
        }
        return null;
    }

    /// <summary>
    /// A screen only holds its children, so by default it must not claim the cursor over its empty area (#8682).
    /// Emitted in the constructor before the screen's own variables (assigned there or in ApplyDefaultVariables),
    /// so a HasEvents its file sets wins, as does CustomInitialize, which runs later (#8750).
    /// </summary>
    private static void GenerateScreenHasEventsDefault(CodeGenerationContext context)
    {
        if (context.Element is not ScreenSave ||
            context.CodeOutputProjectSettings.ObjectInstantiationType != ObjectInstantiationType.FullyInCode)
        {
            return;
        }
        if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
        {
            context.StringBuilder.AppendLine(context.Tabs + "this.Visual.HasEvents = false;");
        }
        else if (context.VisualApi == VisualApi.Gum)
        {
            // The base (DefaultScreenBase, a base screen or hand-written custom code) is only known to the
            // compiler, so the check is in the generated code: only an InteractiveGue can claim the cursor.
            context.StringBuilder.AppendLine(context.Tabs +
                "if ((object)this is global::Gum.Wireframe.InteractiveGue screenVisual) screenVisual.HasEvents = false;");
        }
    }

    private void GenerateApplyDefaultVariables(CodeGenerationContext context)
    {
        bool isChained = IsGumFormsFullyInCode(context);
        bool isDerived = DoesElementInheritFromCodeGeneratedElement(context.Element, context.CodeOutputProjectSettings);
        var line = !isChained
            ? "private void ApplyDefaultVariables()"
            : isDerived ? "protected override void ApplyDefaultVariables()" : "protected virtual void ApplyDefaultVariables()";
        context.StringBuilder.AppendLine(context.Tabs + line);
        context.StringBuilder.AppendLine(context.Tabs + "{");
        context.TabCount++;

        if (isChained && isDerived)
        {
            context.StringBuilder.AppendLine(context.Tabs + "base.ApplyDefaultVariables();");
        }
        if (AreRootVariablesAssignedInApplyDefaultVariables(context))
        {
            context.Instance = null;
            FillWithVariableAssignments(context.VisualApi, context.StringBuilder, context);
        }

        foreach (var variable in context.Element.DefaultState!.Variables)
        {
            if (variable.IsCustomVariable && !IsVariableSourceBlockedByEngineProfile(context.Element, variable))
            {
                if(string.IsNullOrEmpty( variable.SourceObject))
                {
                    context.StringBuilder.AppendLine($"{context.Tabs}this.{_codeGenerationNameVerifier.ToCSharpMemberName(variable.Name)} = {VariableValueToGumCodeValue(variable, context)};");
                }
                else
                {
                    // assign it:
                    using (GuardIfDebugOnly(context.StringBuilder, context.Element.GetInstance(variable.SourceObject)))
                    {
                        context.StringBuilder.AppendLine($"{context.CodePrefix}.{_codeGenerationNameVerifier.ToCSharpName(variable.Name)} = {VariableValueToGumCodeValue(variable, context)};");
                    }
                }

            }
        }

        if(context.Element is ScreenSave && context.CodeOutputProjectSettings.ObjectInstantiationType == ObjectInstantiationType.FullyInCode)
        {
            // October 5, 2025
            // Generate the screen
            // size:
            if(context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
            {
                // children attached to the screen should behave as if they are attached to the entire root, so make the screen fully
                context.StringBuilder.AppendLine(context.Tabs + "this.Visual.Width = 0f;");
                context.StringBuilder.AppendLine(context.Tabs + "this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
                context.StringBuilder.AppendLine(context.Tabs + "this.Visual.Height = 0f;");
                context.StringBuilder.AppendLine(context.Tabs + "this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
            }
            else if (context.VisualApi == VisualApi.Gum)
            {
                // Same as above, but for Screens whose generated class inherits GraphicalUiElement
                // directly instead of wrapping a Visual (plain MonoGame - which KNI/FNA projects
                // also select, Raylib, Skia). Without this, such a Screen kept
                // Gum.Wireframe.GraphicalUiElement's hardcoded 32x32 constructor default instead of
                // filling its parent.
                context.StringBuilder.AppendLine(context.Tabs + "this.Width = 0f;");
                context.StringBuilder.AppendLine(context.Tabs + "this.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
                context.StringBuilder.AppendLine(context.Tabs + "this.Height = 0f;");
                context.StringBuilder.AppendLine(context.Tabs + "this.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
            }
        }

        foreach (var instance in context.Element.Instances.Where(item => !IsInstanceBlockedByEngineProfile(item)))
        {
            context.Instance = instance;

            using (GuardIfDebugOnly(context.StringBuilder, instance))
            {
            FillWithNonParentVariableAssignments(context);

            TryGenerateApplyLocalizationForInstance(context, context.StringBuilder);
            }

            context.StringBuilder.AppendLine();
        }

        // After the instances, like the runtime applying the root control's properties last: a
        // ScrollViewer's setters reach scroll bars that only exist once the instances do.
        context.Instance = null;
        FillWithFormsPropertyAssignments(context, context.StringBuilder, instance: null, context.Element.DefaultState!);

        context.TabCount--;
        context.StringBuilder.AppendLine(context.Tabs + "}");
    }

    private static void ProcessVariableGroups(List<VariableSave> variablesToConsider, StateSave defaultState, VisualApi visualApi, StringBuilder stringBuilder, CodeGenerationContext context)
    {
        if (visualApi == VisualApi.XamarinForms)
        {
            string? baseType = null;
            if (context.Instance != null)
            {
                var standardElement = ObjectFinder.Self.GetRootStandardElementSave(context.Instance);
                baseType = standardElement?.Name;
            }
            else
            {
                baseType = context.Element.BaseType;
            }
            switch (baseType)
            {
                case "Text":
                    ProcessColorForLabel(variablesToConsider, defaultState, stringBuilder, context);
                    ProcessXamarinFormsPositionAndSize(variablesToConsider, defaultState, context.Instance, context.Element, stringBuilder, context);
                    ProcessXamarinFormsLabelBold(variablesToConsider, defaultState, context.Element, stringBuilder, context);
                    break;
                default:
                    ProcessXamarinFormsPositionAndSize(variablesToConsider, defaultState, context.Instance, context.Element, stringBuilder, context);
                    break;
            }

            // January 31, 2022
            // Does it matter if
            // we do this on all objects?
            // Does it cause performance issues?
            // Update - not all controls support this, so we need to check:
            if (context.Instance != null)
            {
                var canClipToBounds =
                    IsOfXamarinFormsType(context.Instance, "StackLayout") ||
                    IsOfXamarinFormsType(context.Instance, "AbsoluteLayout") ||
                    IsOfXamarinFormsType(context.Instance, "Frame");
                ;

                if (canClipToBounds &&
                    IsOfXamarinFormsType(context.Instance, "TabView"))
                {
                    canClipToBounds = false;
                }

                if (canClipToBounds)
                {
                    var rfv = new RecursiveVariableFinder(defaultState);

                    var clips = rfv.GetValue<bool>(context.GumVariablePrefix + "ClipsChildren");

                    stringBuilder.AppendLine($"{context.CodePrefix}.IsClippedToBounds = {clips.ToString().ToLowerInvariant()};");
                }
            }
        }
    }

    private static void ProcessColorForLabel(List<VariableSave> variablesToConsider, StateSave defaultState, StringBuilder stringBuilder, CodeGenerationContext context)
    {
        var rfv = new RecursiveVariableFinder(defaultState);

        var gumPrefix = context.GumVariablePrefix;

        var red = rfv.GetValue<int>(gumPrefix + "Red");
        var green = rfv.GetValue<int>(gumPrefix + "Green");
        var blue = rfv.GetValue<int>(gumPrefix + "Blue");
        var alpha = rfv.GetValue<int>(gumPrefix + "Alpha");

        var isExplicitlySet = variablesToConsider.Any(item =>
            item.Name == gumPrefix + "Red" ||
            item.Name == gumPrefix + "Green" ||
            item.Name == gumPrefix + "Blue" ||
            item.Name == gumPrefix + "Alpha");

        if (isExplicitlySet)
        {
            variablesToConsider.RemoveAll(item => item.Name == gumPrefix + "Red");
            variablesToConsider.RemoveAll(item => item.Name == gumPrefix + "Green");
            variablesToConsider.RemoveAll(item => item.Name == gumPrefix + "Blue");
            variablesToConsider.RemoveAll(item => item.Name == gumPrefix + "Alpha");

            stringBuilder.AppendLine($"{context.CodePrefix}.TextColor = Color.FromRgba({red}, {green}, {blue}, {alpha});");
        }
    }


    #endregion

    private static bool GetIfStateSetsAnyPositionValues(StateSave state, string prefix, List<VariableSave> variablesToConsider)
    {
        return variablesToConsider.Any(item =>
                item.Name == prefix + "X" ||
                item.Name == prefix + "Y" ||
                item.Name == prefix + "Width" ||
                item.Name == prefix + "Height" ||

                item.Name == prefix + "XUnits" ||
                item.Name == prefix + "YUnits" ||
                item.Name == prefix + "WidthUnits" ||
                item.Name == prefix + "HeightUnits" ||
                item.Name == prefix + "XOrigin" ||
                item.Name == prefix + "YOrigin"

                );
    }


    public static bool DoesTypeHaveContent(string? type)
    {
        return type?.EndsWith("/ScrollView") == true ||
                type?.EndsWith("/StickyScrollView") == true ||
                type?.EndsWith("/RefreshView") == true ||
                type?.EndsWith("/View") == true ||
                type?.EndsWith("/Frame") == true;
    }

    private string? TryGetFullGumLineReplacement(VariableSave variable, CodeGenerationContext context)
    {
        InstanceSave? instance = context.Instance;
        var rootName = variable.GetRootName();

        // #2775 — variables with no target on the collapsed shape runtimes are skipped entirely.
        if (TryGetCollapsedShapeVariableContext(context, out bool collapsedShapeIsFilled) &&
            _collapsedShapeLogic.ShouldDropVariable(rootName.Replace(" ", ""), collapsedShapeIsFilled))
        {
            return " ";
        }

        #region Parent

        if (rootName == "Parent" && instance != null)
        {
            var ownerName = variable.Value as string;
            var owner = string.IsNullOrEmpty(ownerName)
                ? "this"
                : _codeGenerationNameVerifier.ToCSharpMemberName(ownerName);

            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms)
            {
                var child = _codeGenerationNameVerifier.ToCSharpMemberName(instance.Name);

                // Syntax version 3+ generated code imports Gum instead of MonoGameGum, so the
                // legacy MonoGameGum.GraphicalUiElementExtensionMethods.AddChild(GraphicalUiElement,
                // FrameworkElement) crutch is no longer in scope. When a GraphicalUiElement-typed
                // owner (standard element instance) parents a Forms-typed child (non-standard
                // instance), reach the child's underlying visual so the call resolves to the
                // GraphicalUiElement.AddChild(GraphicalUiElement) instance method.
                if (context.ResolvedSyntaxVersion >= 3 && !string.IsNullOrEmpty(ownerName))
                {
                    var ownerInstance = context.Element.GetInstance(ownerName);
                    var ownerIsGraphicalUiElement = ownerInstance != null &&
                        ObjectFinder.Self.GetElementSave(ownerInstance) is StandardElementSave;
                    var childIsFormsObject =
                        ObjectFinder.Self.GetElementSave(instance) is not StandardElementSave;

                    if (ownerIsGraphicalUiElement && childIsFormsObject)
                    {
                        return $"{owner}.AddChild({child}.Visual);";
                    }
                }

                return $"{owner}.AddChild({child});";
            }
            else
            {
                return $"{owner}.Children.Add({_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)});";
            }
        }
        #endregion
        #region RenderTargetTextureSource

        // RenderTargetTextureSource stores the name of a sibling render-target Container instance.
        // Like Parent, it resolves to another instance, so it must be emitted as a direct object
        // reference to that instance's generated field rather than as a string literal.
        else if (rootName == "RenderTargetTextureSource")
        {
            var referencedInstanceName = variable.Value as string;

            if (string.IsNullOrEmpty(referencedInstanceName))
            {
                // No render-target source selected; emit nothing rather than a broken assignment.
                return " ";
            }

            var referencedInstance = context.Element.GetInstance(referencedInstanceName);

            if (referencedInstance == null)
            {
                // The stored name no longer resolves to a sibling instance (renamed/deleted); skip
                // rather than emit code that won't compile.
                return " ";
            }

            var referenceInCode = "this." + _codeGenerationNameVerifier.ToCSharpMemberName(referencedInstanceName);

            // RenderTargetTextureSource is an IRenderableIpso. For GumForms a non-standard
            // instance's field is the Forms wrapper, so reach its underlying visual.
            var referencedElement = ObjectFinder.Self.GetElementSave(referencedInstance);
            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.GumForms &&
                referencedElement is not StandardElementSave)
            {
                referenceInCode += ".Visual";
            }

            return $"{context.CodePrefixNoTabs}.{GetGumVariableName(variable, context)} = {referenceInCode};";
        }
        #endregion
        #region Shader parameter value

        // A saved shader parameter value (Holder.Outline_Thickness) is no property of the runtime, only a name
        // SetProperty routes to the container's shader parameters, the same call the loader makes. Exposed
        // parameters carry no value and never get here. An override of an exposed parameter carries the same
        // marker but is a typed property of the instance, which the regular assignment writes.
        else if (instance != null && IsShaderParameterVariable(variable) && !IsExposedOnInstance(instance, rootName))
        {
            string? valueInCode = VariableValueToGumCodeValue(variable, context);
            if (valueInCode == null)
            {
                return " ";
            }
            return $"{context.CodePrefixNoTabs}.SetProperty(\"{rootName}\", {valueInCode});";
        }
        #endregion
        #region SourceShaderFile

        // SourceShaderFile is a plain string file reference (e.g. a .fx path) on a render-target
        // Container; the runtime property is named identically, so the default path emits the
        // assignment with no remap. The only special case is an empty value: skip it rather than
        // emit a pointless this.X.SourceShaderFile = ""; line (mirrors RenderTargetTextureSource).
        else if (rootName == "SourceShaderFile")
        {
            if (string.IsNullOrEmpty(variable.Value as string))
            {
                return " ";
            }
            // Non-empty: fall through to the default string-assignment path.
        }
        #endregion
        #region ShaderParameters

        // ShaderParameters is the saved Name=value text for a render-target Container's shader. There
        // is no property of that name on the runtime; the text goes through SetProperty, which parses
        // it the same way the loader does, so default and state assignments both work.
        else if (rootName == "ShaderParameters")
        {
            string shaderParametersText = variable.Value as string ?? "";
            if (shaderParametersText.Length == 0)
            {
                return " ";
            }
            string verbatimText = ToStringLiteral(shaderParametersText);
            return $"{context.CodePrefixNoTabs}.SetProperty(\"ShaderParameters\", {verbatimText});";
        }
        #endregion
        // ignored variables:
        else if (rootName == "IsXamarinFormsControl" ||
            rootName == "IsOverrideInCodeGen")
        {
            return " ";
        }
        // HasEvents, ExposeChildrenEvents, RaiseChildrenEventsOutsideOfBounds: InteractiveGue properties (#8692, #8693).
        else if (StandardDefaultsSetByName.ContainsKey(rootName))
        {
            OutputLibrary library = context.CodeOutputProjectSettings.OutputLibrary;
            if (!UsesUnifiedGumRuntime(library) && library != OutputLibrary.GumForms)
            {
                return " ";
            }
            StandardElementSave? standard = instance != null
                ? ObjectFinder.Self.GetRootStandardElementSave(instance)
                : ObjectFinder.Self.GetRootStandardElementSave(context.Element);
            // Sprite (and Circle/Rectangle outside Skia) are not InteractiveGue, so set by name as a by-name build does.
            if (standard != null && !AlwaysInteractiveStandards.Contains(standard.Name))
            {
                return $"{context.CodePrefixNoTabs}.SetProperty(\"{rootName}\", {(true.Equals(variable.Value) ? "true" : "false")});";
            }
        }
        else if (variable.IsState(context.Element))
        {
            VariableSave? rootVariable = null;
            if (instance != null)
            {
                rootVariable = ObjectFinder.Self.GetRootVariable(variable.GetRootName(), instance, context.Element);
            }
            else
            {
                rootVariable = ObjectFinder.Self.GetRootVariable(variable.GetRootName(), context.Element);
            }
            
            var isVariableDefinedByStandardElement = false;
            if (rootVariable != null)
            {
                var element = ObjectFinder.Self.GetContainerOf(rootVariable);

                isVariableDefinedByStandardElement = element is StandardElementSave;
            }

            // If the element type is of type standard element, we can't assign states because there is no codegen for it that has
            // the state enums. Instead, we have to do it through the SetState method:

            //var isInstanceStandardElement = ObjectFinder.Self.GetElementSave(instance.BaseType) is StandardElementSave;

            if (isVariableDefinedByStandardElement)
            {
                return $"{context.CodePrefixNoTabs}.SetProperty(\"{variable.GetRootName()}\", \"{variable.Value}\");";
            }
        }
        else if (GetIsShouldBeLocalized(variable, context.Element.DefaultState!, _localizationService))
        {
            string assignment = GetLocalizedLine(variable, context);

            return assignment;
        }

        return null;
    }

    private static StandardElementSave? GetSourceFileOwner(CodeGenerationContext context) => context.Instance != null
        ? ObjectFinder.Self.GetRootStandardElementSave(context.Instance)
        : ObjectFinder.Self.GetRootStandardElementSave(context.Element);

    /// <summary>
    /// True for the runtimes whose file property is named SourceFile on every platform. The others name it SourceFileName.
    /// </summary>
    private static bool HasOnlySourceFile(CodeGenerationContext context) =>
        GetSourceFileOwner(context)?.Name is "Svg" or "LottieAnimation";

    private string GetGumVariableName(VariableSave variable, CodeGenerationContext context)
    {
#if DEBUG
        if (variable == null)
        {
            throw new ArgumentNullException(nameof(variable));
        }
        if (context.CodeOutputProjectSettings == null)
        {
            throw new ArgumentNullException(nameof(context) + "." + nameof(context.CodeOutputProjectSettings));
        }
#endif

        if (variable.IsState(context.Element))
        {
            return variable.GetRootName().Replace(" ", "");
        }
        else if (variable.GetRootName() == "SourceFile" && !HasOnlySourceFile(context))
        {
            OutputLibrary library = context.CodeOutputProjectSettings.OutputLibrary;
            if (UsesUnifiedGumRuntime(library) || library == OutputLibrary.GumForms)
            {
                return "SourceFileName";
            }

            // Skia's string SpriteRuntime.SourceFile is obsolete in favor of SourceFileName (#6510).
            if (library == OutputLibrary.Skia || library == OutputLibrary.Maui)
            {
                if (GetSourceFileOwner(context)?.Name == "Sprite")
                {
                    return "SourceFileName";
                }
            }
        }

        string rootName = variable.GetRootName().Replace(" ", "");

        return TranslateShapeVariableRootName(
            GetVariableOwnerStandardElement(context), rootName, context.Element, context.Instance, context);
    }

    /// <summary>
    /// Maps a legacy single-color shape variable to the runtime property that replaces it: the
    /// collapsed runtimes' fill/stroke channels (#2775), or the stroke channels for the plain
    /// Circle/Rectangle, whose single-color members are obsolete and route to the stroke (#6594).
    /// </summary>
    private string TranslateShapeVariableRootName(StandardElementSave? owner, string rootName,
        ElementSave container, InstanceSave? instance, CodeGenerationContext context)
    {
        if (owner != null &&
            _collapsedShapeLogic.ShouldCollapse(owner.Name, context.ResolvedSyntaxVersion, context.CodeOutputProjectSettings))
        {
            bool effectiveIsFilled = _collapsedShapeLogic.GetEffectiveIsFilled(container, instance, owner);
            return _collapsedShapeLogic.TranslateVariableRootName(rootName, effectiveIsFilled);
        }

        return _collapsedShapeLogic.TranslateOutlineShapeVariableRootName(owner?.Name, rootName, context.ResolvedSyntaxVersion);
    }

    /// <summary>
    /// The code name of the runtime property an exposed variable forwards to.
    /// </summary>
    private string GetExposedRootVariableCodeName(VariableSave rootVariable, InstanceSave? instance, CodeGenerationContext context) =>
        TranslateShapeVariableRootName(
            ObjectFinder.Self.GetContainerOf(rootVariable) as StandardElementSave,
            rootVariable.Name, context.Element, instance, context);

    /// <summary>
    /// The standard element whose runtime receives the variable being generated: the one the instance's, or the
    /// generated element's, BaseType chain ends at.
    /// </summary>
    private static StandardElementSave? GetVariableOwnerStandardElement(CodeGenerationContext context)
    {
        string? standardName = context.Instance != null
            ? GetRootStandardName(ObjectFinder.Self.GetElementSave(context.Instance))
            : GetRootStandardName(context.Element);
        return standardName == null ? null : ObjectFinder.Self.GetStandardElement(standardName);
    }

    /// <summary>
    /// Returns true when the variable owner currently being generated (the instance's base
    /// element, or the generated element's own base type) is a legacy shape standard element
    /// whose emission is collapsed (#2775), along with its effective IsFilled value.
    /// </summary>
    private bool TryGetCollapsedShapeVariableContext(CodeGenerationContext context, out bool effectiveIsFilled)
    {
        effectiveIsFilled = true;

        if (GetVariableOwnerStandardElement(context) is not StandardElementSave standardElement ||
            !_collapsedShapeLogic.ShouldCollapse(standardElement.Name, context.ResolvedSyntaxVersion, context.CodeOutputProjectSettings))
        {
            return false;
        }

        effectiveIsFilled = _collapsedShapeLogic.GetEffectiveIsFilled(context.Element, context.Instance, standardElement);
        return true;
    }


    private static bool IsExposedOnInstance(InstanceSave instance, string rootName) =>
        ObjectFinder.Self.GetElementSave(instance)?.DefaultState?.GetVariableRecursive(rootName)?.ExposedAsName == rootName;

    private static bool IsShaderParameterVariable(VariableSave variable) =>
        ShaderParameterMarker.TryParse(variable.ShaderParameter, out _);

    private VariableSave[] GetVariablesForValueAssignmentCode(InstanceSave instance, ElementSave currentElement, OutputLibrary outputLibrary)
    {
        var baseElement = Gum.Managers.ObjectFinder.Self.GetElementSave(instance);
        if (baseElement == null)
        {
            // this could happen if the project references an object that has a missing type. Tolerate it, return an empty l ist
            return new VariableSave[0];
        }
        else
        {
            var baseDefaultState = baseElement?.DefaultState;
            if (baseDefaultState != null)
            {

                RecursiveVariableFinder baseRecursiveVariableFinder = new RecursiveVariableFinder(baseDefaultState);

                var defaultState = currentElement.DefaultState!;
                var variablesToConsider = defaultState.Variables
                    .Where(item =>
                    {
                        return GetIfVariableShouldBeIncludedForInstance(instance, item, defaultState, baseRecursiveVariableFinder, baseElement!, baseElement!, currentElement, outputLibrary);
                    })
                    .ToArray();
                return variablesToConsider;
            }
        }
        return new VariableSave[0];
    }

    private bool GetIfVariableShouldBeIncludedForInstance(InstanceSave? instance, VariableSave item, StateSave state, RecursiveVariableFinder baseRecursiveVariableFinder, ElementSave instanceBaseElement, ElementSave formsControlElement, ElementSave container, OutputLibrary outputLibrary)
    {
        // Same rule as the runtime's ApplyState: a nullable null is assigned, every other null is not.
        var shouldInclude =
                                item.IsAppliedWhenStateApplies(state) &&
                                item.SourceObject == instance?.Name &&
                                item.GetRootName() != "ContainedType";

        if (shouldInclude)
        {
            // A shader parameter value is declared by the container that saved it (its marker), not by the
            // instance's type, so the type does not have it. A root variable the container itself declares (a category
            // pick, an exposed or custom variable) is not on its base standard either; category states set these.
            shouldInclude = IsShaderParameterVariable(item) ||
                (instance == null && IsRootVariableDeclaredByElement(item, container, outputLibrary)) ||
                GetIfExposedVariableResolves(baseRecursiveVariableFinder, instanceBaseElement, item.GetRootName(), outputLibrary);
        }

        if (shouldInclude)
        {
            // A variable hidden from instances AND derived from a Forms property (e.g. a category
            // state materialized from a behavior tool-only reference like ButtonCategoryState =
            // IsEnabled ? "Enabled" : "Disabled") is owned by the Forms control's own setter at
            // runtime; baking it into instance-assignment code is redundant and a latent
            // double-write (#3029). A hidden variable nothing derives is the author's own value
            // (the instance authored it before the template hid it): the tool still shows it and
            // the runtime still loads it, so it is emitted. Both checks walk the BaseType chain, so
            // instances of a type derived from the hiding element are handled too.
            string rootName = item.GetRootName();
            // A derived variable of a part inside the instance (ThumbInstance.Y) is never emitted: a component older than
            // the line does not hide it, and Visual has no member for the part.
            shouldInclude = !((rootName.Contains('.') || ObjectFinder.Self.IsVariableHiddenRecursively(instanceBaseElement, rootName))
                && ObjectFinder.Self.IsVariableDrivenByToolOnlyReference(instanceBaseElement, rootName));
        }

        if (shouldInclude)
        {
            // A Forms property is assigned on the control by FillWithFormsPropertyAssignments; this pass would
            // write it through Visual, which does not have it.
            shouldInclude = !GetIfFormsPropertyIsAssignedOnControl(formsControlElement, item.GetRootName(), outputLibrary) &&
                FindExposedFormsProperty(formsControlElement, item.GetRootName(), outputLibrary) == null;
        }

        if (shouldInclude)
        {
            shouldInclude = !GetIfHiddenByEngineProfile(container, instance, item);
        }

        return shouldInclude;
    }

    /// <summary>
    /// True when the project's engine profile hides the variable. A hidden variable is dormant (kept in the file,
    /// not shown, not generated), so codegen skips it the way the Variables tab does not show it.
    /// </summary>
    private bool GetIfHiddenByEngineProfile(ElementSave container, InstanceSave? instance, VariableSave variable) =>
        _variableRestrictions?.IsVariableHidden(container, instance, variable) == true;

    /// <summary>
    /// True when the project's engine profile does not support the element's standard type, directly or through its
    /// base types. Such an element is dormant, so no code is generated for it and its instances are skipped.
    /// </summary>
    public bool IsElementBlockedByEngineProfile(ElementSave element) =>
        _variableRestrictions?.IsElementBlocked(element) == true;

    /// <summary>
    /// True when the project's engine profile disables behaviors.
    /// </summary>
    public bool AreBehaviorsDisabledByEngineProfile => _variableRestrictions?.AreBehaviorsDisabled == true;

    private bool IsInstanceBlockedByEngineProfile(InstanceSave? instance) =>
        instance != null && _variableRestrictions?.IsInstanceBlocked(instance) == true;

    /// <summary>The instance a variable is assigned on, when the engine profile blocks that instance's type.</summary>
    private bool IsVariableSourceBlockedByEngineProfile(ElementSave container, VariableSave variable) =>
        !string.IsNullOrEmpty(variable.SourceObject) && IsInstanceBlockedByEngineProfile(container.GetInstance(variable.SourceObject));

    #region Behavior FormsProperty assignments

    /// <summary>
    /// Writes the values authored for behavior <see cref="BehaviorSave.FormsProperties"/> declarations
    /// (ToolTip, LargeChange, IsEnabled, ...) on <paramref name="instance"/>, or authored for the generated element
    /// itself when it is null, as assignments on the Forms control. <paramref name="state"/> is the element's default
    /// state, or a category state whose assignments the generated state code applies. This is the code equivalent of the
    /// runtime BehaviorFormsPropertyApplier, which also writes through reflection and coerces to the control
    /// property's type, so the property is looked up on the real control type and a name it lacks is skipped.
    /// A declaration's default is not written, so output for a project that authors nothing is unchanged. A
    /// name that is a visual or exposed variable stays with the regular variable pass (see
    /// <see cref="GetIfFormsPropertyIsAssignedOnControl"/>, which that pass consults too), and a value that does
    /// not convert is skipped. <paramref name="appliesState"/> writes only the properties whose setter applies a
    /// category state (true), which go ahead of the instance's other values, or only the rest (false). Null writes all.
    /// An exposed Forms property is written through its exposed name.
    /// </summary>
    private void FillWithFormsPropertyAssignments(CodeGenerationContext context, StringBuilder stringBuilder, InstanceSave? instance, StateSave state,
        bool? appliesState = null)
    {
        if (context.CodeOutputProjectSettings.OutputLibrary != OutputLibrary.GumForms ||
            context.BehaviorsDisabled ||
            ObjectFinder.Self.GumProjectSave == null)
        {
            return;
        }

        ElementSave? controlElement = instance == null
            ? context.Element
            : ObjectFinder.Self.GetElementSave(instance);
        if (controlElement == null || controlElement is StandardElementSave)
        {
            return;
        }

        Type? controlType = GetFormsControlType(controlElement, AreBehaviorsDisabledByEngineProfile);
        if (controlType == null)
        {
            return;
        }

        string target = instance == null
            ? "this"
            : "this." + _codeGenerationNameVerifier.ToCSharpMemberName(instance.Name);

        List<VariableSave> authoredVariables = state.Variables
            .Where(item =>
                item.Value != null &&
                item.SetsValue &&
                !item.IsCustomVariable &&
                (instance == null
                    ? string.IsNullOrEmpty(item.SourceObject)
                    : item.SourceObject == instance.Name))
            .ToList();

        foreach (VariableSave declaration in FormsBehaviorChain.GetFormsPropertyDeclarations(controlElement))
        {
            VariableSave? authored = authoredVariables.FirstOrDefault(item => item.GetRootName() == declaration.Name);
            if (authored == null || GetIfNameIsVisualOrExposedVariable(controlElement, declaration.Name))
            {
                continue;
            }

            PropertyInfo? property = FindWritableProperty(controlType, declaration.Name);
            if (property != null)
            {
                FillWithAssignment(authored, declaration, property, declaration.Name);
            }
        }

        foreach (VariableSave authored in authoredVariables.DistinctBy(item => item.GetRootName()))
        {
            string name = authored.GetRootName();
            if (FindExposedFormsProperty(controlElement, name, context.CodeOutputProjectSettings.OutputLibrary) is { } exposed)
            {
                using DebugOnlyElementLogic.DebugGuard debugGuard = GuardIfExposedFromDebugOnly(stringBuilder, controlElement, name);
                FillWithAssignment(authored, exposed.Declaration, exposed.Property, GetExposedFormsPropertyPath(controlElement, name));
            }
        }

        void FillWithAssignment(VariableSave authored, VariableSave declaration, PropertyInfo property, string member)
        {
            if (appliesState != null && appliesState != (FormsSetterProperties.FindStateVariable(controlElement, authored.GetRootName()) != null))
            {
                return;
            }
            string? valueInCode = declaration.Type == ComponentVariableType.Name
                ? ComponentTemplateToCode(context, property.PropertyType, authored.Value!)
                : FormsPropertyValueToCode(property.PropertyType, declaration.Type, authored.Value!);
            if (valueInCode != null)
            {
                stringBuilder.AppendLine($"{context.Tabs}{target}.{member} = {valueInCode};");
            }
        }
    }

    /// <summary>
    /// The property of the Forms control behind <paramref name="name"/> when <paramref name="element"/> exposes it, with its
    /// behavior declaration. Null when <paramref name="name"/> is not exposed or stands for a visual variable.
    /// </summary>
    private (PropertyInfo Property, VariableSave Declaration)? FindExposedFormsProperty(ElementSave element, string name, OutputLibrary outputLibrary)
    {
        if (outputLibrary != OutputLibrary.GumForms || ElementSaveExtensionMethods.FindExposedVariable(element, name, out _) == null)
        {
            return null;
        }

        (ElementSave? controlElement, string property) = FormsSetterProperties.GetVariableBehindExposed(element, name);
        if (!GetIfFormsPropertyIsAssignedOnControl(controlElement, property, outputLibrary))
        {
            return null;
        }
        return (FindWritableProperty(GetFormsControlType(controlElement!, AreBehaviorsDisabledByEngineProfile)!, property)!,
            FormsBehaviorChain.FindFormsPropertyDeclaration(controlElement!, property)!);
    }

    // The class has the property behind an exposed name only in a debug build when a control on the way is Debug Only.
    private DebugOnlyElementLogic.DebugGuard GuardIfExposedFromDebugOnly(StringBuilder stringBuilder, ElementSave element, string name)
    {
        bool isDebugOnly = false;
        ElementSave? current = element;
        while (!isDebugOnly && current != null &&
            ElementSaveExtensionMethods.FindExposedVariable(current, name, out _) is { } exposed &&
            current.GetInstance(exposed.SourceObject) is { } instance)
        {
            isDebugOnly = _debugOnlyLogic.IsInstanceDebugOnly(instance);
            current = ObjectFinder.Self.GetElementSave(instance);
            name = exposed.GetRootName();
        }
        return DebugOnlyElementLogic.Begin(stringBuilder, isDebugOnly);
    }

    private bool HasFormsControlMember(ElementSave element, string name) =>
        GetFormsControlType(element, AreBehaviorsDisabledByEngineProfile)?.GetMember(name).Length > 0;

    /// <summary>
    /// The code after the dot that sets the exposed Forms property <paramref name="name"/> on an object of the generated
    /// class of <paramref name="element"/>. A name the class's own control has too (IsEnabled) means that control there, so
    /// it is reached through the instance that is exposed, which is what loading the project sets.
    /// </summary>
    private string GetExposedFormsPropertyPath(ElementSave element, string name)
    {
        string path = "";
        while (HasFormsControlMember(element, name) &&
            ElementSaveExtensionMethods.FindExposedVariable(element, name, out _) is { } exposed)
        {
            path += _codeGenerationNameVerifier.ToCSharpMemberName(exposed.SourceObject!) + ".";
            element = ObjectFinder.Self.GetElementSave(element.GetInstance(exposed.SourceObject)!)!;
            name = exposed.GetRootName();
        }
        return path + _codeGenerationNameVerifier.ToCSharpMemberName(name);
    }

    /// <summary>Writes the property for an exposed variable that is a property of the instance's Forms control.</summary>
    private void FillWithExposedFormsProperty(VariableSave exposedVariable, PropertyInfo property, CodeGenerationContext context)
    {
        string name = _codeGenerationNameVerifier.ToCSharpMemberName(exposedVariable.ExposedAsName!);
        string source = _codeGenerationNameVerifier.ToCSharpMemberName(exposedVariable.SourceObject!) + "." +
            GetExposedFormsPropertyPath(ObjectFinder.Self.GetElementSave(context.Instance!)!, exposedVariable.GetRootName());
        StringBuilder stringBuilder = context.StringBuilder;
        stringBuilder.AppendLine($"{context.Tabs}public {FormsPropertyTypeToCode(property.PropertyType)} {name}");
        stringBuilder.AppendLine(context.Tabs + "{");
        stringBuilder.AppendLine($"{ToTabs(context.TabCount + 1)}get => {source};");
        stringBuilder.AppendLine($"{ToTabs(context.TabCount + 1)}set => {source} = value;");
        stringBuilder.AppendLine(context.Tabs + "}");
    }

    private static string FormsPropertyTypeToCode(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return FormsPropertyTypeToCode(underlying) + "?";
        }
        if (type.IsEnum)
        {
            return "global::" + type.FullName;
        }
        return Type.GetTypeCode(type) switch
        {
            TypeCode.Boolean => "bool",
            TypeCode.String => "string",
            TypeCode.Int32 => "int",
            TypeCode.Int64 => "long",
            TypeCode.Single => "float",
            TypeCode.Double => "double",
            _ => type == typeof(object) ? "object" : "global::" + type.FullName,
        };
    }

    /// <summary>
    /// Whether a variable named <paramref name="name"/> on <paramref name="controlElement"/> is written on the
    /// Forms control by <see cref="FillWithFormsPropertyAssignments"/>: a declared FormsProperty that is a
    /// writable property of the control and is neither a variable a standard element defines nor an exposed
    /// variable. The regular variable pass skips exactly these, so each value is assigned once. A component
    /// that authors such a name in its own default state makes it a variable of the component, which is why
    /// "the base element has the variable" cannot decide this.
    /// </summary>
    private bool GetIfFormsPropertyIsAssignedOnControl(ElementSave? controlElement, string name, OutputLibrary outputLibrary)
    {
        if (outputLibrary != OutputLibrary.GumForms ||
            AreBehaviorsDisabledByEngineProfile ||
            ObjectFinder.Self.GumProjectSave == null ||
            controlElement == null ||
            controlElement is StandardElementSave ||
            GetIfNameIsVisualOrExposedVariable(controlElement, name) ||
            !FormsBehaviorChain.GetFormsPropertyDeclarations(controlElement).Any(item => item.Name == name))
        {
            return false;
        }

        Type? controlType = GetFormsControlType(controlElement, AreBehaviorsDisabledByEngineProfile);
        return controlType != null && FindWritableProperty(controlType, name) != null;
    }

    private static PropertyInfo? FindWritableProperty(Type type, string name)
    {
        return type
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(item => item.Name == name &&
                item.SetMethod?.IsPublic == true &&
                item.GetIndexParameters().Length == 0);
    }

    /// <summary>
    /// Whether <paramref name="name"/> is defined by the standard element at the root of the base chain of
    /// <paramref name="element"/> (a Visual variable) or exposed by an element in the chain.
    /// </summary>
    private static bool GetIfNameIsVisualOrExposedVariable(ElementSave element, string name)
    {
        HashSet<ElementSave> visited = new HashSet<ElementSave>();
        ElementSave? current = element;

        while (current != null && visited.Add(current))
        {
            if (current is StandardElementSave standard)
            {
                return standard.DefaultState?.Variables.Any(item => item.Name == name) == true;
            }

            if (current.DefaultState?.Variables.Any(item => item.ExposedAsName == name) == true)
            {
                return true;
            }

            current = ObjectFinder.Self.GetBaseElement(current);
        }

        return false;
    }

    /// <summary>
    /// The real Forms control the generated class of <paramref name="element"/> derives from, from the nearest
    /// element in its base chain with a Forms behavior, else FrameworkElement. The controls live in
    /// GumCommon; Gum.ProjectServices' own placeholder types (FormsControlPlaceholders.cs) are not them.
    /// </summary>
    private static Type? GetFormsControlType(ElementSave element, bool behaviorsDisabled)
    {
        HashSet<ElementSave> visited = new HashSet<ElementSave>();
        ElementSave? current = element;

        while (current != null && visited.Add(current))
        {
            GetFormsTypeFromBehaviors(current, behaviorsDisabled, out string? formsType, out _);
            if (formsType != null)
            {
                return typeof(Gum.Forms.Controls.FrameworkElement).Assembly.GetType(formsType.Replace("global::", string.Empty));
            }

            current = ObjectFinder.Self.GetBaseElement(current);
        }

        // No Forms behavior: GetInheritance derives such a class from FrameworkElement.
        return typeof(Gum.Forms.Controls.FrameworkElement);
    }

    /// <summary>
    /// For a <see cref="ComponentVariableType.Name"/> value naming a component in the project, a template that builds
    /// that component's generated class; null when the property is not a FrameworkElementTemplate or the name is
    /// empty or not a component (#8477).
    /// </summary>
    private string? ComponentTemplateToCode(CodeGenerationContext context, Type propertyType, object value)
    {
        if (propertyType != typeof(Gum.Forms.FrameworkElementTemplate) ||
            value is not string componentName ||
            ObjectFinder.Self.GetComponent(componentName) is not ComponentSave component)
        {
            return null;
        }

        string? className = GetClassNameForType(component, VisualApi.Gum, context, isFullyQualified: true);
        if (string.IsNullOrEmpty(className))
        {
            return null;
        }

        return $"new global::Gum.Forms.FrameworkElementTemplate(typeof({className}))";
    }

    /// <summary>
    /// Returns the C# literal for <paramref name="value"/> as <paramref name="propertyType"/> (nullable wrappers
    /// removed; for an <c>object</c> property the declared type decides), or null when it does not convert.
    /// </summary>
    private static string? FormsPropertyValueToCode(Type propertyType, string? declaredType, object value)
    {
        Type target = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        if (target == typeof(object))
        {
            target = (declaredType?.TrimEnd('?')) switch
            {
                "bool" => typeof(bool),
                "string" => typeof(string),
                "int" => typeof(int),
                "long" => typeof(long),
                "float" => typeof(float),
                "double" => typeof(double),
                _ => typeof(object),
            };
        }

        try
        {
            if (target == typeof(bool))
            {
                return Convert.ToBoolean(value, CultureInfo.InvariantCulture) ? "true" : "false";
            }
            else if (target == typeof(string))
            {
                return ToStringLiteral(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
            }
            else if (target == typeof(int))
            {
                return Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            }
            else if (target == typeof(long))
            {
                return Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) + "L";
            }
            else if (target == typeof(float))
            {
                float asFloat = Convert.ToSingle(value, CultureInfo.InvariantCulture);
                return FloatToCode(asFloat);
            }
            else if (target == typeof(double))
            {
                double asDouble = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                return double.IsFinite(asDouble)
                    ? asDouble.ToString(CultureInfo.InvariantCulture) + "d"
                    : "double." + (double.IsNaN(asDouble) ? "NaN" : asDouble > 0 ? "PositiveInfinity" : "NegativeInfinity");
            }
            else if (target.IsEnum)
            {
                return FormsEnumValueToCode(target, value);
            }
        }
        catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
        {
        }

        return null;
    }

    private static string? FormsEnumValueToCode(Type enumType, object value)
    {
        object? parsed = null;
        if (value.GetType() == enumType)
        {
            parsed = value;
        }
        else if (value is string asString)
        {
            Enum.TryParse(enumType, asString, ignoreCase: true, out parsed);
        }
        else if (value is IConvertible)
        {
            parsed = Enum.ToObject(enumType, Convert.ToInt64(value, CultureInfo.InvariantCulture));
        }

        return parsed != null && Enum.IsDefined(enumType, parsed)
            ? $"global::{enumType.FullName}.{parsed}"
            : null;
    }

    #endregion

    #region Localization


    private static string GetLocalizedLine(VariableSave variable, CodeGenerationContext context)
    {
        var valueAsString = variable.Value as string;
        var formattedStringIdAssignment = string.Format(FormattedLocalizationCode, valueAsString);
        var assignment = $"{context.CodePrefixNoTabs}.{variable.GetRootName()} = {formattedStringIdAssignment};";
        return assignment;
    }

    private static bool GetIsShouldBeLocalized(VariableSave variable, StateSave defaultState, LocalizationService localizationService)
    {
        var toReturn = localizationService.HasDatabase &&
            // This could be exposed of exposed, so the name wouldn't be "Text"
            //variable.GetRootName() == "Text" && 
            variable.Value is string valueAsString &&
            valueAsString?.StartsWith(StringIdPrefix) == true &&
            // This could be a leftover variable
            ObjectFinder.Self.IsVariableOrphaned(variable, defaultState) == false;

        return toReturn;
    }
    public static string StringIdPrefix = "T_";
    public static string FormattedLocalizationCode = "GumService.Default.LocalizationService.Translate(\"{0}\")";

    private void TryGenerateApplyLocalizationForInstance(CodeGenerationContext context, StringBuilder stringBuilder)
    {
        var instance = context.Instance;
        if(instance == null)
        {
            throw new InvalidOperationException("Instance cannot be null in TryGenerateApplyLocalizationForInstance");
        }
        var component = ObjectFinder.Self.GetComponent(instance);

        if (component != null)
        {
            var instanceComponentSettings = _elementSettingsManager.LoadOrCreateSettingsFor(component);

            if (instanceComponentSettings?.LocalizeElement == true)
            {
                stringBuilder.AppendLine(context.Tabs + $"{_codeGenerationNameVerifier.ToCSharpMemberName(instance.Name)}.ApplyLocalization();");

            }
        }
    }

    private void GenerateApplyLocalizationMethod(ElementSave element, int tabCount, StringBuilder stringBuilder)
    {
        if (_localizationService.HasDatabase)
        {
            // Vic says - we may want this to be recursive eventually, but that introduces
            // some complexity. How do we know which views have a call available? 
            var line = "public void ApplyLocalization()";
            stringBuilder.AppendLine(ToTabs(tabCount) + line);
            stringBuilder.AppendLine(ToTabs(tabCount) + "{");
            tabCount++;
            var context = new CodeGenerationContext(_codeGenerationNameVerifier, element) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
            context.TabCount = tabCount;
            // Assigns on the instance itself (e.g. LabelInstance.Text), never through .Visual, because Forms
            // controls expose Text directly and Visual is typed InteractiveGue. This needs the non-Forms prefix,
            // so pin it rather than relying on CodeOutputProjectSettings's default library.
            context.CodeOutputProjectSettings = new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.MonoGame };
            foreach (var variable in element.DefaultState!.Variables)
            {
                InstanceSave? instance = null;
                if (!string.IsNullOrEmpty(variable.SourceObject))
                {
                    instance = element.GetInstance(variable.SourceObject);
                }

                context.Instance = instance;
                if (instance != null)
                {
                    if (GetIsShouldBeLocalized(variable, context.Element.DefaultState!, _localizationService))
                    {
                        string assignment = GetLocalizedLine(variable, context);
                        using (GuardIfDebugOnly(stringBuilder, instance))
                        {
                            stringBuilder.AppendLine(ToTabs(tabCount) + assignment);
                        }
                    }
                    //else if(!string.IsNullOrEmpty(instance.BaseType))
                    //{
                    //    var instanceBase = ObjectFinder.Self.GetElementSave(instance.BaseType);

                    //    var isComponent = instanceBase is ComponentSave;

                    //    var shouldCallLocalize = !isComponent;

                    //    if(shouldCallLocalize)
                    //    {
                    //        stringBuilder.AppendLine(ToTabs(tabCount) + $"{instance.Name}.ApplyLocalization();");
                    //    }
                    //}
                }

                // if a component is a subcomponent which can be localized, call it:

            }
            // Why don't we call base.ApplyLocalization?
            //stringBuilder.AppendLine(ToTabs(tabCount) + "base.ApplyLocalization();");

            foreach (var instance in element.Instances.Where(item => !IsInstanceBlockedByEngineProfile(item)))
            {
                context.Instance = instance;

                using (GuardIfDebugOnly(stringBuilder, instance))
                {
                    TryGenerateApplyLocalizationForInstance(context, stringBuilder);
                }
            }


            tabCount--;
            stringBuilder.AppendLine(ToTabs(tabCount) + "}");
        }
    }
    #endregion

    #region MAUI-specific

    private void FillWithVariableBinding(ElementSave element, StringBuilder stringBuilder, int tabCount)
    {
        var context = new CodeGenerationContext(_codeGenerationNameVerifier, element) { BehaviorsDisabled = AreBehaviorsDisabledByEngineProfile };
        context.StringBuilder = stringBuilder;
        context.TabCount = tabCount;

        var boundVariables = new List<VariableSave>();

        foreach (var variable in element.DefaultState!.Variables)
        {
            if (!string.IsNullOrEmpty(variable.ExposedAsName) && variable.SourceObject != null)
            {
                var instanceName = _codeGenerationNameVerifier.ToCSharpMemberName(variable.SourceObject);
                // make sure this instance is a XamForms object otherwise we don't need to set the binding
                var isXamForms = (element.DefaultState.GetValueRecursive($"{instanceName}.IsXamarinFormsControl") as bool?) ?? false;

                if (isXamForms)
                {
                    var instance = element.GetInstance(instanceName);
                    if(instance != null)
                    {
                        var instanceType = GetClassNameForType(instance, VisualApi.XamarinForms, context);
                        stringBuilder.AppendLine(ToTabs(tabCount) + $"{instanceName}.SetBinding({instanceType}.{variable.GetRootName()}Property, nameof({variable.ExposedAsName}));");
                    }
                }
            }

        }
    }

    private static string GetXamarinFormsVariableName(VariableSave variable)
    {
        var rootName = variable.GetRootName();

        switch (rootName)
        {
            case "Height": return "HeightRequest";
            case "Width": return "WidthRequest";
            case "X": return "PixelX";
            case "Y": return "PixelY";
            case "Visible": return "IsVisible";
            case "HorizontalAlignment": return "HorizontalTextAlignment";
            case "VerticalAlignment": return "VerticalTextAlignment";
            case "StackSpacing": return "Spacing";

            default: return rootName;
        }
    }

    private static void ProcessXamarinFormsLabelBold(List<VariableSave> variablesToConsider, StateSave state, ElementSave container, StringBuilder stringBuilder, CodeGenerationContext context)
    {
        var boldName = context.GumVariablePrefix + "IsBold";

        var isBold = state.GetValueOrDefault<bool>(boldName);

        variablesToConsider.RemoveAll(item => item.Name == boldName);

        if (isBold)
        {
            string prefix = "";
            if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.XamarinForms)
            {
                prefix = "Xamarin.Forms";
            }
            else if (context.CodeOutputProjectSettings.OutputLibrary == OutputLibrary.Maui)
            {
                prefix = "Microsoft.Maui.Controls";
            }
            stringBuilder.AppendLine($"{context.CodePrefix}.FontAttributes = {prefix}.FontAttributes.Bold;");

        }

    }

    private static void AddAbsoluteLayoutIfNecessary(ElementSave element, int tabCount, StringBuilder stringBuilder, CodeOutputProjectSettings projectSettings)
    {

        var shouldAddMainLayout =
            GetIfShouldAddMainLayout(element, projectSettings);

        if (shouldAddMainLayout)
        {
            ElementSave? baseElement = null;
            if (!string.IsNullOrEmpty(element.BaseType))
            {
                baseElement = ObjectFinder.Self.GetBaseElement(element);
            }

            var baseHasMain = baseElement != null &&
                projectSettings.BaseTypesNotCodeGenerated?.Contains(element.BaseType!) != true &&
                GetIfShouldAddMainLayout(baseElement, projectSettings);
            if (!baseHasMain)
            {
                stringBuilder.Append(ToTabs(tabCount) + "protected AbsoluteLayout MainLayout{get; set;}");
            }
        }
    }

    private static BindingBehavior GetBindingBehavior(ElementSave container, string instanceName)
    {
        StateSave? defaultState = container.DefaultState;
        var isContainerXamarinForms = (defaultState?.GetValueRecursive("IsXamarinFormsControl") as bool?) ?? false;
        var isInstanceXamarinForms = (defaultState?.GetValueRecursive($"{instanceName}.IsXamarinFormsControl") as bool?) ?? false;

        if (isContainerXamarinForms && isInstanceXamarinForms)
        {
            return BindingBehavior.BindablePropertyWithBoundInstance;
        }
        else if (isContainerXamarinForms) // container xamforms, child is SkiaGum
        {
            return BindingBehavior.BindablePropertyWithEventAssignment;
        }
        else
        {
            return BindingBehavior.NoBinding;
        }
    }

    #endregion

    #region Utilities

    private static bool IsTabControl(InstanceSave instance)
    {
        var baseType = instance.BaseType;
        return
            baseType?.EndsWith("/StyledTabView") == true ||
            baseType?.EndsWith("/TabView") == true;
    }

    private static string ToTabs(int tabCount) => new string(' ', tabCount * 4);


    public static VisualApi GetVisualApiForInstance(InstanceSave instance, ElementSave elementContainingInstance, bool considerDefaultContainer = false)
    {
        var defaultState = elementContainingInstance.DefaultState!;

        var isXamarinFormsControlVariable =
            $"{instance.Name}.IsXamarinFormsControl";

        if (considerDefaultContainer)
        {
            var instanceElement = ObjectFinder.Self.GetElementSave(instance);
            var defaultParent = instanceElement?.DefaultState!.GetValueOrDefault<string>("DefaultChildContainer");

            if (!string.IsNullOrEmpty(defaultParent))
            {
                isXamarinFormsControlVariable = $"{instance.Name}.{defaultParent}.IsXamarinFormsControl";
            }
        }

        var isXamForms = (defaultState.GetValueRecursive(isXamarinFormsControlVariable) as bool?) ?? false;
        var visualApi = VisualApi.Gum;
        if (isXamForms)
        {
            visualApi = VisualApi.XamarinForms;
        }

        return visualApi;
    }


    public VisualApi GetVisualApiForElement(ElementSave element) => ResolveVisualApi(element);

    internal static VisualApi ResolveVisualApi(ElementSave element)
    {
        VisualApi visualApi;
        //if(element is ScreenSave)
        //{
        // screens are always XamarinForms
        //visualApi = VisualApi.XamarinForms;
        // Update August 23, 2022
        // No, the code gen may be 
        // be used for entirely Skia
        // pages such as PDF generation.
        // Therefore, we should always look
        // to the IsXamarinFormsControl value:
        //visualApi = VisualApi.XamarinForms;
        //}
        //else
        {
            var defaultState = element.DefaultState!;
            var rvf = new RecursiveVariableFinder(defaultState);
            var isXamForms = rvf.GetValue<bool>("IsXamarinFormsControl");
            if (isXamForms == true)
            {
                visualApi = VisualApi.XamarinForms;
            }
            else
            {
                visualApi = VisualApi.Gum;
            }
        }
        return visualApi;

    }

    static bool IsOfXamarinFormsType(InstanceSave instance, string xamarinFormsType)
    {
        var element = ObjectFinder.Self.GetElementSave(instance);
        if (element == null)
        {
            return false;
        }
        else
        {
            return IsOfXamarinFormsType(element, xamarinFormsType);
        }
    }

    private static bool IsOfXamarinFormsType(ElementSave? element, string xamarinFormsType)
    {
        if (element == null)
        {
            return false;
        }
        bool isRightType = element.Name.EndsWith("/" + xamarinFormsType) == true;
        if (!isRightType)
        {
            var elementBaseType = element.BaseType;

            isRightType = elementBaseType?.EndsWith("/" + xamarinFormsType) == true;
        }

        if (!isRightType)
        {
            var baseElements = ObjectFinder.Self.GetBaseElements(element);
            isRightType = baseElements.Any(item => item.BaseType?.EndsWith("/" + xamarinFormsType) == true);
        }

        return isRightType;
    }

    #endregion
}