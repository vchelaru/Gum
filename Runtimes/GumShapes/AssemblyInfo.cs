using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("MonoGameGum.Shapes.Tests")]
[assembly: InternalsVisibleTo("GumAddOns.Tests")]
[assembly: InternalsVisibleTo("MonoGameGum.IntegrationTests")]

// ArcRuntime moved to the core runtime; a game compiled against an older Gum.Shapes looks for it here.
[assembly: TypeForwardedTo(typeof(Gum.GueDeriving.ArcRuntime))]
#pragma warning disable CS0618 // the obsolete namespace moved too
[assembly: TypeForwardedTo(typeof(MonoGameGum.GueDeriving.ArcRuntime))]
#pragma warning restore CS0618
