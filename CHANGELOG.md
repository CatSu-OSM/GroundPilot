# Changelog

## 0.8.0-preview.1 — multimodal adaptive desktop intelligence

- Added `UnifiedPerception` (`core/Multimodal.cs`): timestamped, source-tagged facts from UI Automation, OCR, local vision and verified actions; shown in the floating panel and used for spoken/typed reports.
- Added `AdaptiveRouter`, `RouteKind` and `RouteMetrics` (`core/Routing.cs`): deterministic, text-model, OCR-assisted and clarification routes with measured latency and success rate.
- Reworked `ObjectiveTracker` and `DynamicTaskEngine`: unresolved requirements block completion, every requirement and change-based outcome needs final fresh evidence, action-budget completion requires a verified claim, and observations are refreshed after model inference and after human approval.
- Improved `OllamaDynamicPlanner` for small local models: tolerant JSON normalisation (snake_case, bare expected-result strings, numeric text values), explicit expected-result rules per action, warm-up and keep-alive, and clean failure when a model is unavailable.
- Added safe supervised visual grounding (`core/VisualGrounding.cs`, `apps/desktop-windows/VisualGroundingEngine.cs`): fresh frame, local vision proposal with confidence, overlay, explicit approval, session/revision/freshness checks, hit-tested click with input guard, and independent UIA verification.
- Added Fixture Layout D (painted canvas text and button absent from UIA, opt-in `--animate` for capture benchmarks) and live `--dynamic` trials for OCR, visual grounding and natural-language model reasoning.
- Added synthetic voice regression results (`--voice`, `--compare`, `--spoken Notepad|Calculator`) and a `--soak <minutes>` sustained trial (capture FPS, UIA/OCR/task latencies, model warm-up, memory, CPU, cancellation).
- Hardened after an independent audit: fresh screen-capture frame provider in the app path, visual-grounding session/identity/budget/deadline checks before inference and before dispatch, 30 s approval window, restricted-overlap rejection, focus-only outcome rejected, and mixed model/deterministic clause progression.
- Fixed after the first manual acceptance test: typed `visually click …` goals reach supervised visual grounding, the frame-change check hashes only the visible window frame (not transparent resize borders that show GroundPilot's own scrolling log), the model box lists and auto-selects installed local Ollama models, and a wrong model name reports the installed names.
- Both manual acceptance tests passed by user report: the Calculator voice test (reported 2026-12-26) and the visual click on the rebuilt folder after the fixes (reported 2026-12-27).
- Expanded core regression suite to 314 checks. See [v0.8 acceptance report](docs/acceptance-v0.8.md).

## 0.7.0-preview.2 — generalized validation and reliability

- Fixed CI/portable packaging (`NETSDK1047` / `NETSDK1004`) in `scripts/publish.ps1` and `.github/workflows/ci.yml`, added `global.json`, and generated/verified `SHA256SUMS.txt`.
- Added `ObjectiveTracker` and `TaskOutcomeStatus` (`Completed`, `Partial`, `Interrupted`, `Failed`, `Unverifiable`) requiring final fresh-observation verification of all objective requirements.
- Hardened `SemanticAdapter` (`VerifyBeforeDispatch` on `Expand`, `Collapse`, and `NavigateMenu`), added duplicate-label ambiguity checks in `PermissionBroker.CheckSemantic`, and added `TrackBar` `ValuePattern` fallback.
- Enabled final reliable spoken objectives to use `OllamaDynamicPlanner` when selected, added live `Seen` / `Scope` / `Revoke` controls to `CaptureIndicator`, and added `--dynamic` live desktop trials (`desktop-tests/DynamicTrial.cs`).
- Expanded core regression suite to 191 checks and validated live UIA execution across Fixture Layouts A, B, C, Character Map (`charmap.exe`), and 3/3 Calculator launches. See [v0.7 acceptance report](docs/acceptance-v0.7.md).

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
