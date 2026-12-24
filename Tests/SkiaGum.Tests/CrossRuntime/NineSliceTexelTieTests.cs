using CrossRuntimeTests;
using Shouldly;
using Xunit;

namespace SkiaGum.Tests.CrossRuntime;

/// <summary>
/// The allowance the MonoGame sheet test makes for graphics cards that resolve a texel-boundary tie the other way.
/// Checked on made-up pictures, so it needs no graphics card.
/// </summary>
public class NineSliceTexelTieTests
{
    private const int Size = 5;
    private const int Line = 2;

    private static readonly NineSliceCase _case = new("made-up", TextureWidth: 5, TextureHeight: 5, Frame: 1, Width: 3, Height: 3);

    private static readonly (byte, byte, byte) _black = (0, 0, 0);

    // Texels 1 to 3 drawn at pixels 1 to 3, with a black border around them.
    private static (byte, byte, byte)[,] Picture()
    {
        (byte, byte, byte)[,] pixels = new (byte, byte, byte)[Size, Size];
        for (int y = 1; y < Size - 1; y++)
        {
            for (int x = 1; x < Size - 1; x++)
            {
                pixels[x, y] = NineSliceCases.Texel(x, y);
            }
        }
        return pixels;
    }

    private static (byte, byte, byte)[,] ShiftedPicture(bool isColumn, int line = Line, int step = -1)
    {
        (byte, byte, byte)[,] pixels = Picture();
        for (int i = 1; i < Size - 1; i++)
        {
            if (isColumn)
            {
                pixels[line, i] = NineSliceCases.Texel(line + step, i);
            }
            else
            {
                pixels[i, line] = NineSliceCases.Texel(i, line + step);
            }
        }
        return pixels;
    }

    private static bool Matches((byte, byte, byte)[,] actual, bool isColumn, bool isListed = true)
    {
        (byte, byte, byte)[,] expected = Picture();
        NineSliceTexelTie? tie = isListed ? new NineSliceTexelTie(isColumn, Line, TexelStep: -1) : null;
        return NineSliceTexelTie.Matches(tie, _case, Size, (x, y) => expected[x, y], (x, y) => actual[x, y]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Matches_TheBaselineOrTheWholeLineShifted_IsAccepted(bool isColumn)
    {
        Matches(Picture(), isColumn).ShouldBeTrue();
        Matches(ShiftedPicture(isColumn), isColumn).ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Matches_AnyOtherChange_IsRefused(bool isColumn)
    {
        (byte, byte, byte)[,] wrongColor = ShiftedPicture(isColumn);
        wrongColor[Line, Line] = (1, 2, 3);
        Matches(wrongColor, isColumn).ShouldBeFalse("a wrong color in the line");

        (byte, byte, byte)[,] secondLine = ShiftedPicture(isColumn);
        for (int i = 1; i < Size - 1; i++)
        {
            (int x, int y) = isColumn ? (Line + 1, i) : (i, Line + 1);
            secondLine[x, y] = isColumn ? NineSliceCases.Texel(x - 1, y) : NineSliceCases.Texel(x, y - 1);
        }
        Matches(secondLine, isColumn).ShouldBeFalse("a second shifted line");

        (byte, byte, byte)[,] partly = ShiftedPicture(isColumn);
        partly[Line, Line] = Picture()[Line, Line];
        Matches(partly, isColumn).ShouldBeFalse("a line shifted in part");

        Matches(ShiftedPicture(isColumn, line: Line + 1), isColumn).ShouldBeFalse("another line");
        Matches(ShiftedPicture(isColumn, step: 1), isColumn).ShouldBeFalse("the other direction");
        Matches(ShiftedPicture(!isColumn), isColumn).ShouldBeFalse("a row instead of a column, or the reverse");

        (byte, byte, byte)[,] missing = ShiftedPicture(isColumn);
        missing[Line, 1] = _black;
        Matches(missing, isColumn).ShouldBeFalse("a missing pixel");
    }

    [Fact]
    public void Matches_AShiftedLineInACellThatIsNotListed_IsRefused()
    {
        Matches(ShiftedPicture(isColumn: true), isColumn: true, isListed: false).ShouldBeFalse();
    }

    [Fact]
    public void All_NamesExistingCells_ThatTheMonoGameSheetTestCompares()
    {
        HashSet<string> cells = NineSliceCases.Sheets
            .SelectMany(sheet => sheet.Cases.Select(nineSliceCase => $"{sheet.Name}/{nineSliceCase.Name}")).ToHashSet();

        NineSliceTexelTie.All.Keys.Where(key => !cells.Contains(key)).ShouldBeEmpty();
        NineSliceTexelTie.All.Keys
            .Where(key => NineSliceKnownDifferences.All.TryGetValue(key, out KnownDifference? known) && known.RasterizerDependent)
            .ShouldBeEmpty("the sheet test already skips these");
    }
}
