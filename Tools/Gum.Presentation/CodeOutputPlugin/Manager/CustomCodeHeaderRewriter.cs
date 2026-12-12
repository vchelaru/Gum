using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using System;
using System.Collections.Generic;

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
        var startOfLine = CustomCodeNamespace.FindPartialClass(contents);
        ////////////////Early Out/////////////////
        if (startOfLine <= -1)
        {
            return;
        }
        //////////////End Early Out///////////////

        var endOfLine = contents.IndexOf("\n", startOfLine + 1);
        if (endOfLine > startOfLine && contents[endOfLine - 1] == '\r')
        {
            endOfLine--;
        }

        var oldClassHeader = contents.Substring(startOfLine, endOfLine - startOfLine);
        List<string> oldBases = new List<string>();

        if (oldClassHeader.Contains(":"))
        {
            var colonIndex = oldClassHeader.IndexOf(":");
            oldBases = SplitBaseList(oldClassHeader.Substring(colonIndex + 1));
        }

        contents = contents.Remove(startOfLine, endOfLine - startOfLine);

        var newHeader = _customCodeGenerator.GetClassHeader(element, codeOutputProjectSettings);
        // The custom half keeps only its own additions (interfaces) from the old list, or C# sees the base
        // class declared twice. The old list is read in the mode it was written in.
        bool headerDeclaresBase = newHeader.Contains(":");
        if (writtenIn == InheritanceLocation.InCustomCode)
        {
            // Gum writes the base first in a custom header, so the old first entry is the old base, even when
            // the base element changed. The additions follow the new base.
            if (oldBases.Count > 0)
            {
                oldBases.RemoveAt(0);
            }
        }
        else
        {
            // The generated half declared the base; only a base added here by hand needs removing.
            string? generatedBase = _customCodeGenerator.GetBaseClass(element, codeOutputProjectSettings);
            if (!string.IsNullOrEmpty(generatedBase))
            {
                oldBases.RemoveAll(oldBase => NamesSameType(oldBase, generatedBase!));
            }
        }
        if (oldBases.Count > 0)
        {
            newHeader += (headerDeclaresBase ? ", " : " : ") + string.Join(", ", oldBases);
        }
        contents = contents.Insert(startOfLine, newHeader);
    }

    // Splits at top-level commas only, so a generic base such as IFoo<A, B> stays one entry.
    private static List<string> SplitBaseList(string baseList)
    {
        List<string> bases = new List<string>();
        int depth = 0;
        int start = 0;
        for (int i = 0; i < baseList.Length; i++)
        {
            char c = baseList[i];
            if (c == '<')
            {
                depth++;
            }
            else if (c == '>')
            {
                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                bases.Add(baseList.Substring(start, i - start).Trim());
                start = i + 1;
            }
        }
        bases.Add(baseList.Substring(start).Trim());
        bases.RemoveAll(string.IsNullOrEmpty);
        return bases;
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
