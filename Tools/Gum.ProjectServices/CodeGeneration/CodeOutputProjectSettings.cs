using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Gum.ProjectServices.CodeGeneration;

public enum OutputLibrary
{
    XamarinForms = 0,
    WPF = 1,
    Skia = 2,
    Maui = 3,
    MonoGame = 4,
    GumForms = 5,

    // Obsoleted 2026-10-20. Warning now; error:true no earlier than May 2027; remove no earlier than November 2027.
    [Obsolete("Use OutputLibrary.GumForms. Same value (5); the old name is only an alias. Error no earlier than May 2027; removed no earlier than November 2027.")]
    MonoGameForms = 5,
    Raylib = 6,
    Silk = 7
}

/// <summary>
/// Name lookup for <see cref="OutputLibrary"/>. <see cref="OutputLibrary.MonoGameForms"/> shares a value
/// with <see cref="OutputLibrary.GumForms"/>, and <c>Enum.ToString()</c> may return either of two
/// members that share a value, so anything user-visible goes through here.
/// </summary>
public static class OutputLibraryExtensions
{
    /// <summary>
    /// The name of the current (non-obsolete) member for this value, e.g. <c>GumForms</c> for 5.
    /// </summary>
    public static string GetName(this OutputLibrary outputLibrary)
    {
        foreach (System.Reflection.FieldInfo field in typeof(OutputLibrary).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
        {
            if ((OutputLibrary)field.GetRawConstantValue()! == outputLibrary &&
                !Attribute.IsDefined(field, typeof(ObsoleteAttribute)))
            {
                return field.Name;
            }
        }

        return outputLibrary.ToString();
    }
}

public enum ObjectInstantiationType
{
    FullyInCode = 0,
    FindByName = 1
}

public enum InheritanceLocation
{
    InCustomCode,
    InGeneratedCode
}

public class CodeOutputProjectSettings
{
    /// <summary>
    /// The current schema version written by this code. New settings produced
    /// by <see cref="SetDefaults"/> are stamped with this value; legacy files
    /// without a Version field deserialize as 0 and are bumped to this value
    /// by <see cref="CodeOutputProjectSettingsManager.MigrateIfNeeded"/>.
    /// </summary>
    public const int CurrentVersion = 1;

    public string CommonUsingStatements { get; set; } =
@"using Gum.Converters;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;

using RenderingLibrary.Graphics;

using System.Linq;
";

    /// <summary>
    /// The location of the project root (usually the .csproj folder), stored as a path relative to the .glux
    /// </summary>
    public string CodeProjectRoot { get; set; } = string.Empty;

    /// <summary>
    /// Optional folder, relative to <see cref="CodeProjectRoot"/>, that generated and custom code files
    /// are written under. Empty (the default) writes them directly under <see cref="CodeProjectRoot"/>.
    /// Syntax version detection keeps reading the .csproj from <see cref="CodeProjectRoot"/>, so this lets
    /// generated code live in a subfolder without losing detection.
    /// </summary>
    public string GeneratedCodeFolder { get; set; } = string.Empty;

    /// <summary>
    /// Newtonsoft.Json convention: leaves the field out of the .codsj while unset, so projects that never
    /// use it resave byte-identical.
    /// </summary>
    public bool ShouldSerializeGeneratedCodeFolder() => !string.IsNullOrEmpty(GeneratedCodeFolder);

    /// <summary>
    /// Optional folder, relative to <see cref="CodeProjectRoot"/>, that the user-editable custom code (.cs)
    /// files are written under, mirroring the Screens/Components layout of the generated folder. Empty
    /// (the default) keeps each custom file beside its generated file. Namespaces still come from the Gum
    /// folder path, so both halves of a partial class keep one namespace whichever folders they sit in.
    /// </summary>
    public string CustomCodeFolder { get; set; } = string.Empty;

    /// <summary>Leaves the field out of the .codsj while unset, like <see cref="ShouldSerializeGeneratedCodeFolder"/>.</summary>
    public bool ShouldSerializeCustomCodeFolder() => !string.IsNullOrEmpty(CustomCodeFolder);

    /// <summary>
    /// When true, Gum writes an <c>.editorconfig</c> marking the generated code folder as generated code
    /// (see <see cref="GeneratedFolderEditorConfig"/>). Off by default, and only applies when the generated
    /// folder is separate from the custom code folder and the project root (#6776).
    /// </summary>
    public bool MarkGeneratedCodeFolder { get; set; }

    /// <summary>Leaves the field out of the .codsj while false, like <see cref="ShouldSerializeCustomCodeFolder"/>.</summary>
    public bool ShouldSerializeMarkGeneratedCodeFolder() => MarkGeneratedCodeFolder;

    /// <summary>
    /// Optional text put in front of the <c>Screens</c> and <c>Components</c> folder names, under the
    /// generated code folder. A prefix ending in a slash (<c>GumCodeGen/</c>) makes a folder that holds
    /// both (<c>GumCodeGen/Screens</c>); one without (<c>Gum</c>) renames them (<c>GumScreens</c>,
    /// <c>GumComponents</c>). Empty (the default) keeps <c>Screens</c> and <c>Components</c>. This only
    /// moves files; namespaces are unaffected.
    /// </summary>
    public string GeneratedCodeFolderPrefix { get; set; } = string.Empty;

