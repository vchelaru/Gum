using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using System;
using System.Linq;

namespace CodeOutputPlugin.Manager;

/// <summary>
/// Rewrites the namespace and partial class declarations in an element's custom code file so they
/// match the element's current identity (name, containing folder, base type) and code settings.
/// Used when an element is renamed or moved, when a code file migration moves its custom code, and
/// when a namespace or inheritance settings change leaves its header stale.
/// </summary>
public class CustomCodeHeaderRewriter
{
    private readonly CodeGenerator _codeGenerator;
    private readonly CustomCodeGenerator _customCodeGenerator;

    public CustomCodeHeaderRewriter(CodeGenerator codeGenerator, CustomCodeGenerator customCodeGenerator)
    {
        _codeGenerator = codeGenerator;
        _customCodeGenerator = customCodeGenerator;
    }

    /// <param name="previousInheritanceLocation">The inheritance mode the file was written in, which says how to
    /// read its base list. Null when unknown; the list is then read in the current mode.</param>
    /// <returns>The updated file contents.</returns>
    public string Rewrite(string contents, ElementSave element,
        CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings codeOutputProjectSettings,
        InheritanceLocation? previousInheritanceLocation = null)
    {
        RenameNamespaceInCode(element, elementSettings, codeOutputProjectSettings, ref contents);
        RenameClassInCode(element, codeOutputProjectSettings,
            previousInheritanceLocation ?? codeOutputProjectSettings.InheritanceLocation, ref contents);
        return contents;
    }

    private void RenameNamespaceInCode(ElementSave element, CodeOutputElementSettings? elementSettings,
        CodeOutputProjectSettings codeOutputProjectSettings, ref string contents)
    {
        var newNamespace = _codeGenerator.GetElementNamespace(element, elementSettings, codeOutputProjectSettings);

        // The generated half is in newNamespace (none when it is empty), so the custom half moves there too:
        // renamed in place, added in the form the generator uses, or removed.
        contents = CustomCodeNamespace.SetNamespace(contents, newNamespace,
            _codeGenerator.ResolveUseFileScopedNamespace(codeOutputProjectSettings));
    }

    private void RenameClassInCode(ElementSave element, CodeOutputProjectSettings codeOutputProjectSettings,
        InheritanceLocation writtenIn, ref string contents)
    {
        CustomCodeClassHeader? header = CustomCodeClassHeader.Find(contents);
        ////////////////Early Out/////////////////
        if (header == null)
        {
            return;
        }
        //////////////End Early Out///////////////

        string? baseClass = _customCodeGenerator.GetBaseClass(element, codeOutputProjectSettings);
        string? declaredBase = codeOutputProjectSettings.InheritanceLocation == InheritanceLocation.InCustomCode ? baseClass : null;

        // The custom half keeps only its own additions (interfaces) from the old list, or C# sees the base
        // class declared twice. The old list is read in the mode it was written in.
        if (writtenIn == InheritanceLocation.InCustomCode && header.Bases.Count > 0)
        {
            // Gum writes the base first in a custom header, so the old first entry is the old base, even when
            // the base element changed.
            contents = string.IsNullOrEmpty(declaredBase)
                ? header.WithBaseRemoved(header.Bases[0])
                : header.WithBaseReplaced(header.Bases[0], declaredBase);
        }
        else
        {
            if (writtenIn != InheritanceLocation.InCustomCode && !string.IsNullOrEmpty(baseClass))
            {
                // The generated half declared the base; only a base added here by hand needs removing.
                while (header.Bases.FirstOrDefault(item => NamesSameType(item.Name, baseClass)) is { } duplicate)
                {
                    contents = header.WithBaseRemoved(duplicate);
                    header = CustomCodeClassHeader.Find(contents)!;
                }
            }
            if (!string.IsNullOrEmpty(declaredBase))
            {
                contents = header.WithBaseAdded(declaredBase);
            }
        }

        contents = CustomCodeClassHeader.Find(contents)!.WithNameDeclaration(
            _customCodeGenerator.GetClassNameDeclaration(element, codeOutputProjectSettings));
    }

    /// <summary>
    /// Points the custom code of <paramref name="derived"/> at its base element's current class after that element
    /// was renamed or moved. Only the base name in the class declaration changes, and only when it names
    /// <paramref name="oldBaseClass"/>; a base the user wrote instead is kept.
    /// </summary>
    /// <param name="oldBaseClass">The base's qualified class name before the rename.</param>
    /// <returns>The updated file contents.</returns>
    public string RewriteRenamedBase(string contents, ElementSave derived, string oldBaseClass,
        CodeOutputProjectSettings codeOutputProjectSettings)
    {
        CustomCodeClassHeader? header = CustomCodeClassHeader.Find(contents);
        string? newBaseClass = _customCodeGenerator.GetBaseClass(derived, codeOutputProjectSettings);

        // C# requires the base class to be first.
        return header != null && header.Bases.Count > 0 && !string.IsNullOrEmpty(newBaseClass) &&
            NamesSameType(header.Bases[0].Name, oldBaseClass)
            ? header.WithBaseReplaced(header.Bases[0], newBaseClass)
            : contents;
    }

    // Card, NS.Card and global::NS.Card all name the generated base global::NS.Card: an older stub may have
    // written the base bare or without global::.
    private static bool NamesSameType(string oldBase, string generatedBase)
    {
        string old = WithoutGlobal(oldBase);
        string generated = WithoutGlobal(generatedBase);
        return old == generated || generated.EndsWith("." + old, StringComparison.Ordinal);
    }

    private static string WithoutGlobal(string typeName) =>
        typeName.StartsWith("global::") ? typeName.Substring("global::".Length) : typeName;
}
