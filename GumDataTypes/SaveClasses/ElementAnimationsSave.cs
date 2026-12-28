using System;
using System.Collections.Generic;
#if NET5_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Gum.DataTypes;
using Gum.DataTypes.Serialization.Json;
using ToolsUtilities;

namespace Gum.StateAnimation.SaveClasses;

public class ElementAnimationsSave
{
    /// <summary>XML animation sidecar extension, as in <c>MyComponentAnimations.ganx</c>.</summary>
    public const string FileExtension = "ganx";

    /// <summary>JSON counterpart of <see cref="FileExtension"/>.</summary>
    public const string JsonFileExtension = "ganj";

    /// <summary>
    /// The <c>Animations.ganx</c> / <c>Animations.ganj</c> suffix appended to an element's file name
    /// (minus its own extension) to reach that element's animation sidecar.
    /// </summary>
    public static string GetFileNameSuffix(bool isJsonFormat) =>
        "Animations." + (isJsonFormat ? JsonFileExtension : FileExtension);

    public List<AnimationSave> Animations
    {
        get;
        set;
    } = new List<AnimationSave>();

    public string ElementName
    {
        get; set;
    } = null!;

    public ElementAnimationsSave()
    {
        Animations = new List<AnimationSave>();
    }

    /// <summary>
    /// Writes this to <paramref name="fileName"/> as XML or JSON. As with
    /// <see cref="ElementSave.Save"/> there is no content-sniffing: the target file's own extension
    /// picks the serializer, so a <c>.ganj</c> path can never receive XML.
    /// </summary>
    // Gated because this file also compiles into GumDataTypesNet6.csproj (netstandard2.0),
    // which has no trim attributes.
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Serializes ElementAnimationsSave, whose members KeepXmlMembers keeps.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
#endif
    public void Save(string fileName)
    {
        if (IsJsonFormat(fileName))
        {
            GumJsonFileSerializer.WriteToFile(fileName,
                GumAnimationJsonFileSerializer.SerializeElementAnimations(this));
        }
        else
        {
            KeepXmlMembers();
            FileManager.XmlSerialize(this, fileName);
        }
    }

    // Does nothing itself. XmlSerializer reads .ganx by reflection, and calling this keeps what it needs in a trimmed
    // build: the types' members, and each list's indexer, constructor and Add.
#if NET5_0_OR_GREATER
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(ElementAnimationsSave))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(AnimationSave))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(AnimatedStateSave))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(AnimationReferenceSave))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(NamedEventSave))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(List<AnimationSave>))]
    [DynamicDependency(nameof(List<AnimationSave>.Add), typeof(List<AnimationSave>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(List<AnimatedStateSave>))]
    [DynamicDependency(nameof(List<AnimatedStateSave>.Add), typeof(List<AnimatedStateSave>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(List<AnimationReferenceSave>))]
    [DynamicDependency(nameof(List<AnimationReferenceSave>.Add), typeof(List<AnimationReferenceSave>))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(List<NamedEventSave>))]
    [DynamicDependency(nameof(List<NamedEventSave>.Add), typeof(List<NamedEventSave>))]
#endif
    private static void KeepXmlMembers()
    {
    }

    /// <summary>
    /// Reads an <see cref="ElementAnimationsSave"/> from <paramref name="fileName"/>, picking the
    /// deserializer off the file's own extension. Symmetric with <see cref="Save"/>.
    /// </summary>
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Deserializes ElementAnimationsSave, whose members KeepXmlMembers keeps.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
#endif
    public static ElementAnimationsSave Load(string fileName)
    {
        if (IsJsonFormat(fileName))
        {
            return GumAnimationJsonFileSerializer.DeserializeElementAnimations(FileManager.FromFileText(fileName));
        }
        KeepXmlMembers();
        return RequireNoNullEntries(FileManager.XmlDeserialize<ElementAnimationsSave>(fileName));
    }

    /// <summary>
    /// Reads an <see cref="ElementAnimationsSave"/> from the contents of an animation file whose format is
    /// already known, and leaves <paramref name="stream"/> open. To read from a path, use <see cref="Load(string)"/>.
    /// </summary>
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Deserializes ElementAnimationsSave, whose members KeepXmlMembers keeps.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "XmlSerializer falls back to reflection-only serialization when dynamic code is unsupported (Native AOT), so no code is generated at runtime; the IL2026 suppression above covers the trimming side.")]
#endif
    public static ElementAnimationsSave Load(Stream stream, bool isJsonFormat)
    {
        if (isJsonFormat)
        {
            // The JSON parser rejects a byte order mark; the reader consumes it.
            using StreamReader reader = new StreamReader(
                stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: true);
            return GumAnimationJsonFileSerializer.DeserializeElementAnimations(reader.ReadToEnd());
        }
        KeepXmlMembers();
        return RequireNoNullEntries(FileManager.XmlDeserializeFromStream<ElementAnimationsSave>(stream));
    }

    /// <summary>
    /// Refuses a file with an empty entry, which JSON writes as <c>null</c> and XML as <c>xsi:nil</c>, so nothing that
    /// walks the lists meets a null. Every reader of either format returns through this.
    /// </summary>
    internal static ElementAnimationsSave RequireNoNullEntries(ElementAnimationsSave? animations)
    {
        if (animations == null)
        {
            throw new IOException("The file holds null instead of animations.");
        }
        foreach (AnimationSave? animation in animations.Animations)
        {
            if (animation == null)
            {
                throw new IOException($"\"{nameof(Animations)}\" has a null entry.");
            }
            RequireNoNull(animation.States, nameof(AnimationSave.States), animation);
            RequireNoNull(animation.Animations, nameof(AnimationSave.Animations), animation);
            RequireNoNull(animation.Events, nameof(AnimationSave.Events), animation);
        }
        return animations;
    }

    private static void RequireNoNull<T>(List<T> keyframes, string listName, AnimationSave animation) where T : class
    {
        if (keyframes.Any(keyframe => keyframe == null))
        {
            throw new IOException($"\"{listName}\" of animation \"{animation.Name}\" has a null entry.");
        }
    }

    /// <summary>
    /// True when <paramref name="fileName"/> is a <c>.ganj</c>. The single source of truth for
    /// which serializer an animation file uses.
    /// </summary>
    public static bool IsJsonFormat(string fileName) =>
        string.Equals(FileManager.GetExtension(fileName), JsonFileExtension, StringComparison.OrdinalIgnoreCase);

    public override string ToString()
    {
        return $"{ElementName} ({Animations.Count} animations)";
    }
}
