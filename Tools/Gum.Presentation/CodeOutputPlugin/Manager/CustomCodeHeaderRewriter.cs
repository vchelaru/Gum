using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ToolsUtilities;

namespace CodeOutputPlugin.Manager;

/// <summary>What a header rewrite did, or what the user has to do instead.</summary>
/// <param name="Contents">The file's text after the rewrite; the original text when it has to be edited by hand.</param>
/// <param name="Edits">The header lines that changed, or that the user has to change; empty for none.</param>
/// <param name="WhyByHand">Why Gum does not edit this file, or null when it does.</param>
/// <param name="HasClass">False when the file has no partial class.</param>
public sealed record HeaderRewrite(string Contents, string Edits, string? WhyByHand = null, bool HasClass = true);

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

    /// <summary>Rewrites the header of the element's class in <paramref name="contents"/>.</summary>
    /// <param name="contents">The custom code file's text.</param>
    /// <param name="element">The element the file belongs to.</param>
    /// <param name="elementSettings">The element's code settings.</param>
    /// <param name="codeOutputProjectSettings">The project's code settings.</param>
    /// <param name="previousInheritanceLocation">The inheritance mode the file was written in, which says how to
    /// read its base list. Null when unknown; the list is then read in the current mode.</param>
    /// <param name="oldClassNames">The names the element's class may still have in the file, likeliest first, besides
    /// its current one.</param>
    /// <param name="oldNamespace">The namespace the class was generated in when the file was written, if it may have changed.</param>
    /// <param name="oldBaseClasses">The qualified base classes the class may still have in the file, besides its current one.</param>
    public HeaderRewrite Rewrite(string contents, ElementSave element,
        CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings codeOutputProjectSettings,
        InheritanceLocation? previousInheritanceLocation = null, IReadOnlyList<string>? oldClassNames = null, string? oldNamespace = null,
        IReadOnlyList<string>? oldBaseClasses = null)
    {
        string className = _customCodeGenerator.GetClassName(element, element.Name, codeOutputProjectSettings);
        string classNamespace = _codeGenerator.GetElementNamespace(element, elementSettings, codeOutputProjectSettings);
        CustomCodeClassLocator.Location location = CustomCodeClassLocator.Find(contents,
            (oldClassNames ?? Array.Empty<string>()).Append(className), new[] { oldNamespace ?? classNamespace, classNamespace });
        ////////////////Early Out/////////////////
        if (location.IsAmbiguous)
        {
            string header = _customCodeGenerator.GetClassHeader(element, codeOutputProjectSettings);
            string place = classNamespace.Length == 0 ? "outside any namespace" : $"in \"namespace {classNamespace}\"";
            return new HeaderRewrite(contents, $"\n\nDeclare the element's class as \"{header}\" {place}.", Ambiguous);
        }
        if (location.Declarations.Count == 0)
        {
            return new HeaderRewrite(contents, "", HasClass: false);
        }
        //////////////End Early Out///////////////

        string updated = contents;
        foreach (int declaration in location.Declarations)
        {
            // The generated half is in this namespace (none when it is empty), so the custom half moves there too:
            // renamed in place, added in the form the generator uses, or removed.
            updated = CustomCodeNamespace.SetNamespace(updated, classNamespace,
                _codeGenerator.ResolveUseFileScopedNamespace(codeOutputProjectSettings), declaration);
        }
        updated = RewriteBases(updated, location.Declarations, element, codeOutputProjectSettings,
            previousInheritanceLocation ?? codeOutputProjectSettings.InheritanceLocation,
            oldBaseClasses ?? Array.Empty<string>(), out string? byHand, out string whyByHand);
        string nameDeclaration = _customCodeGenerator.GetClassNameDeclaration(element, codeOutputProjectSettings);
        foreach (int declaration in location.Declarations)
        {
            updated = CustomCodeClassHeader.At(updated, declaration).WithNameDeclaration(nameDeclaration);
        }
        return CreateRewrite(contents, updated, location.Declarations, byHand, whyByHand);
    }

    /// <summary>
    /// The names the class of <paramref name="element"/> may have in <paramref name="file"/>, which can have been
    /// generated for another output library. The one that file is named after comes first.
    /// </summary>
    public IReadOnlyList<string> GetClassNamesInFile(ElementSave element, FilePath file, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        // A file name leaves out the _ or @ that makes a class name valid.
        string fileName = Path.GetFileNameWithoutExtension(file.FullPath);
        return _customCodeGenerator.GetClassNamesInEveryLibrary(element, codeOutputProjectSettings)
            .OrderByDescending(name => name.EndsWith(fileName, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The base classes of <paramref name="element"/> in a file generated for any output library.</summary>
    public IReadOnlyList<string> GetBaseClassesInEveryLibrary(ElementSave element, CodeOutputProjectSettings codeOutputProjectSettings) =>
        _customCodeGenerator.GetBaseClassesInEveryLibrary(element, codeOutputProjectSettings);

    /// <summary>The base class <paramref name="element"/> has with these settings, or null.</summary>
    public string? GetBaseClass(ElementSave element, CodeOutputProjectSettings codeOutputProjectSettings) =>
        _customCodeGenerator.GetBaseClass(element, codeOutputProjectSettings);

    /// <param name="byHand">Not null when the user has to make the edits; holds one that <paramref name="updated"/> does
    /// not show, or is empty.</param>
    private static HeaderRewrite CreateRewrite(string contents, string updated, IReadOnlyList<int> declarations, string? byHand, string whyByHand)
    {
        List<string> edits = new List<string>();
        foreach (int declaration in declarations)
        {
            string oldNamespace = NamespaceLine(contents, declaration);
            string newNamespace = NamespaceLine(updated, declaration);
            if (oldNamespace != newNamespace)
            {
                edits.Add(oldNamespace.Length == 0 ? $"\nAdd \"{newNamespace}\"."
                    : newNamespace.Length == 0 ? $"\nRemove \"{oldNamespace}\"."
                    : $"\nChange \"{oldNamespace}\" to \"{newNamespace}\".");
            }
        }
        foreach (int declaration in declarations)
        {
            string oldClass = CustomCodeClassHeader.At(contents, declaration).Text;
            string newClass = CustomCodeClassHeader.At(updated, declaration).Text;
            if (oldClass != newClass)
            {
                edits.Add($"\nChange \"{oldClass}\" to \"{newClass}\".");
            }
        }
        string allEdits = string.Concat(edits.Distinct()) + byHand;
        return new HeaderRewrite(byHand == null ? updated : contents, allEdits.Length == 0 ? "" : "\n" + allEdits,
            byHand == null ? null : whyByHand);
    }

    private static string NamespaceLine(string contents, int declaration)
    {
        string? name = CustomCodeNamespace.GetDeclaredNamespace(contents, declaration);
        return string.IsNullOrEmpty(name) ? "" : "namespace " + name;
    }

    private string RewriteBases(string contents, IReadOnlyList<int> declarations, ElementSave element,
        CodeOutputProjectSettings codeOutputProjectSettings, InheritanceLocation writtenIn,
        IReadOnlyList<string> oldBaseClasses, out string? byHand, out string whyByHand)
    {
        string? baseClass = _customCodeGenerator.GetBaseClass(element, codeOutputProjectSettings);
        string? declaredBase = codeOutputProjectSettings.InheritanceLocation == InheritanceLocation.InCustomCode ? baseClass : null;
        bool declaresBase = false;
        bool isByHand = false;
        whyByHand = NotEdited;

        // The custom half keeps only its own additions (interfaces) from the old list, or C# sees the base
        // class declared twice. The old list is read in the mode it was written in.
        if (writtenIn == InheritanceLocation.InCustomCode)
        {
            foreach (int declaration in FindDeclarationsWithBase(contents, declarations,
                oldBaseClasses.Append(baseClass).Where(name => !string.IsNullOrEmpty(name)).ToList()!))
            {
                CustomCodeClassHeader header = CustomCodeClassHeader.At(contents, declaration);
                contents = string.IsNullOrEmpty(declaredBase)
                    ? header.WithBaseRemoved(header.Bases[0])
                    : header.WithBaseReplaced(header.Bases[0], declaredBase);
                declaresBase = true;
                // A removal can leave a list inside #if that starts with a comma.
                isByHand |= (header.IsGeneric && header.Bases[0].Name != declaredBase) || (header.HasDirective && string.IsNullOrEmpty(declaredBase));
            }

            if (!declaresBase && declarations.Count > 1 &&
                FindPossibleBase(contents, declarations, !string.IsNullOrEmpty(declaredBase), codeOutputProjectSettings) is { } possibleBase)
            {
                byHand = string.IsNullOrEmpty(declaredBase)
                    ? $"\nRemove its base \"{possibleBase}\"."
                    : $"\nMake \"{declaredBase}\" its base class, instead of \"{possibleBase}\" if that is its old one.";
                whyByHand = "The class is declared more than once, and Gum can't tell which declaration names its old base class.";
                return contents;
            }
        }
        else if (!string.IsNullOrEmpty(baseClass))
        {
            // The generated half declared the base; only a base added here by hand needs removing.
            foreach (int declaration in declarations)
            {
                CustomCodeClassHeader header = CustomCodeClassHeader.At(contents, declaration);
                while (header.Bases.FirstOrDefault(item => NamesSameType(contents, item.Name, baseClass)) is { } duplicate)
                {
                    contents = header.WithBaseRemoved(duplicate);
                    header = CustomCodeClassHeader.At(contents, declaration);
                    isByHand |= header.IsGeneric || header.HasDirective;
                }
            }
        }

        byHand = isByHand ? "" : null;
        if (!declaresBase && !string.IsNullOrEmpty(declaredBase))
        {
            List<CustomCodeClassHeader> headers = declarations.Select(declaration => CustomCodeClassHeader.At(contents, declaration)).ToList();
            if (!headers.Any(HasConditionalList))
            {
                contents = headers[0].WithBaseAdded(declaredBase);
                byHand = isByHand || headers[0].IsGeneric ? "" : null;
            }
            // Which base applies depends on the build's symbols.
            else if (!headers.Any(header => header.CodeAfterName.Contains(declaredBase)))
            {
                byHand = $"\nMake \"{declaredBase}\" its base class.";
            }
        }
        return contents;
    }

    private static bool HasConditionalList(CustomCodeClassHeader header) => header.HasDirective && header.Bases.Count == 0;

    // Gum writes the base first in a custom header, so a single declaration's first entry is the old base, even when it is
    // none of the known ones. Of several declarations, some can list only interfaces, so the entry has to name a known base;
    // the class name alone is enough when no entry matches in full, since the base's namespace may have changed.
    private static List<int> FindDeclarationsWithBase(string contents, IReadOnlyList<int> declarations, List<string> knownBases)
    {
        List<(int Declaration, string Name)> firstEntries = GetFirstEntries(contents, declarations);
        if (declarations.Count > 1)
        {
            List<(int Declaration, string Name)> known = firstEntries
                .Where(item => knownBases.Any(name => NamesSameType(contents, item.Name, name))).ToList();
            firstEntries = known.Count > 0 ? known
                : firstEntries.Where(item => knownBases.Any(name => SimpleName(name) == SimpleName(item.Name))).ToList();
        }
        return firstEntries.Select(item => item.Declaration).ToList();
    }

    // For a class with several declarations, none of which names a known base: an entry that may be a base class, so that
    // adding another could declare two. An entry on the first declaration is where the base would go; one on another
    // declaration counts only when it names an element's class.
    private string? FindPossibleBase(string contents, IReadOnlyList<int> declarations, bool addsBase,
        CodeOutputProjectSettings codeOutputProjectSettings)
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        HashSet<string> elementClasses = project == null ? new HashSet<string>()
            : project.Screens.Cast<ElementSave>().Concat(project.Components)
                .Select(item => SimpleName(_customCodeGenerator.GetClassName(item, item.Name, codeOutputProjectSettings))).ToHashSet();
        return GetFirstEntries(contents, declarations)
            .Where(item => (addsBase && item.Declaration == declarations[0]) || elementClasses.Contains(SimpleName(item.Name)))
            .Select(item => item.Name).FirstOrDefault();
    }

    private static List<(int Declaration, string Name)> GetFirstEntries(string contents, IReadOnlyList<int> declarations) => declarations
        .Select(declaration => (Declaration: declaration, CustomCodeClassHeader.At(contents, declaration).Bases))
        .Where(item => item.Bases.Count > 0)
        .Select(item => (item.Declaration, item.Bases[0].Name)).ToList();

    private static string SimpleName(string name) => name.Substring(name.LastIndexOfAny(new[] { '.', ':' }) + 1).TrimStart('@');

    /// <summary>
    /// Points the custom code of <paramref name="derived"/> at its base element's current class after that element
    /// was renamed or moved. Only the base name in the element's own class declarations changes, and only when it names
    /// <paramref name="oldBaseClass"/>; a base the user wrote instead is kept.
    /// </summary>
    /// <param name="contents">The custom code file's text.</param>
    /// <param name="derived">The element the file belongs to.</param>
    /// <param name="elementSettings">That element's code settings.</param>
    /// <param name="oldBaseClass">The base's qualified class name before the rename.</param>
    /// <param name="codeOutputProjectSettings">The project's code settings.</param>
    public HeaderRewrite RewriteRenamedBase(string contents, ElementSave derived, CodeOutputElementSettings? elementSettings,
        string oldBaseClass, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        CustomCodeClassLocator.Location location = CustomCodeClassLocator.Find(contents,
            new[] { _customCodeGenerator.GetClassName(derived, derived.Name, codeOutputProjectSettings) },
            new[] { _codeGenerator.GetElementNamespace(derived, elementSettings, codeOutputProjectSettings) });
        string? newBaseClass = _customCodeGenerator.GetBaseClass(derived, codeOutputProjectSettings);
        if (location.IsAmbiguous && !string.IsNullOrEmpty(newBaseClass))
        {
            // Only a file that names the old base has anything to change.
            string? named = CustomCodeNamespace.GetPartialClasses(contents)
                .Select((_, declaration) => FindOldBase(CustomCodeClassHeader.At(contents, declaration)))
                .FirstOrDefault(name => name != null);
            return named == null ? new HeaderRewrite(contents, "")
                : new HeaderRewrite(contents, $"\n\nIn the element's class, change the base \"{named}\" to \"{newBaseClass}\".", Ambiguous);
        }
        if (location.Declarations.Count == 0 || string.IsNullOrEmpty(newBaseClass))
        {
            return new HeaderRewrite(contents, "", HasClass: location.Declarations.Count > 0 || location.IsAmbiguous);
        }

        string updated = contents;
        string? byHand = null;
        foreach (int declaration in location.Declarations)
        {
            CustomCodeClassHeader header = CustomCodeClassHeader.At(updated, declaration);
            if (FindOldBase(header) is not { } oldBase)
            {
                continue;
            }
            if (HasConditionalList(header))
            {
                byHand += $"\nChange its base \"{oldBase}\" to \"{newBaseClass}\".";
                continue;
            }
            updated = header.WithBaseReplaced(header.Bases[0], newBaseClass);
            byHand = header.IsGeneric ? byHand ?? "" : byHand;
        }
        return CreateRewrite(contents, updated, location.Declarations, byHand, NotEdited);

        // C# requires the base class to be first.
        string? FindOldBase(CustomCodeClassHeader header) =>
            (HasConditionalList(header)
                ? Regex.Matches(header.CodeAfterName, @"(global::)?@?\w+(\.@?\w+)*").Select(match => match.Value)
                : header.Bases.Take(1).Select(item => item.Name))
            .FirstOrDefault(name => NamesSameType(contents, name, oldBaseClass));
    }

    private const string NotEdited = "The class is generic or has #if in its base list, which Gum does not edit.";

    private const string Ambiguous = "The file declares several partial classes, and Gum can't tell which one is this element's.";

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
