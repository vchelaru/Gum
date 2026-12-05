# Unicode line breaking (UAX #14)

Where Gum's text wrapping stands against the Unicode Line Breaking Algorithm, and the plan to reach it.
Living: edit in place, append to the Log. Started 2026-12-05.

## Where it stands

Gum has two wrappers:

- **Gum's own** (MonoGame, KNI, FNA, raylib): `RenderingLibrary/Graphics/IWrappedText.cs`. It is not
  UAX #14. It breaks after every space and after some hyphens, and nowhere else. CJK text, other dashes,
  slashes and closing punctuation get no break opportunities.
- **SkiaGum**: RichTextKit's `TextBlock`, whose `LineBreaker` implements UAX #14 at Unicode 12
  (its data is `LineBreak-12.0.0.txt`, its conformance file `LineBreakTest-12.0.0.txt`).

So the same text can wrap differently on SkiaGum and the other runtimes.

## History

- #8874 (RudyTheDev) asked for breaks after hyphens. PR #8888 shipped it in Gum's wrapper, with the two
  UAX #14 exceptions that matter for a hyphen: no break after a hyphen that starts a word (LB20a, new in
  Unicode 16) and no break before a digit (LB25).
- #8887 found SkiaGum does not have LB20a. It was closed as not planned: RichTextKit is pinned to
  Unicode 12, and adding LB20a alone would make it conform to no single Unicode version.

## Unicode releases since RichTextKit's data

Source: https://www.unicode.org/history/publicationdates.html. Line-break changes are from each UAX #14
revision's Modifications section.

| Version | Released | UAX #14 line-break changes |
|---|---|---|
| 12.0.0 | 2019-03-05 | RichTextKit's version |
| 12.1.0 | 2019-05-07 | none to the rules |
| 13.0.0 | 2020-03-10 | LB30 excludes full-width brackets; LB22 forbids any break before an ellipsis |
| 14.0.0 | 2021-09-14 | LB27 redundant rule removed; LB30b covers potential emoji |
| 15.0.0 | 2022-09-13 | editorial |
| 15.1.0 | 2023-09-12 | LB28a (orthographic syllables of Brahmic scripts); LB15 split into LB15a/LB15b (French quotes) |
| 16.0.0 | 2024-09-10 | LB20a (word-initial hyphen); LB19/LB19a (Chinese quotes); LB13, LB15c, LB15d, LB25 (numbers); LB21a (Hebrew hyphens); also LB9, LB10, LB28a changed |
| 17.0.0 | 2025-09-09 | LB12a, LB20a, LB21, LB21a changed |
| 18.0.0 | 2026-09-16 | LB12a: no break between BA and GL (for example an en dash before a no-break space) |

## Plan

1. **Evaluate RichTextKit's structure.** Done 2026-12-05. Its `LineBreaker` is a reusable iterator:
   `NextBreak(out LineBreak)`, where a `LineBreak` has `PositionMeasure` (end of the text before the
   break, trailing spaces excluded), `PositionWrap` (where the next line starts) and `Required`. Gum's
   word ranges map onto that shape one to one, so a seam shaped like it fits.
2. **Put Gum's break logic behind that seam, behavior unchanged.** `SpaceHyphenLineBreaker` in
   `RenderingLibrary/Graphics/` reports Gum's current opportunities as `LineBreakOpportunity`
   (`PositionMeasure`, `PositionWrap`); the wrap loop does only fitting (measuring, mid-word fallback,
   ellipsis, line caps). Pinned by `TextWrapCharacterizationTests`, `TextBoxWrappingTests` and
   `SpaceHyphenLineBreakerTests`; `TextWrapAllocationTests` holds it to zero allocations.
3. **Bring Gum to Unicode 12**, so both wrappers agree. A UAX #14 breaker replaces
   `SpaceHyphenLineBreaker` behind the seam, run against `LineBreakTest-12.0.0.txt`. Expect two kinds of
   work: newline handling moves from the wrap loop into the breaker (a `Required` flag), and RichTextKit
   counts positions in code points where Gum counts UTF-16 chars. PR #8888's LB20a hyphen rule is Unicode
   16, so it goes or is set aside at this step.
4. **Step Gum and RichTextKit up together, one version per PR**: 12 → 14 → 15.1 → 16 → 17 → 18, each with
   that version's `LineBreak.txt` and `LineBreakTest.txt`, so both conform to the same version at every
   step.
5. **Share one breaker if possible.** Either vendor RichTextKit's `LineBreaker` into Gum (Apache-2.0, keep
   its notice) or, with upstream's agreement, split it into a small dependency-free package both use.

## Log

- 2026-12-05: steps 1 and 2 (#8895).
