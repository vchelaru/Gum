namespace Gum.ProjectServices.SvgExport;

/// <summary>
/// Parameters for an SVG export operation. A Component with neither <see cref="ElementRenderRequest.Width"/> nor
/// <see cref="ElementRenderRequest.Height"/> set is exported at its own laid-out size.
/// </summary>
public class SvgExportRequest : ElementRenderRequest
{
}
