using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using Xunit;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Covers <see cref="CustomCodeNamespace"/>: reading and changing the namespace a custom code file
/// declares its partial class in, so it stays in step with the generated half (#9173).
/// </summary>
public class CustomCodeNamespaceTests
{
    private const string BlockFile =
        "using System;\n\nnamespace MyGame.Screens\n{\n    partial class TitleScreen\n    {\n        partial void CustomInitialize()\n        {\n        }\n    }\n}\n";

    private const string FileScopedFile =
        "using System;\n\nnamespace MyGame.Screens;\n\npartial class TitleScreen\n{\n    partial void CustomInitialize()\n    {\n    }\n}\n";

    private const string GlobalFile =
        "using System;\n\npartial class TitleScreen\n{\n    partial void CustomInitialize()\n    {\n    }\n}\n";

    [Theory]
    [InlineData(BlockFile, "MyGame.Screens")]
    [InlineData(FileScopedFile, "MyGame.Screens")]
    [InlineData(GlobalFile, "")]
    [InlineData("namespace A\n{\n    namespace B\n    {\n        partial class C\n        {\n        }\n    }\n}\n", "A.B")]
    [InlineData("namespace Helpers\n{\n    class Helper { }\n}\n\npartial class C\n{\n}\n", "")]
    [InlineData("class NotPartial\n{\n}\n", null)]
    public void GetDeclaredNamespace_ReturnsTheNamespaceThePartialClassIsIn(string contents, string? expected)
    {
        CustomCodeNamespace.GetDeclaredNamespace(contents).ShouldBe(expected);
    }

