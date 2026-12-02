| Tool (Debug build) | Before | After | Change |
|---|---:|---:|---:|
| Launch to project tree | 9.7 s | 7.1 s | -26% |
| Project load before the tree draws | 2.4 s | 1.5 s | -39% |
| Project file read | ~620 ms | ~285 ms | -50% |
| Error refresh on load | 1,001 ms | 654 ms | -35% |

| Runtime build time (desktop Release, per element) | Before | After | Change |
|---|---:|---:|---:|
| Built by name | 84 µs | ~62 µs | -25% |
| Generated code | 69 µs | ~50 µs | -27% |
| Generated code, layout suspended | 48 µs | 29 µs | -39% |

| Runtime memory | Before | After |
|---|---:|---:|
| Per generated element build | 14.1 KB | 12.3 KB |
| Per idle frame, focused TextBox | 72 B | 0 |
| Per idle frame, open ComboBox | 104 B | 0 |
| Per idle frame, tooltip open | 152 B | 0 |
