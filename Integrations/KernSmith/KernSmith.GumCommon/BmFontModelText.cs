using KernSmith.Output.Model;

namespace KernSmith.Gum;

/// <summary>
/// Writes a KernSmith <see cref="BmFontModel"/> as text <c>.fnt</c> content that <c>BitmapFont</c> reads.
/// KernSmith has no public text formatter for a session's main model (kaltinril/Kernsmith#375).
/// Compiled into KernSmith.GumCommon and linked into Gum.ProjectServices (the tool's shared atlas), which
/// does not reference KernSmith.GumCommon because that turns KernSmith's face cache on for the process.
/// </summary>
internal static class BmFontModelText
{
    /// <summary>Formats <paramref name="model"/>, naming page <c>i</c> <paramref name="pageFiles"/>[i] when given.</summary>
    public static string Format(BmFontModel model, System.Collections.Generic.IReadOnlyList<string>? pageFiles = null)
    {
        System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.Append(invariant, $"info face=\"{model.Info.Face}\" size={(int)System.Math.Round(model.Info.Size)} outline={model.Info.Outline}").Append('\n');
        CommonBlock common = model.Common;
        int pageCount = pageFiles?.Count ?? common.Pages;
        text.Append(invariant, $"common lineHeight={common.LineHeight} base={common.Base} scaleW={common.ScaleW} scaleH={common.ScaleH} pages={pageCount}").Append('\n');
        if (pageFiles != null)
        {
            for (int i = 0; i < pageFiles.Count; i++)
            {
                text.Append(invariant, $"page id={i} file=\"{pageFiles[i]}\"").Append('\n');
            }
        }
        else
        {
            foreach (PageEntry page in model.Pages)
            {
                text.Append(invariant, $"page id={page.Id} file=\"{page.File}\"").Append('\n');
            }
        }
        text.Append(invariant, $"chars count={model.Characters.Count}").Append('\n');
        foreach (CharEntry character in model.Characters)
        {
            text.Append(invariant,
                $"char id={character.Id} x={character.X} y={character.Y} width={character.Width} height={character.Height} xoffset={character.XOffset} yoffset={character.YOffset} xadvance={character.XAdvance} page={character.Page} chnl={character.Channel}")
                .Append('\n');
        }
        if (model.KerningPairs.Count > 0)
        {
            text.Append(invariant, $"kernings count={model.KerningPairs.Count}").Append('\n');
            foreach (KerningEntry kerning in model.KerningPairs)
            {
                text.Append(invariant, $"kerning first={kerning.First} second={kerning.Second} amount={kerning.Amount}").Append('\n');
            }
        }
        return text.ToString();
    }
}
