namespace CrossRuntimeTests;

/// <summary>
/// One pixel line of a cell whose centers land exactly on a texel boundary, so the graphics card decides which of
/// the two texels it shows.
/// </summary>
/// <param name="IsColumn">True when the line is a pixel column, false when it is a row.</param>
/// <param name="Line">The column's x or the row's y inside the cell.</param>
/// <param name="TexelStep">The other texel, counted from the baseline's: -1 is one left (or up), 1 one right (or down).</param>
public sealed record NineSliceTexelTie(bool IsColumn, int Line, int TexelStep)
{
    /// <summary>
    /// The cells that Intel Arc resolves the other way than the baselines, keyed "sheet/case". Kept apart from
    /// <see cref="NineSliceKnownDifferences"/>, which lists what Skia may do.
    /// </summary>
    public static IReadOnlyDictionary<string, NineSliceTexelTie> All { get; } = Build();

    /// <summary>
    /// True when <paramref name="actual"/> equals <paramref name="expected"/>, or equals it with the whole line of
    /// <paramref name="tie"/> showing the neighboring texel. A line that is shifted in part does not match.
    /// </summary>
    public static bool Matches(NineSliceTexelTie? tie, NineSliceCase nineSliceCase, int cellSize,
        Func<int, int, (byte R, byte G, byte B)> expected, Func<int, int, (byte R, byte G, byte B)> actual)
    {
        bool matches = true;
        bool matchesShifted = tie != null;
        for (int y = 0; y < cellSize; y++)
        {
            for (int x = 0; x < cellSize; x++)
            {
                matches &= actual(x, y) == expected(x, y);
                matchesShifted = matchesShifted && actual(x, y) == tie!.Shift(expected(x, y), x, y, nineSliceCase);
            }
        }
        return matches || matchesShifted;
    }

    private (byte R, byte G, byte B) Shift((byte R, byte G, byte B) color, int x, int y, NineSliceCase nineSliceCase)
    {
        if ((IsColumn ? x : y) != Line)
        {
            return color;
        }
        for (int texelY = 0; texelY < nineSliceCase.TextureHeight; texelY++)
        {
            for (int texelX = 0; texelX < nineSliceCase.TextureWidth; texelX++)
            {
                if (NineSliceCases.Texel(texelX, texelY) == color)
                {
                    return IsColumn
                        ? NineSliceCases.Texel(texelX + TexelStep, texelY)
                        : NineSliceCases.Texel(texelX, texelY + TexelStep);
                }
            }
        }
        // The background around the nine-slice shows no texel.
        return color;
    }

    private static Dictionary<string, NineSliceTexelTie> Build()
    {
        NineSliceTexelTie column = new(IsColumn: true, Line: 4, TexelStep: -1);
        Dictionary<string, NineSliceTexelTie> ties = new();
        foreach (string key in new[]
        {
            "frame2-6x6/3x1", "frame2-6x6/3x2", "frame2-6x6/3x3", "frame2-6x6/3x4", "frame2-6x6/3x6", "frame2-6x6/3x9",
            "frame3-9x9/3x1", "frame3-9x9/3x3", "zoom/6x6-f2-3x3-z1",
        })
        {
            ties[key] = column;
        }
        ties["zoom/3x16-f1-3x3-z3"] = new NineSliceTexelTie(IsColumn: false, Line: 10, TexelStep: 1);
        return ties;
    }
}
