using System.Collections.Generic;
using ToolsUtilities;

namespace Gum.ProjectServices.Upgrading;

/// <summary>What a save of a project writes: its version, and the bytes of the project file and each element file.</summary>
public sealed record ProjectContents(int Version, IReadOnlyDictionary<FilePath, byte[]> Files);
