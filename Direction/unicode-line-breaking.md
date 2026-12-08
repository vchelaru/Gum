# Unicode line breaking (UAX #14)

Where Gum's text wrapping stands against the Unicode Line Breaking Algorithm, and the plan to reach it.
Living: edit in place, append to the Log. Started 2026-12-05.

## Where it stands

Gum has two wrappers:

- **Gum's own** (MonoGame, KNI, FNA, raylib): `RenderingLibrary/Graphics/IWrappedText.cs`, with
  `UnicodeLineBreaker` finding the breaks. It implements UAX #14 as published with Unicode 3.0 (tr14-6):
  Unicode 3.0 classes and the 3.0 pair table, with SA resolved to AL.
- **SkiaGum**: RichTextKit's `TextBlock`, whose `LineBreaker` implements UAX #14 at Unicode 12
  (its data is `LineBreak-12.0.0.txt`, its conformance file `LineBreakTest-12.0.0.txt`).

So the same text can wrap differently on SkiaGum and the other runtimes.

## History

- #8874 (RudyTheDev) asked for breaks after hyphens. PR #8888 shipped it in Gum's wrapper, with the two
  UAX #14 exceptions that matter for a hyphen: no break after a hyphen that starts a word (LB20a, new in
  Unicode 16) and no break before a digit (LB25).
- #8887 found SkiaGum does not have LB20a. It was closed as not planned: RichTextKit is pinned to
  Unicode 12, and adding LB20a alone would make it conform to no single Unicode version.

## Unicode releases against both wrappers

Dates: https://www.unicode.org/history/publicationdates.html. Line-break changes are from each UAX #14
revision's Modifications section (linked per row). Gum column: Supported, Partial, Not supported, or
Agrees by default (the rule only forbids breaks where Gum never breaks anyway).

