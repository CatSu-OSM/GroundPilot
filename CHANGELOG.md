# Changelog

## 0.7.0-preview.1 — general-purpose supervised interaction

- Added generic `AppProfile` and `AuthorizedSession` with `Authorize selected…` identity-verified window authorization (read-only by default).
- Enriched UIA `Target` observations with live supported patterns, read-only, expand/collapse, selection, toggle, and range metadata.
- Added universal semantic operations (`SemanticOp`, `SemanticAdapter`) and `PermissionBroker.CheckSemantic` with restricted-label and pattern validation.
- Added `DynamicPlanner`, `OllamaDynamicPlanner`, `DynamicVerification` (10 semantic outcome types), and `DynamicTaskEngine` with separate planning, inference, approval, dispatch, and verification timings.
- Added disposable multi-layout test fixture (`apps/test-fixture`, Layouts A, B, and C) and routed `VoiceIntent.DynamicGoal` through the shared permission broker.
- Improved Calculator foreground focus retries, mixed-DPI pointer tolerance, WinMM buffer cleanup on mic disconnect, and `CaptureIndicator` verified-outcome display.
- Expanded core regression suite from 140 to 182 checks. See [v0.7 acceptance report](docs/acceptance-v0.7.md).

## 0.6.0-preview.1 — adaptive editing

- Added exact multi-edit composition and opt-in local model substitutions on disposable notes.
- Reused isolated task readers, retained independent dispatch checks and added paired speech and vision benchmarks.
- Added conditional capability reports, live perception status, clearer approvals and local voice testing.

## 0.5.0-preview.1 — local voice collaboration

- Added opt-in Windows capture, level display, partial and final local recognition, cancellable Windows speech and silent mode.
- Added speech corrections, pause and supervised replanning to the existing panel. All changes still need visible approval.
- Added synthetic replay, live-device diagnostics, speech benchmarks and a separately versioned optional offline pack. See [limitations and measurements](docs/acceptance-v0.5.md).

## 0.4.0-preview.1 — supervised application tasks

- Added session profiles for Windows Notepad, File Explorer and Calculator with explicit limits, revocation and create-only export.
- Added typed goal plans, optional local translation, per-step verification, bounded read recovery and task-level approval.
- Restricted unprofiled input, added editable goals and replan controls, expanded interactive fixtures and versioned the portable output.

## 0.3.0-preview.1 — desktop interaction

- Introduced versioned actions, risk restrictions, isolated UI Automation requests and supervised outcome checks.
- Added a floating approval panel and bounded sequences, a shortcut catalog, tagged keyboard and mouse dispatch, interruption handling and a second stop hotkey when the first is unavailable.
- Restricted external actions to navigation pending application-specific authorization. Added a disposable interactive test harness and timing instrumentation.

## 0.2.0-preview.1 — visual perception

- Added continuous selected-window capture, adjustable adaptive sampling, frame geometry, visual change detection, and in-app timing metrics.
- Added optional local Tesseract OCR and read-only Ollama vision, with validated annotations in the preview.
- Added geometry, OCR parsing, and vision response regression checks.

## 0.1.1 — window capture

- Switched the preview to window-scoped Windows Graphics Capture with foreground checks and bounded frame sampling.
- Exposed the demo status text to UI Automation and added verification checks.
- Verified on Windows that the demo preview shows the updated status, pauses on focus loss and clears on emergency stop. The Release build and all 23 core checks passed.

## 0.1.0 — foundation preview

- Rebuilt the prototype around the blueprint's supervised perception, planning, authorization, execution and verification architecture.
- Added window-scoped preview, UI Automation observations, read-only and guidance modes, built-in and local Ollama planning, per-action confirmation, status overlay and emergency stop.
- Added a demo workspace, core regression tests, Windows CI, portable build script, Apache 2.0 license and project documentation.
- Validation: local Release build and framework-dependent x64 publish succeeded; all 15 core checks passed; hidden startup smoke passed (message loop responded). Interactive end-to-end desktop scenarios and live Ollama integration still need manual validation.
