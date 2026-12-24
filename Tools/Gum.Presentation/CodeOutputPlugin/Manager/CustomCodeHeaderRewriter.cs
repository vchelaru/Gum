using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.ProjectServices.CodeGeneration;
using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace CodeOutputPlugin.Manager;

/// <summary>What a header rewrite did, or would do.</summary>
/// <param name="Contents">The file's text after the rewrite.</param>
/// <param name="OldClassName">The class that was rewritten; null when the file has no class of the element's name.</param>
/// <param name="NewClassName">That class's name in <paramref name="Contents"/>.</param>
/// <param name="ByHand">Not null when Gum must not write <paramref name="Contents"/>, because the class is generic or has
/// <c>#if</c> in its base list. Holds the edit that <paramref name="Contents"/> does not show, or is empty.</param>
public sealed record HeaderRewrite(string Contents, string? OldClassName, string? NewClassName, string? ByHand = null);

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
    /// <param name="oldClassName">The element's class name when the file was written, when it may have changed since.</param>
    /// <returns>The updated file contents, or the same contents when the header has to be edited by hand.</returns>
    public string Rewrite(string contents, ElementSave element,
        CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings codeOutputProjectSettings,
        InheritanceLocation? previousInheritanceLocation = null, string? oldClassName = null)
    {
        HeaderRewrite rewrite = RewriteHeader(contents, element, elementSettings, codeOutputProjectSettings, previousInheritanceLocation, oldClassName);
        if (rewrite.OldClassName == null || rewrite.ByHand != null)
        {
            ToolLog.Write("codegen.customHeader", detail: $"{element.Name}: unchanged, " +
                (rewrite.OldClassName == null ? "its custom code has no class of its name" : "its class is generic or has #if in its base list"));
        }
        return rewrite.ByHand == null ? rewrite.Contents : contents;
    }

    /// <summary>
    /// <see cref="Rewrite"/>, for a caller that reports what has to be edited by hand. Only the class named
    /// <paramref name="oldClassName"/> (the element's current class name when null) is rewritten; a file with no such
    /// class is left as it is.
    /// </summary>
    public HeaderRewrite RewriteHeader(string contents, ElementSave element,
        CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings codeOutputProjectSettings,
        InheritanceLocation? previousInheritanceLocation = null, string? oldClassName = null)
    {
        string newClassName = _customCodeGenerator.GetClassName(element, element.Name, codeOutputProjectSettings);
        string className = oldClassName ?? newClassName;
        ////////////////Early Out/////////////////
        if (CustomCodeClassHeader.Find(contents, className) == null)
        {
            return new HeaderRewrite(contents, null, null);
        }
        //////////////End Early Out///////////////

        // The generated half is in this namespace (none when it is empty), so the custom half moves there too:
        // renamed in place, added in the form the generator uses, or removed.
        contents = CustomCodeNamespace.SetNamespace(contents,
            _codeGenerator.GetElementNamespace(element, elementSettings, codeOutputProjectSettings),
            _codeGenerator.ResolveUseFileScopedNamespace(codeOutputProjectSettings), className);

        contents = RewriteBases(contents, className, element, codeOutputProjectSettings,
            previousInheritanceLocation ?? codeOutputProjectSettings.InheritanceLocation, out string? byHand);
        contents = CustomCodeClassHeader.Find(contents, className)!.WithNameDeclaration(
            _customCodeGenerator.GetClassNameDeclaration(element, codeOutputProjectSettings));
        return new HeaderRewrite(contents, className, newClassName, byHand);
    }

    private string RewriteBases(string contents, string className, ElementSave element,
        CodeOutputProjectSettings codeOutputProjectSettings, InheritanceLocation writtenIn, out string? byHand)
    {
        CustomCodeClassHeader header = CustomCodeClassHeader.Find(contents, className)!;
        string? baseClass = _customCodeGenerator.GetBaseClass(element, codeOutputProjectSettings);
        string? declaredBase = codeOutputProjectSettings.InheritanceLocation == InheritanceLocation.InCustomCode ? baseClass : null;
        byHand = null;

        if (header.HasDirective && header.Bases.Count == 0)
        {
            // Which base applies depends on the build's symbols.
            if (!string.IsNullOrEmpty(declaredBase) && !header.CodeAfterName.Contains(declaredBase))
            {
                byHand = $"\nMake \"{declaredBase}\" its base class.";
            }
            return contents;
        }

        string original = contents;
        bool removed = false;
        // The custom half keeps only its own additions (interfaces) from the old list, or C# sees the base
        // class declared twice. The old list is read in the mode it was written in.
        if (writtenIn == InheritanceLocation.InCustomCode && header.Bases.Count > 0)
        {
            // Gum writes the base first in a custom header, so the old first entry is the old base, even when
            // the base element changed.
            removed = string.IsNullOrEmpty(declaredBase);
            contents = string.IsNullOrEmpty(declaredBase)
                ? header.WithBaseRemoved(header.Bases[0])
                : header.WithBaseReplaced(header.Bases[0], declaredBase);
        }
        else
        {
            if (writtenIn != InheritanceLocation.InCustomCode && !string.IsNullOrEmpty(baseClass))
            {
                // The generated half declared the base; only a base added here by hand needs removing.
                while (header.Bases.FirstOrDefault(item => NamesSameType(contents, item.Name, baseClass)) is { } duplicate)
                {
                    removed = true;
                    contents = header.WithBaseRemoved(duplicate);
                    header = CustomCodeClassHeader.Find(contents, className)!;
                }
            }
            if (!string.IsNullOrEmpty(declaredBase))
            {
                contents = header.WithBaseAdded(declaredBase);
            }
        }

        // A removal can leave a list inside #if that starts with a comma.
        if (contents != original && (header.IsGeneric || (header.HasDirective && removed)))
        {
            byHand = "";
        }
        return contents;
    }

    /// <summary>
    /// Points the custom code of <paramref name="derived"/> at its base element's current class after that element
    /// was renamed or moved. Only the base name in the element's own class declaration changes, and only when it names
    /// <paramref name="oldBaseClass"/>; a base the user wrote instead is kept.
    /// </summary>
    /// <param name="oldBaseClass">The base's qualified class name before the rename.</param>
    public HeaderRewrite RewriteRenamedBase(string contents, ElementSave derived, string oldBaseClass,
        CodeOutputProjectSettings codeOutputProjectSettings)
    {
        string className = _customCodeGenerator.GetClassName(derived, derived.Name, codeOutputProjectSettings);
        CustomCodeClassHeader? header = CustomCodeClassHeader.Find(contents, className);
        if (header == null)
        {
            return new HeaderRewrite(contents, null, null);
        }

        HeaderRewrite unchanged = new HeaderRewrite(contents, className, className);
        string? newBaseClass = _customCodeGenerator.GetBaseClass(derived, codeOutputProjectSettings);
        if (string.IsNullOrEmpty(newBaseClass))
        {
            return unchanged;
        }

        if (header.Bases.Count > 0)
        {
            // C# requires the base class to be first.
            return NamesSameType(contents, header.Bases[0].Name, oldBaseClass)
                ? unchanged with { Contents = header.WithBaseReplaced(header.Bases[0], newBaseClass), ByHand = header.IsGeneric ? "" : null }
                : unchanged;
        }

        string? conditionalBase = header.HasDirective
            ? Regex.Matches(header.CodeAfterName, @"(global::)?@?\w+(\.@?\w+)*").Select(match => match.Value)
                .FirstOrDefault(name => NamesSameType(contents, name, oldBaseClass))
            : null;
        return conditionalBase == null ? unchanged
            : unchanged with { ByHand = $"\nChange its base \"{conditionalBase}\" to \"{newBaseClass}\"." };
    }

    // Card, NS.Card and global::NS.Card all name the generated base global::NS.Card: an older stub may have
    // written the base bare or without global::. A name after global:: is complete, and one the file defines as an
    // alias is another type.
    private static bool NamesSameType(string contents, string declared, string generatedBase)
    {
        if (declared == generatedBase)
        {
            return true;
        }
        string generated = generatedBase.StartsWith(Global) ? generatedBase.Substring(Global.Length) : generatedBase;
        return !declared.StartsWith(Global) &&
            (declared == generated || generated.EndsWith("." + declared, StringComparison.Ordinal)) &&
            !CustomCodeNamespace.HasUsingAlias(contents, declared.Split('.')[0]);
    }

    private const string Global = "global::";
}
