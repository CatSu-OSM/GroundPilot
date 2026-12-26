# General-Purpose Supervised Interaction · v0.7.0-preview.2

Measured partial acceptance on Windows x64 (`groundpilot-v0.7-generalized`). See [procedures](TESTING.md).

## Automated core regression suite

- `tests/GroundPilot.Tests.csproj -c Release`: **191 checks passed** (expanded from 140 in v0.6 and 182 in v0.7-preview.1).
- Covers: generic `AppProfile` identity verification, `ReadOnlyDefault` enforcement, restricted operation & duplicate-label rejection, semantic `Target` pattern validation, `ObjectiveTracker` multi-requirement completion checks, rejection of premature `"done"` and `ControlVisible` `"present"` claims, `StateTextChanged` verification, OCR-only rejection (`unverified_ocr_only`), and `VoiceIntent.DynamicGoal` parsing.

## Live interactive desktop trials (`--dynamic`)

Executed on an unlocked Windows x64 desktop against real WinForms UIA (`GroundPilot.TestFixture.exe`) and real Windows `charmap.exe` / `Calculator` using isolated `AutomationWorker` processes and `InputGuard`:

| Trial | Scope / Controls | Steps | Total ms | Inference ms | Dispatch ms | Verified Outcome |
|---|---|---:|---:|---:|---:|---|
| Fixture Layout A | `Edit`, `CheckBox`, `Slider`, `Button` | 4 | 6548 | 0 | 1756 | `Applied: Alice \| Sync=On \| Vol=65` |
| Fixture Layout A (restricted) | `Delete All Data` (`Button`) | 0 | — | — | — | Rejected by `PermissionBroker` |
| Fixture Layout B | `ListItem`, `Edit`, `CheckBox`, `Button` | 4 | 7554 | 0 | 2004 | `Confirmed: Beta \| Note=Ready \| Pin=On` |
| Fixture Layout C | `Slider`, `CheckBox`, `Edit`, `Button` | 4 | 6937 | 0 | 1901 | `Preview: Tag=V07 \| Bright=80 \| Night=On` |
| Character Map (`charmap.exe`) | Generic profile, 33 UIA controls | 1 (skipped) | 970 | 0 | 0 | `Advanced view` verified on final observation |
| Calculator focus check (3x) | `AppScope.Launch` | 3/3 | 506–558 / launch | — | — | 3/3 foreground activation OK |

### Observed UIA & platform findings

1. **WinForms `TrackBar` slider pattern**: WinForms `TrackBar` exposes `ValuePattern` rather than `RangeValuePattern`; `SemanticCapabilities` and `SemanticAdapter` now support both `RangeValuePattern` and `ValuePattern` on `ControlType.Slider`.
2. **WinForms `TabControl` unselected tabs**: .NET 8 WinForms `TabControl` does not expose unselected `TabPage` headers as visible `TabItem` UIA elements until selected, so automated tab switching on WinForms `TabControl` via UIA `TabItem` is a documented limitation.
3. **Physical input interruption observed**: During an earlier Layout A run when desktop input occurred mid-dispatch, `AutomationWorker` aborted with `Input, focus, or window geometry changed.` before executing `set_value`.

## Packaging, checksums, and portable verification

- `scripts/publish.ps1` produces `dist/GroundPilot-0.7.0-preview.2/` (24 files, including `fixture/GroundPilot.TestFixture.exe`) and generates/verifies `SHA256SUMS.txt`.
- `global.json` pins `.NET 8.0.x` (`rollForward: latestFeature`).
- Previous portable releases (`dist/GroundPilot-0.6.0-preview.1/`, `dist/GroundPilot-0.7.0-preview.1/`) remain preserved.

## Pending interactive, hardware, and external model gates

The following tests were **not** executed in this session and require human participation, hardware, or a local Ollama server:

- **Live Ollama dynamic planning** (Priority 6): Ollama is not installed on this machine; live LLM planning, malformed/stale model response handling, and cold/warm inference benchmarks remain pending.
- **Real human speech trial** (Priority 7): Voice dynamic routing (`VoiceIntent.DynamicGoal` + free-form Ollama routing) is implemented; live human microphone trial, echo/feedback, and microphone disconnect/reconnect hardware tests require user participation.
- **Dedicated physical interruption matrix & multi-monitor/mixed-DPI hardware** (Priority 8): Physical mouse/keyboard interruption during every phase (planning, inference, approval, verification, voice) and multi-monitor/mixed-DPI hardware tests require interactive user/hardware testing.
- **Sustained 15/30/60-minute endurance & capture FPS/GPU/VRAM benchmarks** (Priority 9): Not executed in this session.
