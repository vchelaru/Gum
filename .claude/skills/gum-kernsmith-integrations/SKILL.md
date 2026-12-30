---
name: gum-kernsmith-integrations
description: KernSmith runtime bitmap-font packages. Triggers: Integrations/KernSmith, KernSmith.MonoGameGum, KernSmith.RaylibGum, KernSmith.KniGum, KernSmith.FnaGum, KernSmith.GumCommon, InMemoryFontCreator.
---

# KernSmith Integrations

[KernSmith](https://github.com/kaltinril/KernSmith) is a third-party, cross-platform, in-memory BMFont rasterizer. `Integrations/KernSmith/*` are optional first-party Gum packages that bridge it into each runtime. The tool itself also uses KernSmith directly as an alternate offline generator backend — see `gum-tool-font-generation` for that (`KernSmithFileGenerator`, unrelated to the runtime packages below).

## Package map

| Package | Role |
|---|---|
| `KernSmith.GumCommon` | Shared mapping layer: Gum's `BmfcSave` → KernSmith's `FontGeneratorOptions` |
| `KernSmith.MonoGameGum` | `KernSmithFontCreator`, produces `BitmapFont`s that share one atlas |
| `KernSmith.KniGum` / `KernSmith.FnaGum` | Link the MonoGame package's `.cs` files (`<Compile Include>`); a new file there must be linked in both |
| `KernSmith.RaylibGum` | `KernSmithRaylibFontCreator`, produces `Raylib_cs.Font`, one atlas per font. Links `GumServiceKernSmithExtensions.Shared.cs` from the MonoGame package |

Each platform package plugs into `CustomSetPropertyOnRenderable.InMemoryFontCreator` (a game project sets this at startup) so Gum rasterizes fonts on the fly instead of loading pre-generated `.fnt`/`.png` files.

## Shared atlas (MonoGame/KNI/FNA)

`KernSmithFontCreator` packs every font into one KernSmith `IncrementalAtlas` (`Atlas`, pages in `AtlasPages`): one session per distinct font (`GetFontKey`, ranges excluded), and every `BitmapFont` is a non-owning view (`ownsTextures: false`) over the shared pages. A page grow or added page repoints every live font, so code must never cache `font.Textures`. The automatic setup and `UseKernSmith(backend)` also turn on `TextRuntime.UseAutomaticFontGrowth`; a null backend keeps the automatically installed creator, and a bare `UseKernSmith()` binds to the obsolete no-op overload.

- Fonts made for a zoom level (`BmfcSave.OversampleZoom`, internal, set by `TextRuntime`) pack into one atlas per zoom, so mixed sizes still draw in one batch. Disposing the last of them frees its pages. `Atlas` and `AtlasPages` never hold one. A level keeps its sessions while any of its fonts is in use, so a font made again there reuses its glyphs instead of filling the atlas.
- Free a page or font through `SpriteBatchStack.DisposeWhenFlushed`, never `Dispose`: a GumBatch may still have letters queued with it.
- Sessions take font bytes only, so a family name goes through `GumFontGenerator.ResolveFamilyFont`. KernSmith's own font registry is private, which is why `GumFontGenerator.RegisterFont` keeps a mirror; register through it, not `BmFont.RegisterFont`, or incremental fonts miss the face.
- KernSmith formats only variant models as text, so the main model's `.fnt` comes from `GumFontGenerator.FormatFntText`.
- `GumUI.UseFallbackFonts` keeps its list on the creator (`FallbackFontList`, shared with raylib), and `Install` hands it to the next one. A letter the font lacks is added to a second session on the same pages (one per fallback, size and style), and its glyph is copied into the main `BitmapFont`, moved by the difference between the baselines (`CopyGlyphs`). `FontEntry.Borrowed` remembers them for fonts made again. `TextRuntime.RetryMissingCharacters` updates texts that lack a letter.
- The fonts embedded in Gum (Arial and Liberation Sans at 18) grow too. `SystemManagers` sets `BitmapFont.EmbeddedSource`, and the creator gives such a font an entry with no session: it keeps its own glyphs and page, the atlas pages follow, and every missing letter is borrowed from full Liberation Sans, then from the fallbacks.
- Raylib keeps per-font atlases because a raylib `Font` holds one texture. Fallback letters go into that one texture (`KernSmithRaylibFontCreator.StartAtlas`). Growth cannot free a texture that copies of the font still use, so `FontEntry` owns every texture and glyph array a font has had, and `ManagedFont.Dispose` frees them all through `RaylibFontOwnerRegistry`. Dispose a font through `ManagedFont`, never `Raylib.UnloadFont`. Fallback sessions need an atlas they can join, which a resumed session does not have, so a font resumes only while the fallback list is empty.

## Gotcha

These are opt-in NuGet add-ons a *game project* references directly — Gum does not wire one up by default. If `InMemoryFontCreator` is never set, Gum falls back to the tool's pre-generated bmfont.exe pipeline. Seeing a `KernSmith.*` package reference alongside `Gum.MonoGame`/etc. in a user's `.csproj` is expected, not a conflicting fork.

## Rasterizer backend gotcha (wasm/AOT)

KernSmith picks a glyph rasterizer via `RasterizerBackend`, each backend its own NuGet package (`KernSmith.Rasterizers.*`). `KernSmith.GumCommon` references `FreeType` (native, desktop) and `StbTrueType` (pure C#, the only backend that runs on browser-wasm) on every target. `GumFontGenerator.SelectBackend` returns `StbTrueType` in the browser and wherever the FreeType library does not load, and null (FreeType) elsewhere, so those games need no extra reference or code.

**KernSmith finds backends by reflection, which NativeAOT loses for FreeType**, giving a silent "backend is not registered" failure. A KNI BlazorGL publish still finds StbTrueType without help, so a browser run does not prove a registration is needed. `GumFontGenerator.EnsureFreeTypeIsRegistered` and `EnsureStbTrueTypeIsRegistered` call `RasterizerFactory.Register` through a direct reference; keep any new backend registered the same way, never through `RunClassConstructor`.

## Mobile builds and package references

`KernSmith.GumCommon` and `KernSmith.MonoGameGum` add `net9.0-ios` / `net9.0-android` behind the same `IncludeIOS` / `IncludeAndroid` opt-in as `MonoGameGum.csproj`. The mobile builds reference `KernSmith.Rasterizers.StbTrueType` instead of FreeType (its native library does not link on iOS), and `GumFontGenerator.GetPlatformDefaultBackend` makes StbTrueType the default there. `GumFontGenerator.BuildOptionsWithBackend` registers the resolved backend itself (StbTrueType by running its static constructor, FreeType by direct reference), because trimmed and NativeAOT builds drop KernSmith's reflection discovery and the font creator then fails with "backend is not registered". `Tests/NativeAotSmoke.Harness` catches a regression on desktop NativeAOT.

A packed project must reference an engine platform package (`MonoGame.Framework.*`, `nkast.*`) with `PrivateAssets="All"`, or every consumer restores a second MonoGame. `Tests/Gum.RepoHygiene.Tests/PackedPlatformPackageTests.cs` enforces it, and `KernSmithMobilePackagingTests.cs` pins the mobile conditions, since the mobile TFMs cannot be built without workloads.

See `docs/code/files-and-fonts/font-strategies.md` for the user-facing font strategy comparison.
