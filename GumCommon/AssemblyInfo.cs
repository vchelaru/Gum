using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("MonoGameGum.Tests")]
[assembly: InternalsVisibleTo("MonoGameGum.Tests.V3")]
[assembly: InternalsVisibleTo("MonoGameGum.TestsCommon")]
[assembly: InternalsVisibleTo("RaylibGum.Tests")]
[assembly: InternalsVisibleTo("SkiaGum.Tests")]
[assembly: InternalsVisibleTo("MonoGameGum.Shapes.Tests")]
[assembly: InternalsVisibleTo("SkiaGum.GpuTests")]
[assembly: InternalsVisibleTo("Gum.Bundle.Tests")]
[assembly: InternalsVisibleTo("Gum.Avalonia.Tests")]
// Gum.Expressions shares the int-range guard (ElementSaveExtensions.IsInIntRange) with its CastTo.
[assembly: InternalsVisibleTo("GumExpressions")]
[assembly: InternalsVisibleTo("Gum.ProjectServices")]
// These save and restore GraphicalUiElement.AssignedMissingFileBehavior (#7963).
[assembly: InternalsVisibleTo("Gum.ProjectServices.SkiaGum")]
[assembly: InternalsVisibleTo("Gum.ProjectServices.Tests")]
[assembly: InternalsVisibleTo("Gum.ProjectServices.SkiaGum.Tests")]
[assembly: InternalsVisibleTo("Gum.Cli.Tests")]
[assembly: InternalsVisibleTo("Gum.Presentation.Tests")]
[assembly: InternalsVisibleTo("GumToolUnitTests")]
[assembly: InternalsVisibleTo("SkiaHost.TestsCommon")]
// The tool preview resolves a keyframe state's variable references (AnimationRuntime.GetStateToSet with a live root).
[assembly: InternalsVisibleTo("Gum.Presentation")]
[assembly: InternalsVisibleTo("MonoGameGum.IntegrationTests")]
[assembly: InternalsVisibleTo("GumAddOns.Tests")]
// Moq builds proxies for IGumService, whose internal Context member is overridden by the proxy.
[assembly: InternalsVisibleTo("DynamicProxyGenAssembly2")]

// MonoGameGum, KniGum, and FnaGum each link in CustomSetPropertyOnRenderable.cs,
// which writes to internal members on GraphicalUiElement (e.g., IsFontDirty.set).
// These three assemblies are logically part of the same Gum runtime and are
// expected to participate in the deferred-font-load contract.
[assembly: InternalsVisibleTo("MonoGameGum")]
[assembly: InternalsVisibleTo("KniGum")]
[assembly: InternalsVisibleTo("FnaGum")]

// The Apos.Shapes packages link SkiaGum's CustomSetPropertyOnRenderable.cs, which shares SkiaGum's typed
// cases (GraphicalUiElement.ToEnum, RecordVariableWithoutMember) and reports to ReflectionFallbackObserver.
[assembly: InternalsVisibleTo("MonoGameGumShapes")]
[assembly: InternalsVisibleTo("KniGumShapes")]

// RaylibGum/SokolGum source-link MonoGameGum's Forms control files (Forms/Controls/**/*.cs)
// and need internal access to FrameworkElement.PropertyRegistry from those file's
// SetBinding/IsDataBound code paths.
[assembly: InternalsVisibleTo("RaylibGum")]
[assembly: InternalsVisibleTo("SokolGum")]

// SkiaGum's GumServiceSkiaBase shares GumService internals with the MonoGame/raylib GumService
// (LanguageChangeSubscription, GumLoadResult.ThrowIfFailed).
[assembly: InternalsVisibleTo("SkiaGum")]

// The Skia input hosts source-link MonoGameGum/Input/CursorExtensions.cs, whose GetEventFailureReason
// reads the cursor walk's cached subtree state (GraphicalUiElement._subtreeEventsState).
[assembly: InternalsVisibleTo("KniSkiaGum")]
[assembly: InternalsVisibleTo("BrutalGum.OGL")]
[assembly: InternalsVisibleTo("BrutalGum.Vulkan")]
[assembly: InternalsVisibleTo("SilkNetGum")]
[assembly: InternalsVisibleTo("Sdl3Gum")]
[assembly: InternalsVisibleTo("Sdl3Gum.Tests")]
[assembly: InternalsVisibleTo("GodotGum")]
[assembly: InternalsVisibleTo("GodotGum.Tests")]
[assembly: InternalsVisibleTo("StrideGum")]
[assembly: InternalsVisibleTo("UnityGum")]

// The tool's canvas makes its zoomed fonts with BmfcSave.AtSize, as the game's oversampling does.
[assembly: InternalsVisibleTo("EditorTabPlugin.Core")]
// The Project tree lists instances in InstanceSiblingGroups' order.
[assembly: InternalsVisibleTo("TreeViewPlugin.Core")]

// FlatRedBall's Glue GumPlugin (FRB1) source-links GumRuntime/BbCodeParser.cs,
// which uses the internal BbCodeTextEffect.
[assembly: InternalsVisibleTo("GumPlugin")]

// KernSmithFontCreator reads BmfcSave.OversampleZoom and frees textures through SpriteBatchStack.DisposeWhenFlushed.
[assembly: InternalsVisibleTo("KernSmith.MonoGameGum")]
[assembly: InternalsVisibleTo("KernSmith.KniGum")]
[assembly: InternalsVisibleTo("KernSmith.FnaGum")]
// KernSmithRaylibFontCreator reads text through TextCodepoints.
[assembly: InternalsVisibleTo("KernSmith.RaylibGum")]