    /// <summary>Leaves the field out of the .codsj while unset, like <see cref="ShouldSerializeGeneratedCodeFolder"/>.</summary>
    public bool ShouldSerializeGeneratedCodeFolderPrefix() => !string.IsNullOrEmpty(GeneratedCodeFolderPrefix);

    /// <summary>
    /// Optional path to the game .csproj, relative to the .gumx folder. Syntax version and C# version
    /// detection read this .csproj when set. Empty (the default) reads the .csproj in
    /// <see cref="CodeProjectRoot"/>, picking Assembly-CSharp.csproj, then the shortest name, when there
    /// are several.
    /// </summary>
    public string CsprojPath { get; set; } = string.Empty;

    /// <summary>
    /// Newtonsoft.Json convention: leaves the field out of the .codsj while unset.
    /// </summary>
    public bool ShouldSerializeCsprojPath() => !string.IsNullOrEmpty(CsprojPath);

    public string RootNamespace { get; set; } = string.Empty;

    public bool AppendFolderToNamespace { get; set; }

    public InheritanceLocation InheritanceLocation { get; set; } = InheritanceLocation.InGeneratedCode;

    public ObjectInstantiationType ObjectInstantiationType { get; set; }

    /// <summary>
    /// Optional base class override for generated screens. When empty,
    /// the code generator picks the appropriate default for the current
    /// OutputLibrary (e.g. FrameworkElement for GumForms,
    /// GraphicalUiElement for MonoGame).
    /// </summary>
    public string DefaultScreenBase { get; set; } = "";

    public OutputLibrary OutputLibrary { get; set; } = OutputLibrary.GumForms;

    /// <summary>A copy of these settings for another output library.</summary>
    internal CodeOutputProjectSettings WithOutputLibrary(OutputLibrary outputLibrary)
    {
        CodeOutputProjectSettings copy = (CodeOutputProjectSettings)MemberwiseClone();
        copy.OutputLibrary = outputLibrary;
        return copy;
    }

    public bool AdjustPixelValuesForDensity { get; set; } = false;

    public string BaseTypesNotCodeGenerated { get; set; } = string.Empty;

    /// <summary>
    /// Removed option (#8971): its output never compiled. Kept so a .codsj that still has the field loads;
    /// codegen ignores it and the next save drops it.
    /// </summary>
    [Obsolete("Ignored. The Generate Gum DataTypes Code option was removed (#8971).")]
    public bool GenerateGumDataTypes { get; set; }

    /// <summary>Never writes the removed <see cref="GenerateGumDataTypes"/> field back to the .codsj.</summary>
    public bool ShouldSerializeGenerateGumDataTypes() => false;

    /// <summary>
    /// Controls how the code generator determines the syntax version of the referenced Gum runtime.
    /// Set to <c>"*"</c> (the default) to auto-detect from the game project's Gum reference.
    /// Set to a numeric string (e.g., <c>"0"</c>, <c>"1"</c>) to override auto-detection.
    /// </summary>
    public string SyntaxVersion { get; set; } = "*";

    /// <summary>
    /// Schema version of this .codsj file. Used by
    /// <see cref="CodeOutputProjectSettingsManager"/> to run field-level
    /// migrations on load when the shape or semantics of a setting changes.
    /// <para>
    /// The C# default stays at 0 on purpose: legacy .codsj files written before
    /// this field existed have no Version entry in JSON, so they deserialize as
    /// 0 and correctly trigger <see cref="CodeOutputProjectSettingsManager.MigrateIfNeeded"/>.
    /// Raising the default to <see cref="CurrentVersion"/> would skip migration
    /// for those legacy files. New in-memory settings objects get stamped with
    /// <see cref="CurrentVersion"/> via <see cref="SetDefaults"/> instead.
    /// </para>
    /// </summary>
    public int Version { get; set; }

    internal void SetDefaults()
    {
        this.AppendFolderToNamespace = true;
        this.Version = CurrentVersion;
    }

    /// <summary>
    /// Turns every '\' in the path settings into '/', so a file saved on Windows resolves to the same
    /// folders on macOS and Linux, where '\' is a file name character (#9443). Run on save and on load.
    /// </summary>
    public void NormalizePathSeparators()
    {
        CodeProjectRoot = PathSeparators.ToForwardSlashes(CodeProjectRoot);
        GeneratedCodeFolder = PathSeparators.ToForwardSlashes(GeneratedCodeFolder);
        CustomCodeFolder = PathSeparators.ToForwardSlashes(CustomCodeFolder);
        GeneratedCodeFolderPrefix = PathSeparators.ToForwardSlashes(GeneratedCodeFolderPrefix);
        CsprojPath = PathSeparators.ToForwardSlashes(CsprojPath);
    }
}
