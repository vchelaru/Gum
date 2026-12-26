---
name: gum-tool-logging
description: Diagnostic logging and crash reporting in the Gum tool (ToolLog, ICrashReporter, Sentry). Triggers: crash report, Sentry, adding logging to hunt a bug, ToolLog, tool.log, TextureDiagnostics, "add logs", reading a log the user reproduced into.
---

# Gum Tool Logging

All tool diagnostics go through `Gum.Diagnostics.ToolLog` (`Tools/Gum.Presentation/Diagnostics/ToolLog.cs`). Never add a second logger. `Wireframe/TextureDiagnostics.cs` is an example of a thin helper that builds on it.

## Rules (from the user)

- Debug builds only. Release writes nothing and allocates nothing.
- One file per tool session, named by the time the app started, so history is kept. The user never clears or deletes a log; the agent reads the newest one.
- The agent deletes logs older than a month when it reads logs. The tool does not prune them.
- Logging grows over time: add stages and events whenever they make the picture clearer. Start lines with a searchable prefix (`texture.drop`) and rename prefixes freely.
- Never log per frame. Logging in shared runtime code (`GumCommon`, `RenderingLibrary`, `MonoGameGum`, other runtimes) is temporary and comes out once the bug is found; tool-side logging stays.
- For a setting that seems to have no effect or blurry zoomed text, search for `project.open`, `project.setting`, `project.save`, `font.output`, `zoomfont.` and, for the canvas text scale, `scalefont.` (`ProjectSettingLog`, `ToolFontGenerationCallbacks`, `CanvasZoomFontLog`).
- A test reads lines through `ToolLog.Capture` (`CapturedToolLog` in `Gum.Presentation.Tests`), which also works in Release, where CI runs.

## Where the files are

`%TEMP%\Gum\Logs\tool-yyyyMMdd-HHmmss.log`, one per session (`ToolLog.DefaultPath`); read the newest. `GUM_TOOL_LOG` overrides the path. `GumPreview` has its own log (`PreviewDebugLog`, `preview.log` plus `.previous`) that shares `DiagnosticLogFile`; tests are in `AlwaysOnDebugLogTests`.

## A drop did nothing, or only some of the selected instances changed

`tree.drop` names each tree drop and, when it changed nothing, `refused:` with the reason. `edit.paste` gives each instance a paste left out, with the reason. `edit.drag`, `edit.nudge`, `edit.align` and `edit.resize` list the element and state each selected instance was written in, and the instances left out with the reason (`SelectionEditLog`). `gesture.finishedEarly` says what ended a nudge or drag before its key or button was released, and `gesture.captureLost` that the canvas lost the pointer (Alt+Tab) with a button held. `edit.parent` gives each Parent picked in the Variables tab, exposed ones included, with the state and, when refused, the reason.

`variables.multiSelect` names the Variables rows hidden because the selected instances offer different choices.

## An edit was not saved

`SaveElement <name>` and `SaveBehavior <name>` mark each save attempt. `SaveBehavior.skipped` (Auto Save off, read-only, missing source file) and `SaveBehavior.failed` (the write threw) give the reason a behavior was not written. `ReactToPropertyValueChanged` with no save after it means the edit never reached the save.

## A file was not used, or texture coordinates changed

`variable.file` says what happened to a picked, typed or dropped file (copied, referenced where it is, canceled, or rejected with the reason). `variable.textureCoordinates` gives the coordinates that follow from Texture Address becoming Custom, and whether they were stored (an instance can only store those its component exposes). Both name the element, instance and state written to (`SetVariableLogic.DescribeTarget`).

## Crash reporting (Sentry)

Reports go through `ICrashReporter` (`Tools/Gum.Presentation/Diagnostics/CrashReporter.cs` writes local logs; `Tool/Gum.Avalonia/Diagnostics/CrashReporting/SentryCrashReporter.cs` wraps it and sends only when the user opted in). Never add a second reporting path. An error that repeats every frame goes through `CanvasRenderErrorReporter` (once per exception type plus throwing frame, silent via `ReportRecoverableSilently`); freezes are sent at the next start by `FreezeDiagnosticsPromptService` via `ReportFreeze`. The Sentry `source` tag (`canvas render`, `freeze`, ...) is what filters them.

A freeze event's Sentry stack is the next-start reporting call, not the freeze; the `.dmp` in `%APPDATA%\Gum\FreezeDiagnostics` (`dotnet-dump analyze <dmp> -c "clrstack -all"`) holds the UI thread. The `ShowModal` lines in its `.txt` are only the last dialog steps `UiFreezeWatchdog` recorded, which can be hours old. A dump whose UI thread sits idle in `GetMessage` was not blocked when captured.
