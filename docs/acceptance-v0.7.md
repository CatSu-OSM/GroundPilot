# General-Purpose Supervised Interaction · v0.7.0-preview.1

Partial acceptance. Built on the verified v0.6.0-preview.1 baseline. Windows x64. See [procedures](TESTING.md).

## Automated core checks and builds

- Core regression suite (`tests/GroundPilot.Tests.csproj -c Release`): **182 checks passed** (expanded from 140), covering:
  - Generic `AppProfile` identity verification (`ProfileRegistry.VerifyIdentity`), read-only default enforcement, and restricted label blocking (`Delete All Data`, `Submit Order`, prompt-injection labels).
  - Universal semantic operations (`SemanticCapabilities`, `PermissionBroker.CheckSemantic`) across `Value`, `RangeValue`, `Toggle`, `Invoke`, `ExpandCollapse`, and `SelectionItem` patterns.
  - Rejection of unknown model-proposed actions, fabricated control IDs, ambiguous targets, disabled/password/read-only controls, out-of-range slider values, stale observations (> 3 s), expired sessions, and unmapped JSON properties.
  - Deterministic dynamic planning (`DynamicPlanner.TryPlanDeterministic`) and dynamic verification (`DynamicVerification.Verify`) across all 10 outcome conditions, confirming OCR-only matches return `unverified_ocr_only` (`Verified == false`).
  - Voice dynamic goal parsing (`VoiceIntent.DynamicGoal`) and rejection of partial or low-confidence transcripts.
- Windows Release builds succeeded with 0 warnings and 0 errors:
  - `apps/desktop-windows/GroundPilot.csproj` (`GroundPilot.exe`)
  - `apps/test-fixture/GroundPilot.TestFixture.csproj` (`GroundPilot.TestFixture.exe` with Layouts A, B, and C)
  - `desktop-tests/Live.csproj`
- Portable packaging (`scripts/publish.ps1`) produced `dist/GroundPilot-0.7.0-preview.1/` while preserving `dist/GroundPilot-0.6.0-preview.1/`.

## What is implemented for v0.7

1. **Priority 1 reliability fixes**:
   - Calculator launch & foreground activation retries (`AppScope.Launch` retries `RestoreFocus` up to 3 times and `Desktop.RestoreFocus` restores minimized windows via `SW_RESTORE`).
   - Mixed-DPI pointer tolerance (±1 px in `PhysicalInput.DispatchAsync` with full hit-test and target bounds checks retained).
   - Unmanaged WinMM buffer cleanup in `WindowsMicrophone.Capture` `finally` block on device disconnection.
2. **Generic application profiles (`core/Profiles.cs`)**:
   - `AppProfile`, `AuthorizedSession`, and `ProfileRegistry` (`ReadOnlyDefault`, `SupervisedControls`, `VerifyIdentity`).
   - User-driven `Authorize selected…` dialog in `PilotForm` inspecting exact executable path and package family.
3. **Universal semantic layer (`core/SemanticActions.cs`, `apps/desktop-windows/SemanticAdapter.cs`)**:
   - `Desktop.Read` captures live UIA `Patterns`, `IsReadOnly`, `Expanded`, `Selected`, `ToggleState`, `RangeValue`, `RangeMin`, and `RangeMax`.
   - `SemanticAdapter` executes `Focus`, `Invoke`, `Expand`, `Collapse`, `SelectItem`, `SetValue`, `SetSlider`, `Toggle`, and `NavigateMenu` inside the isolated `AutomationWorker`.
4. **Dynamic planner, execution loop, and verification (`core/DynamicPlanner.cs`, `apps/desktop-windows/DynamicTaskEngine.cs`)**:
   - Two-stage planning: < 1 ms deterministic control matching first, optional local `OllamaDynamicPlanner` (`keep_alive: "5m"`, compact `DynamicPlanRequest`) when needed.
   - Separate timing instrumentation (`PlanningMs`, `InferenceMs`, `ApprovalMs`, `DispatchMs`, `VerificationMs`).
   - 10-step bounded loop with `InputGuard` interruption, already-satisfied step skipping, and 10 semantic `ExpectedOutcomeTypes`.
5. **Multi-layout disposable test fixture (`apps/test-fixture/`)**:
   - Layouts A (Settings Form), B (List & Tabs), and C (Menus & Sliders) exposing standard UIA controls plus a restricted `Delete All Data` button.
6. **Voice & collaboration panel (`CaptureIndicator.cs`, `PilotForm.Voice.cs`, `core/Voice.cs`)**:
   - `VoiceIntent.DynamicGoal` routes natural spoken commands through the same `PermissionBroker` and `CaptureIndicator.ConfirmAsync` approval flow.
   - `CaptureIndicator` displays verified outcomes separately from pending approvals and activity.

## Pending interactive, hardware, and external model acceptance gates

The following tests require an unlocked interactive desktop, physical hardware, human participation, or a local Ollama server and were **not** executed in this automated build session:

- Live multi-layout end-to-end execution of `GroundPilot.TestFixture.exe` (Layouts A, B, C) and a second real Windows app via `Authorize selected…`.
- Live Calculator launch reliability stress test and physical mouse/keyboard interruption trials.
- Real human speech trials on the v0.7 binary, acoustic feedback/echo tests, and physical microphone disconnection/reconnection.
- Mixed-DPI multi-monitor hardware tests and elevated/protected window denial verification on live desktop.
- Live `OllamaDynamicPlanner` inference benchmarks and sustained 15/30/60-minute endurance runs.
