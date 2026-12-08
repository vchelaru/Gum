using System.Text.RegularExpressions;

namespace Gum.RepoHygiene.Tests;

/// <summary>
/// The design tokens docs page shows the sample token file inline and offers it as a download; the two copies must match.
/// </summary>
public class DesignTokenSampleDocsTests
{
    [Fact]
    public void InlineJson_MatchesDownloadableSampleFile()
    {
        string page = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "docs", "gum-tool", "design-tokens.md"));
        string sample = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot, "docs", ".gitbook", "assets", "Brand.tokens.json"));

        Match block = Regex.Match(Normalize(page), @"^( *)```json\n(.*?)\n\1```", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(block.Success, "design-tokens.md has no ```json block");
        string indent = block.Groups[1].Value;
        string inline = string.Join("\n", block.Groups[2].Value.Split('\n')
            .Select(line => line.StartsWith(indent, StringComparison.Ordinal) ? line.Substring(indent.Length) : line));

        Assert.Equal(Normalize(sample).TrimEnd('\n'), inline);
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n");
}
