using Gum.DataTypes;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("BrutalGum.OGL.Tests")]
[assembly: InternalsVisibleTo("BrutalGum.Vulkan.Tests")]

// Gum runtime syntax version, kept in lock step with the other runtime assemblies. See:
// https://docs.flatredball.com/gum/gum-tool/upgrading/syntax-versions
[assembly: GumSyntaxVersion(Version = 10)]
