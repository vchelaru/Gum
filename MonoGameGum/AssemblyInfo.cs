using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("MonoGameGum.Tests")]
[assembly: InternalsVisibleTo("MonoGameGum.Tests.V3")]
[assembly: InternalsVisibleTo("MonoGameGum.IntegrationTests")]
// WorkCounters reads the internal work counters for the tests and the layout benchmarks.
[assembly: InternalsVisibleTo("MonoGameGum.TestsCommon")]
// Svg loading in the optional Gum.Shapes packages reports a bad file through the same PropertyAssignmentError choke point as a Sprite.
[assembly: InternalsVisibleTo("MonoGameGumShapes")]
[assembly: InternalsVisibleTo("KniGumShapes")]
// The tool's canvas draws zoomed text from its own fonts through IGlyphFontSource.
[assembly: InternalsVisibleTo("EditorTabPlugin.Core")]
[assembly: InternalsVisibleTo("Gum.Avalonia.Tests")]

// KernSmithFontCreator reads BmfcSave.OversampleZoom and frees textures through SpriteBatchStack.DisposeWhenFlushed.
[assembly: InternalsVisibleTo("KernSmith.MonoGameGum")]
[assembly: InternalsVisibleTo("KernSmith.KniGum")]
[assembly: InternalsVisibleTo("KernSmith.FnaGum")]
