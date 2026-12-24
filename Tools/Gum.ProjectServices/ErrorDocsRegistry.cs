using System.Collections.Generic;

namespace Gum.ProjectServices;

/// <inheritdoc/>
public class ErrorDocsRegistry : IErrorDocsRegistry
{
    private const string UrlPrefix = "https://docs.flatredball.com/gum/";

    private readonly Dictionary<string, string> _docPaths;

    public ErrorDocsRegistry()
    {
        _docPaths = new Dictionary<string, string>
        {
            ["GUM0001"] = "gum-tool/gum-elements/behaviors#behavior-instance-requirements",
            ["GUM0002"] = "gum-tool/gum-elements/states/categories#gum0002-variable-reference-conflicts-with-explicit-set",
            ["GUM0003"] = "gum-tool/gum-elements/states/categories#gum0003-category-state-sets-its-own-category-selector",
            ["GUM0004"] = "gum-tool/project-files#missing-source-files-gum0004",
            ["GUM0005"] = "gum-tool/code-tab/orphaned-code-files",
            ["GUM0006"] = "gum-tool/project-files#missing-referenced-external-file-gum0006",
            ["GUM0007"] = "gum-tool/project-files#invalid-enum-variable-value-gum0007",
            ["GUM0008"] = "gum-tool/project-files#file-name-case-mismatch-gum0008",
            ["GUM0009"] = "gum-tool/gum-elements/general-properties/variable-references#missing-reference-target-gum0009",
            ["GUM0010"] = "gum-tool/project-files#font-range-entry-that-matches-no-font-gum0010",
            ["GUM0011"] = "gum-tool/project-files#invalid-font-range-gum0011",
            ["GUM0012"] = "gum-tool/project-files#text-outside-its-font-range-gum0012",
            ["GUM0013"] = "gum-tool/gum-elements/general-properties/variable-references#circular-references-gum0013",
            ["GUM0014"] = "gum-tool/gum-elements/general-properties/base-type-inheritance#circular-base-types-gum0014",
            ["GUM0015"] = "gum-tool/gum-elements/general-properties/base-type-inheritance#component-with-no-base-type-gum0015",
            ["GUM0016"] = "gum-tool/gum-elements/general-properties/base-type-inheritance#missing-base-instance-gum0016",
            ["GUM0018"] = "gum-tool/gum-elements/general-properties/base-type-inheritance#component-containing-itself-gum0018",
            ["GUM0019"] = "gum-tool/project-files#value-that-does-not-fit-its-type-gum0019",
            ["GUM0020"] = "gum-tool/project-files#duplicate-names-gum0020-gum0021-gum0022",
            ["GUM0021"] = "gum-tool/project-files#duplicate-names-gum0020-gum0021-gum0022",
            ["GUM0022"] = "gum-tool/project-files#duplicate-names-gum0020-gum0021-gum0022",
            ["GUM0023"] = "gum-tool/project-files#element-referenced-twice-gum0023",
            ["GUM0024"] = "gum-tool/project-files#parents-that-form-a-loop-gum0024",
            ["GUM0025"] = "gum-tool/project-files#screen-used-as-a-type-gum0025",
            ["GUM0026"] = "gum-tool/project-files#state-the-category-does-not-have-gum0026",
            ["GUM0027"] = "gum-tool/project-files#variable-of-an-instance-that-does-not-exist-gum0027",
            ["GUM0028"] = "gum-tool/project-files#variable-with-an-unknown-type-gum0028",
            ["GUM0030"] = "gum-tool/gum-elements/general-properties/base-type-inheritance#unknown-base-type-gum0030",
            ["GUM0031"] = "gum-tool/project-files#behavior-file-missing-gum0031",
            ["GUM0032"] = "gum-tool/project-files#missing-behavior-gum0032",
            ["GUM0033"] = "gum-tool/project-files#behavior-variable-requirements-gum0033",
            ["GUM0034"] = "gum-tool/project-files#parent-that-does-not-exist-gum0034",
            ["GUM0035"] = "gum-tool/project-files#instance-of-a-missing-type-gum0035",
            ["GUM0036"] = "gum-tool/project-files#state-variable-without-the-state-suffix-gum0036",
            ["GUM0037"] = "gum-tool/project-files#animation-chain-offsets-with-a-non-center-origin-gum0037",
            ["GUM0038"] = "gum-tool/project-files#malformed-element-file-gum0038",
            ["GUM0039"] = "gum-tool/project-files#element-file-load-problem-gum0039",
            ["GUM0040"] = "gum-tool/project-files#ignored-file-content-gum0040",
            ["GUM0041"] = "gum-tool/project-files#git-conflict-markers-gum0041",
            ["GUM0042"] = "gum-tool/project-files#unreadable-animation-file-gum0042",
            ["GUM0043"] = "gum-tool/project-files#animation-keyframe-that-uses-a-missing-state-or-animation-gum0043-gum0044",
            ["GUM0044"] = "gum-tool/project-files#animation-keyframe-that-uses-a-missing-state-or-animation-gum0043-gum0044",
            ["GUM0045"] = "gum-tool/project-files#category-name-collision-in-generated-code-gum0045",
            ["GUM0046"] = "gum-tool/project-files#forms-component-with-an-unsupported-base-type-gum0046",
            ["GUM0047"] = "gum-tool/gum-elements/general-properties/variable-references#reference-that-cannot-be-evaluated-gum0047",
            ["GUM0048"] = "gum-tool/project-files#stale-parent-variable-gum0048",
            ["GUM0049"] = "gum-tool/project-files#component-variable-naming-a-missing-component-gum0049",
            ["GUM0050"] = "gum-tool/project-files#visible-sprite-or-nineslice-with-no-texture-gum0050",
            ["GUM0051"] = "gum-tool/design-tokens#design-token-with-no-value-gum0051",
            ["GUM0052"] = "gum-tool/gum-elements/general-properties/variable-references#rows-that-set-the-same-variable-gum0052",
            ["GUM0053"] = "gum-tool/design-tokens#token-file-with-a-problem-gum0053",
            ["GUM0054"] = "gum-tool/project-files#behavior-default-naming-a-missing-component-gum0054",
            ["GUM0055"] = "gum-tool/gum-elements/general-properties/variable-references#reference-that-sets-a-missing-variable-gum0055",
            ["GUM0056"] = "gum-tool/project-files#check-that-failed-gum0056",
            ["GUM0057"] = "gum-tool/project-files#animation-keyframe-without-a-name-gum0057",
            ["GUM0058"] = "gum-tool/project-files#unreadable-code-settings-file-gum0058",
        };
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> AllCodes => _docPaths.Keys;

    /// <inheritdoc/>
    public string? GetDocPath(string code)
    {
        return _docPaths.TryGetValue(code, out string? path) ? path : null;
    }

    /// <inheritdoc/>
    public string? GetUrl(string code)
    {
        string? path = GetDocPath(code);
        if (path == null)
        {
            return null;
        }
        return UrlPrefix + path;
    }
}
