using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using System;
using System.Collections.Generic;
#if NET5_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
#endif
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Serialization;
using ToolsUtilities;

namespace Gum.DataTypes;

public static class GumFileSerializer
{
    internal const string TrimSuppressionJustification =
        "Serializes only Gum.DataTypes.* save classes. GumCommon's ILLink.Descriptors.xml keeps them in full, except in a " +
        "NativeAOT build, where GumProjectSave.RequireXmlSupport throws before XmlSerializer runs.";
    internal const string AotSuppressionJustification =
        "GumProjectSave.RequireXmlSupport throws under NativeAOT before XmlSerializer runs. On Mono (iOS), which also reports " +
        "no dynamic code, XmlSerializer uses reflection only.";

    private static readonly Dictionary<Type, XmlSerializer> _compactSerializers = new();
    private static readonly Dictionary<Type, XmlSerializer> _legacyInstancesCompactSerializers = new();
    private static XmlSerializer? _gumProjectCompactSerializer;

    // Properties to serialize as XML attributes (Value intentionally excluded)
    private static readonly string[] AttributeProps =
    [
        "Type", "Name", "SetsValue", "Category", "ExposedAsName",
        "StandardizedName", "IsFile", "IsFont", "IsHiddenInPropertyGrid", "IsCustomVariable",
        "ShaderParameter"
    ];

    private static void AddVariableSaveOverrides(XmlAttributeOverrides overrides, bool suppressDefaultSetsValue = false)
    {
        foreach (var prop in AttributeProps)
        {
            XmlAttributes attrs = new XmlAttributes();
            attrs.XmlAttribute = new XmlAttributeAttribute(prop);
            if (suppressDefaultSetsValue && prop == "SetsValue")
            {
                // VariableSave.SetsValue defaults to true, but BehaviorSave.RequiredVariables/FormsProperties
                // never write it explicitly when true - suppressing it here keeps behavior save/load round trips
                // byte-identical (see issue #4080).
                attrs.XmlDefaultValue = true;
            }
            overrides.Add(typeof(VariableSave), prop, attrs);
        }
    }

    private static void AddBehaviorRequiredVariablesNameOverride(XmlAttributeOverrides overrides)
    {
        XmlAttributes attrs = new XmlAttributes();
        attrs.XmlDefaultValue = string.Empty;
        overrides.Add(typeof(StateSave), "Name", attrs);
    }

    private static void AddInstanceSaveOverrides(XmlAttributeOverrides overrides)
    {
        foreach (var member in new[] { "Name", "BaseType", "Locked", "IsSlot" })
        {
            XmlAttributes attrs = new XmlAttributes();
            attrs.XmlAttribute = new XmlAttributeAttribute(member);
            overrides.Add(typeof(InstanceSave), member, attrs);
        }

        XmlAttributes definedByBaseAttrs = new XmlAttributes();
        definedByBaseAttrs.XmlAttribute = new XmlAttributeAttribute("DefinedByBase");
        definedByBaseAttrs.XmlDefaultValue = false;
        overrides.Add(typeof(InstanceSave), "DefinedByBase", definedByBaseAttrs);
    }

    /// <summary>
    /// Full compact serializer: VariableSave and InstanceSave members as XML attributes.
    /// Use for v2 files where both variables and instances are in attribute format.
    /// </summary>
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimSuppressionJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = AotSuppressionJustification)]
#endif
    public static XmlSerializer GetCompactSerializer(Type rootType)
    {
        GumProjectSave.RequireXmlSupport(rootType.Name);
        lock (_compactSerializers)
        {
            if (_compactSerializers.TryGetValue(rootType, out var cached))
                return cached;

            bool isBehaviorSave = rootType == typeof(BehaviorSave);

            XmlAttributeOverrides overrides = new XmlAttributeOverrides();
            AddVariableSaveOverrides(overrides, suppressDefaultSetsValue: isBehaviorSave);
            AddInstanceSaveOverrides(overrides);
            if (isBehaviorSave)
            {
                AddBehaviorRequiredVariablesNameOverride(overrides);
            }

            var serializer = new XmlSerializer(rootType, overrides);
            _compactSerializers[rootType] = serializer;
            return serializer;
        }
    }

    /// <summary>
    /// Mixed serializer: VariableSave members as XML attributes, InstanceSave as child elements.
    /// Use for transitional files saved before instance compaction was introduced.
    /// </summary>
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimSuppressionJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = AotSuppressionJustification)]
#endif
    public static XmlSerializer GetLegacyInstancesCompactSerializer(Type rootType)
    {
        GumProjectSave.RequireXmlSupport(rootType.Name);
        lock (_legacyInstancesCompactSerializers)
        {
            if (_legacyInstancesCompactSerializers.TryGetValue(rootType, out var cached))
                return cached;

            XmlAttributeOverrides overrides = new XmlAttributeOverrides();
            AddVariableSaveOverrides(overrides);

            var serializer = new XmlSerializer(rootType, overrides);
            _legacyInstancesCompactSerializers[rootType] = serializer;
            return serializer;
        }
    }

