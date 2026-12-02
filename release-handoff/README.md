# December 2026 release handoff

Throwaway branch to move release work between machines. Never merge it; delete it after the release.

## Remaining steps
1. [PR 8747](https://github.com/vchelaru/Gum/pull/8747) (one Mac job): wait for the Mac job, then squash-merge.
2. Cherry-pick it onto `release/2026-12`: `git cherry-pick -x <sha>`, then `git push origin HEAD:release/2026-12`.
3. Re-dispatch: `gh workflow run build-and-release.yml --ref release/2026-12 -f release_kind=release`.
4. Once `Release_December_02_2026` exists, paste `release-notes-2026-12-02.md` into it and replace the four image placeholders with files from `screenshots/`.
5. Post `announcements-2026-12-02.md` (Twitter/Bluesky gets `1-AnimatedText.gif`, no thread).

## Also open
- [PR 8748](https://github.com/vchelaru/Gum/pull/8748) (texture-grouping docs) and [PR 8745](https://github.com/vchelaru/Gum/pull/8745) (gum-release skill): green, not merged.
- January research issues waiting on a decision: #8673, #8675, #8676, #8677.

