#:package SkiaSharp@4.153.1
#:property PublishAot=false

// Bakes the embedded default font (Font18Arial regular, bold, italic, bold italic) into free space of the
// V3 UI sprite sheet, so code-only V3 visuals draw text and frames from one texture (#8793).
//
// Run from the repo root after changing the template sheet or a default font page:
//   dotnet run --file Tools/BakeV3FontSheet/BakeV3FontSheet.cs
//
// Inputs (unchanged): Tools/Gum.ProjectServices/Templates/FormsTemplate/UISpriteSheet.png and
// MonoGameGum/Content/Font18Arial*.fnt + _0.png.
// Outputs: MonoGameGum/Content/BakedV3Sheet/UISpriteSheet.png and Font18Arial*.fnt, embedded by
// MonoGameGum, KniGum and FnaGum. The used rows of each page are copied pixel for pixel into the free
// column at x 768-1023, stacked from the top. Glyphs are not repacked, only moved by the page's offset.
// Every page keeps at least one transparent pixel between it and anything else, so filtering never
// blends a glyph with a neighbor.

using System.Text.RegularExpressions;
using SkiaSharp;

string repo = Directory.GetCurrentDirectory();
string templateSheetPath = Path.Combine(repo, "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "UISpriteSheet.png");
string fontDirectory = Path.Combine(repo, "MonoGameGum", "Content");
string outputDirectory = Path.Combine(fontDirectory, "BakedV3Sheet");

if (!File.Exists(templateSheetPath))
{
    Console.Error.WriteLine($"Run from the repo root; {templateSheetPath} not found.");
    return 1;
}

const int ColumnX = 768;
const int Gutter = 1;
string[] fonts = ["Font18Arial", "Font18Arial_Bold", "Font18Arial_Italic", "Font18Arial_Italic_Bold"];

using SKBitmap sheet = DecodeUnpremul(templateSheetPath);
Directory.CreateDirectory(outputDirectory);

int pageY = 0;
foreach (string name in fonts)
{
    using SKBitmap page = DecodeUnpremul(Path.Combine(fontDirectory, name + "_0.png"));
    string fnt = File.ReadAllText(Path.Combine(fontDirectory, name + ".fnt"));
    MatchCollection chars = Regex.Matches(fnt, @"^(char id=\d+\s+)x=(\d+)(\s+)y=(\d+)\s+width=(\d+)\s+height=(\d+)", RegexOptions.Multiline);

    // The rows the page uses: every glyph rectangle and every visible pixel.
    int usedHeight = chars.Max(match => int.Parse(match.Groups[4].Value) + int.Parse(match.Groups[6].Value));
    for (int y = 0; y < page.Height; y++)
    {
        for (int x = 0; x < page.Width; x++)
        {
            if (page.GetPixel(x, y).Alpha != 0)
            {
                usedHeight = Math.Max(usedHeight, y + 1);
            }
        }
    }

    // The target rectangle plus a gutter on every side must be transparent in the sheet so far (template
    // art and the pages placed before this one).
    for (int y = Math.Max(0, pageY - Gutter); y < Math.Min(sheet.Height, pageY + usedHeight + Gutter); y++)
    {
        for (int x = Math.Max(0, ColumnX - Gutter); x < Math.Min(sheet.Width, ColumnX + page.Width + Gutter); x++)
        {
            if (sheet.GetPixel(x, y).Alpha != 0)
            {
                Console.Error.WriteLine($"{name} would touch existing pixels at ({x}, {y}); move the column or free that space.");
                return 1;
            }
        }
    }

    // Raw byte copy: no blending, no premultiplication.
    int rowBytes = page.Width * 4;
    byte[] pageBytes = page.Bytes;
    nint sheetPixels = sheet.GetPixels();
    for (int row = 0; row < usedHeight; row++)
    {
        int destinationOffset = ((pageY + row) * sheet.RowBytes) + (ColumnX * 4);
        System.Runtime.InteropServices.Marshal.Copy(pageBytes, row * page.RowBytes, sheetPixels + destinationOffset, rowBytes);
    }

    int offsetY = pageY;
    fnt = Regex.Replace(fnt, @"scaleW=\d+ scaleH=\d+", $"scaleW={sheet.Width} scaleH={sheet.Height}");
    fnt = Regex.Replace(fnt, "page id=0 file=\"[^\"]*\"", "page id=0 file=\"UISpriteSheet.png\"");
    fnt = Regex.Replace(fnt, @"^(char id=\d+\s+)x=(\d+)(\s+)y=(\d+)", match =>
        $"{match.Groups[1].Value}x={int.Parse(match.Groups[2].Value) + ColumnX}{match.Groups[3].Value}y={int.Parse(match.Groups[4].Value) + offsetY}",
        RegexOptions.Multiline);
    File.WriteAllText(Path.Combine(outputDirectory, name + ".fnt"), fnt);
    Console.WriteLine($"{name}: x {ColumnX}, y {pageY}-{pageY + usedHeight - 1}");

    pageY += usedHeight + Gutter;
}

using (SKFileWStream output = new(Path.Combine(outputDirectory, "UISpriteSheet.png")))
{
    sheet.Encode(output, SKEncodedImageFormat.Png, 100);
}

Console.WriteLine($"Wrote {outputDirectory}");
return 0;

static SKBitmap DecodeUnpremul(string path)
{
    using SKCodec codec = SKCodec.Create(path) ?? throw new InvalidOperationException($"Cannot decode {path}");
    SKImageInfo info = new(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
    SKBitmap bitmap = new(info);
    SKCodecResult result = codec.GetPixels(info, bitmap.GetPixels());
    if (result != SKCodecResult.Success)
    {
        throw new InvalidOperationException($"Cannot decode {path}: {result}");
    }
    return bitmap;
}