#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimSuppressionJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = AotSuppressionJustification)]
#endif
    public static XmlSerializer GetGumProjectCompactSerializer()
    {
        GumProjectSave.RequireXmlSupport(nameof(GumProjectSave));
        lock (_compactSerializers)
        {
            if (_gumProjectCompactSerializer != null)
                return _gumProjectCompactSerializer;

            XmlAttributeOverrides overrides = new XmlAttributeOverrides();

            foreach (var member in new[] { "Name", "Link" })
            {
                XmlAttributes attrs = new XmlAttributes();
                attrs.XmlAttribute = new XmlAttributeAttribute(member);
                overrides.Add(typeof(ElementReference), member, attrs);
            }

            XmlAttributes linkTypeAttrs = new XmlAttributes();
            linkTypeAttrs.XmlAttribute = new XmlAttributeAttribute("LinkType");
            linkTypeAttrs.XmlDefaultValue = LinkType.ReferenceOriginal;
            overrides.Add(typeof(ElementReference), "LinkType", linkTypeAttrs);

            XmlAttributes elementTypeIgnore = new XmlAttributes();
            elementTypeIgnore.XmlIgnore = true;
            overrides.Add(typeof(ElementReference), "ElementType", elementTypeIgnore);

            XmlAttributes behaviorNameAttrs = new XmlAttributes();
            behaviorNameAttrs.XmlAttribute = new XmlAttributeAttribute("Name");
            overrides.Add(typeof(BehaviorReference), "Name", behaviorNameAttrs);

            XmlAttributes behaviorSourcePathAttrs = new XmlAttributes();
            behaviorSourcePathAttrs.XmlAttribute = new XmlAttributeAttribute("SourcePath");
            overrides.Add(typeof(BehaviorReference), "SourcePath", behaviorSourcePathAttrs);

            XmlAttributes behaviorDefaultImplementationOverrideAttrs = new XmlAttributes();
            behaviorDefaultImplementationOverrideAttrs.XmlAttribute = new XmlAttributeAttribute("DefaultImplementationOverride");
            overrides.Add(typeof(BehaviorReference), "DefaultImplementationOverride", behaviorDefaultImplementationOverrideAttrs);

            _gumProjectCompactSerializer = new XmlSerializer(typeof(GumProjectSave), overrides);
            return _gumProjectCompactSerializer;
        }
    }

    /// <summary>
    /// Returns true when <paramref name="content"/> contains attribute-style element tags
    /// that indicate a compact (v2) element or behavior file.
    /// Files with no variables or instances are indistinguishable and default to non-compact.
    /// </summary>
    private static bool IsElementContentCompact(string content) =>
        content.Contains("<Variable ")
        || content.Contains("<Instance ")
        || content.Contains("<InstanceSave ")
        || content.Contains("<FormsProperty ");

    /// <summary>
    /// Reads a file and detects whether it is in compact (v2) format or legacy (v1) format.
    /// V1 files serialize VariableSave and InstanceSave properties as child elements.
    /// V2 files serialize them as XML attributes: &lt;Variable Type="..." Name="..." /&gt;
    /// or &lt;Instance Name="..." BaseType="..." /&gt;.
    /// Files with no variables or instances are indistinguishable and default to non-compact.
    /// Returns both the file content and whether it is in compact format.
    /// </summary>
    public static (string content, bool isCompact) ReadAndDetectFormat(string fileName)
    {
        string content = FileManager.FromFileText(fileName);
        return (content, IsElementContentCompact(content));
    }

    /// <summary>
    /// Deserializes an <see cref="ElementSave"/> subtype from already-loaded XML text,
    /// selecting compact or legacy XML deserialization based on the content and project version.
    /// </summary>
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimSuppressionJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = AotSuppressionJustification)]
#endif
    public static T DeserializeElementSave<T>(string content, int projectVersion) where T : ElementSave, new()
    {
        GumProjectSave.RequireXmlSupport(typeof(T).Name);
        if (projectVersion >= (int)GumProjectSave.GumxVersions.AttributeVersion)
        {
            if (IsElementContentCompact(content))
            {
                bool hasLegacyInstances = content.Contains("<Instance>");
                var serializer = hasLegacyInstances
                    ? GetLegacyInstancesCompactSerializer(typeof(T))
                    : GetCompactSerializer(typeof(T));
                using var reader = new StringReader(content);
                return RequireUsableEntries((T?)serializer.Deserialize(reader), isJsonFormat: false);
            }
        }

        return RequireUsableEntries(FileManager.XmlDeserializeFromStream<T>(
            new MemoryStream(Encoding.UTF8.GetBytes(content))), isJsonFormat: false);
    }

    /// <summary>
    /// Refuses an element file with an entry the rest of Gum cannot use, with an error that names the file and the entry.
    /// Every reader of either format returns through this. An empty state, category, instance or event is not
    /// refused: Gum loads those.
    /// </summary>
    internal static T RequireUsableEntries<T>(T? element, bool isJsonFormat) where T : ElementSave
    {
        if (element == null)
        {
            throw new IOException("The file holds null instead of an element.");
        }

        foreach (StateSave state in element.States)
        {
            RequireNamedVariables(state, null, element, isJsonFormat);
        }
        foreach (StateSaveCategory category in element.Categories)
        {
            foreach (StateSave state in category.States)
            {
                RequireNamedVariables(state, category, element, isJsonFormat);
            }
        }
        // A Screen or standard element with an empty entry here loads and checks without a problem, so it is not refused.
        if (element is ComponentSave && element.Behaviors.Any(behavior => behavior == null))
        {
            throw UnusableEntry(element, isJsonFormat, $"\"{nameof(ElementSave.Behaviors)}\" has an empty entry.");
        }
        if (element.AnimationFiles.Any(file => file == null))
        {
            throw UnusableEntry(element, isJsonFormat, $"\"{nameof(ElementSave.AnimationFiles)}\" has an empty entry.");
        }
        return element;
    }

    private static void RequireNamedVariables(StateSave state, StateSaveCategory? category, ElementSave element, bool isJsonFormat)
    {
        foreach (VariableSave variable in state.Variables)
        {
            // XmlSerializer reads an xsi:nil entry of an unwrapped list as an object with nothing set.
            if (variable.Name == null)
            {
                string where = category == null ? "" : $" in the category \"{category.Name}\"";
                throw UnusableEntry(element, isJsonFormat, $"the state \"{state.Name}\"{where} has a Variable without a name.");
            }
        }
    }

    private static IOException UnusableEntry(ElementSave element, bool isJsonFormat, string problem) =>
        new IOException($"{ElementReference.GetQualifiedName(element, element.Name)}.{element.GetFileExtension(isJsonFormat)}: {problem}");

    /// <summary>
    /// Refuses a project file with a screen, component or standard element reference that has no name, with an error
    /// that names the file and the list, as <see cref="RequireUsableEntries"/> does for an element file.
    /// </summary>
    internal static GumProjectSave RequireNamedReferences(GumProjectSave? project, string fileName)
    {
        if (project == null)
        {
            throw new IOException($"{Path.GetFileName(fileName)}: the file holds null instead of a project.");
        }
        RequireNamed(project.ScreenReferences, "ScreenReference", fileName);
        RequireNamed(project.ComponentReferences, "ComponentReference", fileName);
        RequireNamed(project.StandardElementReferences, "StandardElementReference", fileName);
        return project;
    }

    private static void RequireNamed(List<ElementReference> references, string entryName, string fileName)
    {
        if (references.Any(reference => reference.Name == null))
        {
            throw new IOException($"{Path.GetFileName(fileName)}: a {entryName} has no name.");
        }
    }

    /// <summary>
    /// Deserializes a <see cref="BehaviorSave"/> from already-loaded XML text,
    /// selecting compact or legacy XML deserialization based on the content and project version.
    /// </summary>
#if NET5_0_OR_GREATER
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TrimSuppressionJustification)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = AotSuppressionJustification)]
#endif
    public static BehaviorSave? DeserializeBehaviorSave(string content, int projectVersion)
    {
        GumProjectSave.RequireXmlSupport(nameof(BehaviorSave));
        if (projectVersion >= (int)GumProjectSave.GumxVersions.AttributeVersion)
        {
            if (IsElementContentCompact(content))
            {
                bool hasLegacyInstances = content.Contains("<InstanceSave>");
                var serializer = hasLegacyInstances
                    ? GetLegacyInstancesCompactSerializer(typeof(BehaviorSave))
                    : GetCompactSerializer(typeof(BehaviorSave));
                using var reader = new StringReader(content);
                return (BehaviorSave?)serializer.Deserialize(reader);
            }
        }

        return FileManager.XmlDeserializeFromStream<BehaviorSave>(
            new MemoryStream(Encoding.UTF8.GetBytes(content)));
    }
}