    [Fact]
    public void GetDeclaredNamespace_IgnoresNamespacesAndClassesInCommentsAndStrings()
    {
        string contents =
            "// namespace Commented\n" +
            "/*\nnamespace AlsoCommented\n{\n    partial class Fake { }\n}\n*/\n" +
            "namespace Real\n{\n    partial class C\n    {\n        string text = @\"\nnamespace InString\n\";\n        string other = \"partial class X\";\n        char quote = '\"';\n    }\n}\n";

        CustomCodeNamespace.GetDeclaredNamespace(contents).ShouldBe("Real");
        CustomCodeNamespace.SetNamespace(contents, "New", useFileScopedWhenAdding: true)
            .ShouldBe(contents.Replace("namespace Real", "namespace New"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetNamespace_RenamesInTheFilesOwnForm_WhateverTheSetting(bool useFileScopedWhenAdding)
    {
        CustomCodeNamespace.SetNamespace(BlockFile, "UI", useFileScopedWhenAdding)
            .ShouldBe(BlockFile.Replace("namespace MyGame.Screens", "namespace UI"));
        CustomCodeNamespace.SetNamespace(FileScopedFile, "UI", useFileScopedWhenAdding)
            .ShouldBe(FileScopedFile.Replace("namespace MyGame.Screens;", "namespace UI;"));
    }

    [Fact]
    public void SetNamespace_AddsAFileScopedNamespace_AfterTheUsings()
    {
        CustomCodeNamespace.SetNamespace(GlobalFile, "MyGame.Screens", useFileScopedWhenAdding: true)
            .ShouldBe(FileScopedFile);
    }

    [Fact]
    public void SetNamespace_AddsABlockNamespace_IndentingWhatItWraps()
    {
        CustomCodeNamespace.SetNamespace(GlobalFile, "MyGame.Screens", useFileScopedWhenAdding: false)
            .ShouldBe(BlockFile);
    }

    [Fact]
    public void SetNamespace_RemovesABlockNamespace_Unindenting()
    {
        CustomCodeNamespace.SetNamespace(BlockFile, "", useFileScopedWhenAdding: false).ShouldBe(GlobalFile);
    }

    [Fact]
    public void SetNamespace_RemovesAFileScopedNamespace_WithTheBlankLineAfterIt()
    {
        CustomCodeNamespace.SetNamespace(FileScopedFile, "", useFileScopedWhenAdding: true).ShouldBe(GlobalFile);
    }

    // Set from none, changed, cleared and changed back: every step lands where a fresh file would.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetNamespace_RoundTrips_FromNoneToChangedToClearedAndBack(bool fileScoped)
    {
        string added = CustomCodeNamespace.SetNamespace(GlobalFile, "A", fileScoped);
        string changed = CustomCodeNamespace.SetNamespace(added, "B", fileScoped);
        string changedBack = CustomCodeNamespace.SetNamespace(changed, "A", fileScoped);
        string cleared = CustomCodeNamespace.SetNamespace(changedBack, "", fileScoped);

        CustomCodeNamespace.GetDeclaredNamespace(changed).ShouldBe("B");
        changedBack.ShouldBe(added);
        cleared.ShouldBe(GlobalFile);
    }

    [Theory]
    [InlineData("\r\n", "    ")]
    [InlineData("\n", "\t")]
    [InlineData("\r\n", "  ")]
    public void SetNamespace_KeepsTheFilesLineEndingsAndIndentation(string newLine, string indent)
    {
        string global = string.Join(newLine, "using System;", "", "partial class C", "{",
            indent + "partial void CustomInitialize()", indent + "{", indent + "}", "}", "");
        string block = string.Join(newLine, "using System;", "", "namespace N", "{", indent + "partial class C", indent + "{",
            indent + indent + "partial void CustomInitialize()", indent + indent + "{", indent + indent + "}", indent + "}", "}", "");

        CustomCodeNamespace.SetNamespace(global, "N", useFileScopedWhenAdding: false).ShouldBe(block);
        CustomCodeNamespace.SetNamespace(block, "", useFileScopedWhenAdding: false).ShouldBe(global);
        CustomCodeNamespace.SetNamespace(global, "N", useFileScopedWhenAdding: true)
            .ShouldBe(global.Replace("partial class C", "namespace N;" + newLine + newLine + "partial class C"));
    }

    [Fact]
    public void SetNamespace_AddsTheNamespaceAfterUsingsInsideIf_AndBeforeTheClassesComments()
    {
        string global =
            "// File header\n#if DEBUG\nusing System.Diagnostics;\n#endif\nusing System;\n\n/// <summary>Docs.</summary>\n[System.Serializable]\npartial class C\n{\n}\n";

        CustomCodeNamespace.SetNamespace(global, "N", useFileScopedWhenAdding: true).ShouldBe(
            "// File header\n#if DEBUG\nusing System.Diagnostics;\n#endif\nusing System;\n\nnamespace N;\n\n/// <summary>Docs.</summary>\n[System.Serializable]\npartial class C\n{\n}\n");
    }

    [Fact]
    public void SetNamespace_AddsTheNamespaceAfterAClosingIf_WhenTheUsingsEndInOne()
    {
        string global = "using System;\n#if DEBUG\nusing System.Diagnostics;\n#endif\n\npartial class C\n{\n}\n";

        CustomCodeNamespace.SetNamespace(global, "N", useFileScopedWhenAdding: true)
            .ShouldBe("using System;\n#if DEBUG\nusing System.Diagnostics;\n#endif\n\nnamespace N;\n\npartial class C\n{\n}\n");
    }

    // A helper type or a second partial class in the same file moves with the element's class.
    [Fact]
    public void SetNamespace_MovesHelperTypesInTheSameFile_WithTheClass()
    {
        string block = "namespace Old\n{\n    partial class C\n    {\n    }\n\n    class Helper\n    {\n    }\n\n    partial class C\n    {\n    }\n}\n";
        string global = "partial class C\n{\n}\n\nclass Helper\n{\n}\n\npartial class C\n{\n}\n";

        CustomCodeNamespace.SetNamespace(block, "New", useFileScopedWhenAdding: false).ShouldBe(block.Replace("Old", "New"));
        CustomCodeNamespace.SetNamespace(block, "", useFileScopedWhenAdding: false).ShouldBe(global);
        CustomCodeNamespace.SetNamespace(global, "Old", useFileScopedWhenAdding: false).ShouldBe(block);
    }

    // Only the namespace holding the partial class changes; another namespace in the file is left alone.
    [Fact]
    public void SetNamespace_ChangesOnlyTheNamespaceThatHoldsTheClass()
    {
        string contents = "namespace Helpers\n{\n    class Helper { }\n}\n\nnamespace Old\n{\n    partial class C\n    {\n    }\n}\n";

        CustomCodeNamespace.SetNamespace(contents, "New", useFileScopedWhenAdding: true)
            .ShouldBe(contents.Replace("namespace Old", "namespace New"));
    }

    // A class in the global namespace beside a block namespace gets a block namespace, since the two forms cannot share a file.
    [Fact]
    public void SetNamespace_AddsABlockNamespace_WhenTheFileHasAnotherNamespace_EvenIfFileScopedIsPreferred()
    {
        string contents = "namespace Helpers\n{\n    class Helper { }\n}\n\npartial class C\n{\n}\n";

        CustomCodeNamespace.SetNamespace(contents, "N", useFileScopedWhenAdding: true)
            .ShouldBe("namespace N\n{\n    namespace Helpers\n    {\n        class Helper { }\n    }\n\n    partial class C\n    {\n    }\n}\n");
    }

    // No single line names a nested namespace, so it is left for the user (gumcli codegen still warns).
    [Fact]
    public void SetNamespace_LeavesANestedNamespaceAsItIs()
    {
        string contents = "namespace A\n{\n    namespace B\n    {\n        partial class C\n        {\n        }\n    }\n}\n";

        CustomCodeNamespace.SetNamespace(contents, "New", useFileScopedWhenAdding: true).ShouldBe(contents);
        CustomCodeNamespace.SetNamespace(contents, "", useFileScopedWhenAdding: true).ShouldBe(contents);
    }

    [Fact]
    public void SetNamespace_KeepsAMultiLineStringsLines_WhenIndentingAndUnindenting()
    {
        string global = "partial class C\n{\n    string text = @\"line one\nline two\";\n}\n";
        string block = "namespace N\n{\n    partial class C\n    {\n        string text = @\"line one\nline two\";\n    }\n}\n";

        CustomCodeNamespace.SetNamespace(global, "N", useFileScopedWhenAdding: false).ShouldBe(block);
        CustomCodeNamespace.SetNamespace(block, "", useFileScopedWhenAdding: false).ShouldBe(global);
    }

    [Fact]
    public void SetNamespace_LeavesAFileWithNoPartialClassAsItIs()
    {
        string contents = "namespace Old\n{\n    class C { }\n}\n";

        CustomCodeNamespace.SetNamespace(contents, "New", useFileScopedWhenAdding: true).ShouldBe(contents);
    }

    // Which namespace applies depends on the build's symbols, so the file's namespace is unknown and left as it is.
    [Theory]
    [InlineData("#if X\nnamespace Old.Ns;\n#else\nnamespace MyGame.Screens;\n#endif\n\npartial class C\n{\n}\n")]
    [InlineData("#if X\nnamespace Old.Ns\n#else\nnamespace MyGame.Screens\n#endif\n{\n    partial class C\n    {\n    }\n}\n")]
    public void NamespaceInsideAnIf_IsReadAsUnknown_AndLeftAsItIs(string contents)
    {
        CustomCodeNamespace.GetDeclaredNamespace(contents).ShouldBeNull();
        CustomCodeNamespace.SetNamespace(contents, "New", useFileScopedWhenAdding: true).ShouldBe(contents);
        CustomCodeNamespace.SetNamespace(contents, "", useFileScopedWhenAdding: true).ShouldBe(contents);
    }

    [Fact]
    public void SetNamespace_HandlesABraceOnTheNamespaceLine()
    {
        string contents = "namespace Old {\n    partial class C\n    {\n    }\n}\n";

        CustomCodeNamespace.SetNamespace(contents, "", useFileScopedWhenAdding: true).ShouldBe("partial class C\n{\n}\n");
    }
}