| Version | Released | UAX #14 line-break changes | Gum (XNA-like, raylib) | SkiaGum | Source |
|---|---|---|---|---|---|
| 1.0–2.1.x | 1991-10 to 1999-04 | No line-break property or data file | n/a (Gum's space/newline model is this level) | n/a | [1.1](https://www.unicode.org/Public/1.1-Update/UnicodeData-1.1.5.txt), [2.0](https://www.unicode.org/Public/2.0-Update/), [2.1](https://www.unicode.org/Public/2.1-Update/) |
| 3.0.0 | 1999-09 | First UAX #14 (UTR #14 rev 6, LineBreak-5.txt): classes BK, CR, LF, SP, ZW, GL, BA, BB, HY, B2, ID, NU, OP/CL, QU, SA, CM; break after SP and HY, `HY × NU` | Supported. Gum follows rule LB 18 (`HY × NU`, no break in "-9"), overriding tr14-6's example pair table, which breaks there | Supported | [tr14-6](https://www.unicode.org/reports/tr14/tr14-6.html) |
| 3.0.1 | 2000-08 | Editorial | No change | Supported | [tr14-9](https://www.unicode.org/reports/tr14/tr14-9.html) |
| 3.1.0 | 2001-03 | LB7 restored; `B2 × B2`; `PR × ID`; class fixes | Agrees by default | Supported | [tr14-10](https://www.unicode.org/reports/tr14/tr14-10.html) |
| 3.2.0 | 2002-03 | WORD JOINER U+2060 in GL | Agrees by default | Supported | [tr14-12](https://www.unicode.org/reports/tr14/tr14-12.html) |
| 4.0.0 | 2003-04 | Classes NL (NEL), WJ, JL/JV/JT; soft hyphen clarified | Not supported: NEL | Supported | [tr14-14](https://www.unicode.org/reports/tr14/tr14-14.html) |
| 4.0.1 | 2004-03 | Rule 19b; class changes | Agrees by default | Supported | [tr14-15](https://www.unicode.org/reports/tr14/tr14-15.html) |
| 4.1.0 | 2005-03 | Hangul syllable rules (H2/H3) | Agrees by default | Supported | [tr14-17](https://www.unicode.org/reports/tr14/tr14-17.html) |
| 5.0.0 | 2006-07 | Renumbered LB1–LB31; VT is BK | Not supported: VT | Supported | [tr14-19](https://www.unicode.org/reports/tr14/tr14-19.html) |
| 5.1.0 | 2008-04 | LB12a (GL); test files added | Partial: Gum forbids HY ÷ GL (NBSP counts as whitespace) | Supported | [tr14-22](https://www.unicode.org/reports/tr14/tr14-22.html) |
| 5.2.0 | 2009-10 | Class CP; LB30 back | Agrees by default | Supported | [tr14-24](https://www.unicode.org/reports/tr14/tr14-24.html) |
| 6.0.0 | 2010-10 | LB8 `ZW SP* ÷` | Not supported: ZWSP only a fallback inside a too-long word | Supported | [tr14-26](https://www.unicode.org/reports/tr14/tr14-26.html) |
| 6.1.0 | 2012-01 | Classes HL, CJ; LB21a (Hebrew + hyphen) | Not supported | Supported | [tr14-28](https://www.unicode.org/reports/tr14/tr14-28.html) |
| 6.2.0 | 2012-09 | Class RI; LB30a | Agrees by default | Supported | [tr14-30](https://www.unicode.org/reports/tr14/tr14-30.html) |
| 6.3.0 | 2013-09 | U+3000 ideographic space is BA | Not supported | Supported | [tr14-32](https://www.unicode.org/reports/tr14/tr14-32.html) |
| 8.0.0 | 2015-06 | `EX × IN`; LB21b | Agrees by default | Supported | [tr14-35](https://www.unicode.org/reports/tr14/tr14-35.html) |
| 9.0.0 | 2016-06 | Emoji classes EB, EM, ZWJ; LB8a, LB30b; RI pairs | Partial: emoji never split; no break between RI pairs | Supported | [tr14-37](https://www.unicode.org/reports/tr14/tr14-37.html) |
| 11.0.0 | 2018-06 | `ZWJ ×` any | Agrees by default | Supported | [tr14-41](https://www.unicode.org/reports/tr14/tr14-41.html) |
| 12.0.0 | 2019-03 | Editorial | No change | Supported (its data) | [tr14-43](https://www.unicode.org/reports/tr14/tr14-43.html) |
| 13.0.0 | 2020-03 | LB30 excludes full-width brackets; LB22 forbids any break before an ellipsis | Agrees by default | Not supported | [tr14-45](https://www.unicode.org/reports/tr14/tr14-45.html) |
| 14.0.0 | 2021-09 | LB27 redundant term removed; LB30b covers potential emoji | Agrees by default | Not supported | [tr14-47](https://www.unicode.org/reports/tr14/tr14-47.html) |
| 15.0.0 | 2022-09 | Editorial | No change | Not supported | [tr14-49](https://www.unicode.org/reports/tr14/tr14-49.html) |
| 15.1.0 | 2023-09 | LB28a (Brahmic orthographic syllables); LB15a/LB15b (French quotes) | Agrees by default | Not supported | [tr14-51](https://www.unicode.org/reports/tr14/tr14-51.html) |
| 16.0.0 | 2024-09 | LB20a (word-initial hyphen); LB19/LB19a (Chinese quotes); LB13, LB15c, LB15d, LB25 (numbers); LB21a | Not supported | Not supported (#8887) | [tr14-53](https://www.unicode.org/reports/tr14/tr14-53.html) |
| 17.0.0 | 2025-09 | Class HH split from BA; LB12a, LB20a, LB21, LB21a use it | Not supported | Not supported | [tr14-55](https://www.unicode.org/reports/tr14/tr14-55.html) |
| 18.0.0 | 2026-09 | U+2012/U+2013 HH to BA, SHY BA to HH; LB12a forbids BA × GL | Not supported: no break after en dash or SHY | Not supported | [tr14-57](https://www.unicode.org/reports/tr14/tr14-57.html) |

Versions 1.0.1, 3.1.1, 7.0.0, 10.0.0 and 12.1.0 changed no line-break rules. UTR #14 revisions 1–5
(pre-3.0 drafts) could not be sourced, so the 1.x/2.x row rests only on the absence of any line-break data
file.

### Gum's gaps, oldest first

- **3.0:** done (see Log).
- **4.0:** NEL as a mandatory break.
- **5.0:** VT as a mandatory break.
- **5.1:** allow a break between a hyphen and an NBSP (LB12a).
- **6.0:** `ZW SP* ÷`.
- **6.1:** no break after Hebrew letter + hyphen (LB21a); small kana (CJ).
- **6.3:** break after U+3000.
- **9.0:** break between regional-indicator pairs.
- **16.0:** LB20a only before a letter, and for U+2010 too; LB21a limited to Hebrew.
- **17.0:** HH class.
- **18.0:** break after U+2012 and U+2013; SHY moves to HH.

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
3. **Unicode 3.0.** Done 2026-12-06 (see below and the Log).
4. **Share one breaker.** Either vendor RichTextKit's `LineBreaker` into Gum (Apache-2.0, keep its notice)
   or, with upstream's agreement, split it into a small dependency-free package both use. This comes before
   any upgrade: Gum cannot move RichTextKit to a new version until it controls that code.
5. **Upgrade in one jump, if demand appears.** Go straight to the target version (12 for parity with
   today's SkiaGum, or the latest) and test against that version's `LineBreakTest.txt`. One version per PR
   costs a review per step for little visible change. The 3.0 breaker uses tr14-6's pair table, which sees
   only two characters at a time; later rules look further back (LB15a/b, LB20a, LB21a, LB28a, LB30a), so
   this is a rewrite to the rule-based algorithm, not a data update. RichTextKit counts positions in code
   points where Gum counts UTF-16 chars.

Decided 2026-12-07: stay at Unicode 3.0. Any upgrade changes where some text wraps, which users would
notice. Latin text with ordinary spaces and hyphens is unaffected; the likely visible changes are a break
after an en dash (18.0), after U+3000 in Japanese (6.3), and no break after a word-initial hyphen (16.0).
If Gum upgrades, it does so once and announces it as a wrapping change.

## Unicode 3.0 design (done 2026-12-06)

Unicode 3.0 (the first UAX #14) went in as one change: a small
table of the characters Gum breaks on and whether each breaks before, after or both, matching Unicode 3.0
classes, replacing `SpaceHyphenLineBreaker` behind the seam, shaped like RichTextKit's `LineBreaker` so a later version
can replace it the same way.

- UAX #14's default algorithm is locale-independent: it uses character classes only. Locale matters only
  for optional tailoring.
- SA (Thai, Lao, Khmer, Burmese) needs a dictionary. LB1 allows resolving SA to AL without one, which is
  what RichTextKit does (`mapClass` in `Topten.RichTextKit/LineBreakAlgorithm/LineBreaker.cs`) and in
  effect what Gum does today. No dictionary is planned.
- Gum today breaks after a space, after a hyphen (with the `IsBreakAfterHyphen` exceptions) and at `\n`.
  3.0 mostly adds break points (CJK ideographs, ZWSP, em dash, BA/BB, CR/LS/PS/FF), plus break-before
  classes and a run of spaces counting as one opportunity. Latin text barely changes; the real gain is that
  CJK text without spaces, which never wraps today, would.

Decided 2026-12-05: the 3.0 data is a hand-picked table of character ranges with flags, stored as a
`ReadOnlySpan<byte>` (RVA data compiled into the DLL) with a Latin-1 lookup, not RichTextKit's lazily loaded
trie. A's whole cost is fixed and countable: no load step, no allocation, no hitch. An ASCII-only game pays
only about +2.2 ns/char on Latin wraps (breaker 0.99 to 3.2 ns/char, about 2% of a 97 ns/char wrap). A kana
fast path or a page table could close the CJK gap (not measured). Numbers from a spike (LineBreak 12.0 data
mapped to 3.0-style flags, net8 Release):

| Shape | Data | DLL size | Memory | First non-Latin char | CJK |
|---|---|---|---|---|---|
| A: range table (chosen) | 803 runs, 3.2 KB | +6,144 B | 0 B | no cost | 32.8 ns/char |
| B: trie (rejected) | 4.8 KB compressed | about +9 KB | 164 KB allocated, 93 KB kept | 6 to 8 ms hitch | 20.0 ns/char |

## Log

- 2026-12-05: steps 1 and 2 (#8895).
- 2026-12-06: Unicode 3.0 done. `UnicodeLineBreaker` reads `UnicodeLineBreakData.cs`, generated by
  `Tools/UnicodeLineBreak/generate_line_break_data.py` from LineBreak-5.txt and tr14-6's pair table: 551
  BMP runs, 256 Latin-1 bytes and a 400-byte pair table. Newlines and the other hard breaks moved into the
  breaker as `Required`. LB20a (Unicode 16) is removed, so a word-initial hyphen breaks again, as in
  RichTextKit. Measured: GumCommon.dll (net8.0 Release) +4,096 B; 0 B memory and 0 allocations
  (`TextWrapAllocationTests`); breaker about 5 to 7 ns/char on Latin text against 3.6 to 5.4 before (about
  +2 ns/char), about 39 to 48 ns/char on CJK. Timing is a Stopwatch loop in a Release test run, 3 rounds,
  noisy.
- 2026-12-07: decided to stay at 3.0; plan reordered (share the breaker before any upgrade, then one jump).
