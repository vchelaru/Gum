#:package SkiaSharp@4.153.1
#:property PublishAot=false

// Bakes the embedded default font (Font18Arial regular, bold, italic, bold italic) into free cells of the
// V3 UI sprite sheet, so code-only V3 visuals draw text and frames from one texture (#8793).
//
// Run from the repo root after changing the template sheet or a default font page:
//   dotnet run --file Tools/BakeV3FontSheet/BakeV3FontSheet.cs
//
// Inputs (unchanged): Tools/Gum.ProjectServices/Templates/FormsTemplate/UISpriteSheet.png and
// MonoGameGum/Content/Font18Arial*.fnt + _0.png.
// Outputs: MonoGameGum/Content/BakedV3Sheet/UISpriteSheet.png and Font18Arial*.fnt, embedded by
// MonoGameGum, KniGum and FnaGum. Each page is copied pixel for pixel into a 256x256 cell; glyphs are not
// repacked, only moved by the cell's offset.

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

const int CellSize = 256;
(string Name, int X, int Y)[] cells =
[
    ("Font18Arial", 512, 0),
    ("Font18Arial_Bold", 768, 0),
    ("Font18Arial_Italic", 512, 256),
    ("Font18Arial_Italic_Bold", 768, 256),
];

using SKBitmap sheet = DecodeUnpremul(templateSheetPath);
Directory.CreateDirectory(outputDirectory);

foreach ((string name, int cellX, int cellY) in cells)
{
    for (int y = cellY; y < cellY + CellSize; y++)
    {
        for (int x = cellX; x < cellX + CellSize; x++)
        {
            if (sheet.GetPixel(x, y).Alpha != 0)
            {
                Console.Error.WriteLine($"The template sheet has art in the {name} cell at ({x}, {y}); pick another free cell.");
                return 1;
            }
        }
    }

    using SKBitmap page = DecodeUnpremul(Path.Combine(fontDirectory, name + "_0.png"));
    if (page.Width != CellSize || page.Height != CellSize)
    {
        Console.Error.WriteLine($"{name}_0.png is {page.Width}x{page.Height}; expected {CellSize}x{CellSize}.");
        return 1;
    }

    // Raw byte copy: no blending, no premultiplication.
    int rowBytes = CellSize * 4;
    byte[] pageBytes = page.Bytes;
    nint sheetPixels = sheet.GetPixels();
    for (int row = 0; row < CellSize; row++)
    {
        int destinationOffset = ((cellY + row) * sheet.RowBytes) + (cellX * 4);
        System.Runtime.InteropServices.Marshal.Copy(pageBytes, row * page.RowBytes, sheetPixels + destinationOffset, rowBytes);
    }

    string fnt = File.ReadAllText(Path.Combine(fontDirectory, name + ".fnt"));
    fnt = Regex.Replace(fnt, @"scaleW=\d+ scaleH=\d+", $"scaleW={sheet.Width} scaleH={sheet.Height}");
    fnt = Regex.Replace(fnt, "page id=0 file=\"[^\"]*\"", "page id=0 file=\"UISpriteSheet.png\"");
    fnt = Regex.Replace(fnt, @"^(char id=\d+\s+)x=(\d+)(\s+)y=(\d+)", match =>
        $"{match.Groups[1].Value}x={int.Parse(match.Groups[2].Value) + cellX}{match.Groups[3].Value}y={int.Parse(match.Groups[4].Value) + cellY}",
        RegexOptions.Multiline);
    File.WriteAllText(Path.Combine(outputDirectory, name + ".fnt"), fnt);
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
