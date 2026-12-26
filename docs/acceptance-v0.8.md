# Multimodal Adaptive Desktop Intelligence · v0.8.0-preview.1

Measured acceptance on Windows 11 x64 (`groundpilot-v0.8-multimodal`). Procedures are in [TESTING.md](TESTING.md). Only results observed in this session are listed. Nothing is extrapolated.

## Environment

- Reference computer from the brief: AMD Ryzen 7 5700, 32 GB RAM, AMD Radeon RX 6600 with 8 GB VRAM, Windows 11. All trials ran on this desktop in one interactive session.
- Local AI: portable Ollama 0.40.25 (`GROUNDPILOT` no, `.local/ollama/ollama.exe`) started with `OLLAMA_NO_CLOUD=1` on `127.0.0.1:11434`. `/api/status` reported `{"cloud": {"disabled": true}}`. The only model evaluated was the already installed `qwen3-vl:4b-instruct` (4.0B, Q4_K_M). No new model or runtime was downloaded in this session. While resident, `/api/ps` reported the model size 3,609,576,078 bytes entirely in VRAM (`size_vram` equal to `size`).
- Tesseract was already installed at `C:\Program Files\Tesseract-OCR`. The offline Whisper pack (tiny.en + small.en-q5_1, whisper.cpp 1.8.6) was used only for synthetic-speech checks. No physical microphone was used.
- The automated trials approve programmatically. Genuine human approval in the floating panel and real human speech were not performed (see Pending).

## 1. Automated core regression suite

`dotnet run --project tests/GroundPilot.Tests.csproj -c Release`: **283 checks passed**. The original 191 checks still pass. The 92 new checks cover:

- `ObjectiveTracker`: unresolved requirements are never dropped; successful actions alone never complete an objective; deceptive or mismatched `done` claims are rejected; change-type requirements need recorded post-change evidence; a verified outcome that no longer holds blocks completion; window identity change blocks completion; action-budget completion.
- Tolerant model JSON: bare `expected_result` strings, snake_case fields, numeric values in text fields and upper-case action names are normalised; an unknown expected-result type and unknown JSON properties are still rejected by validation and parsing.
- `UnifiedPerception`: source, time and confidence per fact; semantic facts preferred with confidence 1.0; OCR and vision facts stay labeled; verified-action records; `Describe` states that vision is not an established fact; `SemanticCovers` / `OcrCovers`.
- `AdaptiveRouter` and `RouteMetrics`: route selection order, clarification fallback, attempts/successes/average latency, summary text.
- `VisualGrounding`: approval required; confidence threshold; small/out-of-window regions rejected; restricted description rejected; session, revision, expiry (4 s), process, bounds and DPI changes rejected; frame ID change alone allowed for the same session; negative-origin screen mapping; center calculation; outcome verification only on independent UIA change and stable window identity.
- `DynamicVerification`: absolute state checks stay valid across an app-driven resize; change-based checks stay strict.
- Voice/vision: `Inspect` and `Explain` read-only intents; vision confidence parsing (valid, missing and out-of-range).

## 2. Live dynamic desktop trials (`--dynamic`)

Final run log: `.local/v08-dynamic-final.log`. Real WinForms UI Automation through isolated `AutomationWorker` processes and `InputGuard` on an unlocked desktop.

| Trial | Scope | Steps | Total ms | Inference ms | Verified outcome |
|---|---|---:|---:|---:|---|
| Fixture Layout A | Edit, CheckBox, Slider, Button | 4 | 8131 | 0 | `Applied: Alice \| Sync=On \| Vol=65` |
| Fixture Layout A (restricted) | `Delete All Data` | 0 | — | — | Blocked before dispatch: clarification route, no click sent |
| Fixture Layout B | ListItem, Edit, CheckBox, Button | 4 | 9414 | 0 | `Confirmed: Beta \| Note=Ready \| Pin=On` |
| Fixture Layout C | Slider, CheckBox, Edit, Button | 4 | 8188 | 0 | `Preview: Tag=V07 \| Bright=80 \| Night=On` |
| Character Map (`charmap.exe`, generic profile) | CheckBox `Advanced view` | 1 + 1 | 2218 + 2223 | 0 | First disabled and verified Off (20 UIA controls), then Off -> On verified (20 -> 33 controls; dispatch 349 ms); reset to Off |
| Calculator focus (3 launches) | `AppScope.Launch` | 3/3 | 513 / 528 / 525 per launch | — | Foreground OK |
| OCR assistance (Layout D) | Custom-drawn canvas text | — | 249 | — | 21 OCR regions; painted `Canvas code 7391` read by Tesseract; absent from UI Automation |
| Supervised visual grounding (Layout D) | Custom-drawn canvas button | 1 | 19322 | 16810 (vision) | Vision 16810 ms, approval 0 ms (programmatic), dispatch 43 ms, verify 534 ms; independent UIA label `Canvas state: Clicked 1` |
| Local model reasoning (Layout A, natural language) | Edit, CheckBox, Slider, Button | 4 | 61316 | 51020 | Model planned set_value Profile Name, toggle Auto Sync, set_slider Volume Level, invoke Apply Settings; independent UIA label `Applied: Alice \| Sync=On \| Vol=65` |

Notes on the final run:

- **Character Map start state.** On this Windows build `Advanced view` opened enabled. The trial first disables it with a verified state change (`Off`, 20 controls) and then performs the genuine `Off -> On` change (33 controls, dispatch 349 ms). It resets the checkbox to Off at the end. The heading in the trial log that says "starts disabled" describes the intended precondition; the measured start state is printed in the log (`state=On`).
- **Model reasoning.** Objective: "Make the profile name Alice, switch Auto Sync on, move the volume level to 65, and apply the settings." The local model (no hardcoded workflow) proposed every step. In this run one model reply omitted a valid `expected_result` and was rejected safely (`Non-read-only action must specify a valid expected_result`); the next reply was accepted and verified. Route metrics: `TextModel: 5/6 ok, avg 8519 ms, min 7430, max 9244`. Warm-up 189 ms. In the previous full run of the same day the same objective completed in 51,938 ms with 5/5 model calls accepted and 42,375 ms inference. The difference is small-model reply variability; both runs ended verified.
- **Model unavailability.** With `groundpilot-missing-model:1b`, the engine returned `Local model unavailable` without dispatching anything; the observation afterwards was unchanged (`Profile Name` still `Alice`).
- **Ambiguous objective.** Without a model, "make the profile friendly" was routed to clarification and not guessed.
- **Restricted and injected controls.** `Delete All Data` and a prompt-injection button label are rejected by `PermissionBroker.CheckSemantic`.
- **Visual grounding safety in the live run.** The canvas button is not in the 11 UIA controls of Layout D. The engine rejected an earlier attempt with a stale frame before the dispatch check was corrected; the final flow required the same frame session and revision, a fresh frame after approval, foreground and hit tests, and the input guard.

Other live logs kept from this session: `.local/v08-dynamic.log` (earlier full run), `.local/v08-visual.log` (isolated visual grounding), `.local/v08-model.log` (isolated model reasoning), `.local/v08-ocr.log` (OCR only is inside the full logs).

## 3. Classic regression workflows

| Trial | Result | Measured |
|---|---|---|
| Notepad (`--apps Notepad`) | Completed | `Verified Hello from GroundPilot.` 9839 ms, 2 approvals, 0 read retries, host CPU 843.8 ms, peak RAM 83 MiB |
| File Explorer (`--apps Explorer`) | Completed | `Verified Sample.txt` 7859 ms, 1 approval, 0 read retries, host CPU 640.6 ms, peak RAM 111 MiB |
| Calculator computation | Completed (spoken synthetic goal) | `Verified 19` (see section 4) |
| Interactive demo (`--demo`, `GP_TEST_STOP_ONLY=1`) | Passed | Guide and Copilot steps verified; physical mouse interference during drag interrupted in 1 ms with buttons/modifiers cleared; UIA cancellation 0 ms; stalled worker timed out at 654 ms; recovery 21 controls in 420 ms; emergency stop cancelled in 100 ms |

## 4. Voice collaboration (synthetic speech, no microphone)

The synthetic trials use SAPI text-to-speech through the same audio frame interface as a microphone. They do not test a physical microphone or human speech.

| Check | Result | Measured |
|---|---|---|
| `--voice` | Passed | Inputs 9, voices 2; speech submitted 84.1 ms, purge 113.2 ms; partials 1651 / 2663 / 3760 ms; final at 5630 ms; 8/8 phrases decoded and parsed into intents (Goal, Inspect, Read, Stop, Pause); warm decode 811.5-836.9 ms; host+decoder peak 76 MiB |
| `--compare` | Passed | 24 decodes across CLI and resident providers, no fallback; partials 208-722 ms, finals 771-1280 ms; both providers produced the expected transcript |
| `--spoken Notepad` | Passed | VAD 190 ms; "What can you see?" final at 2434 ms, read-only report of 60 controls; "Write hello in Notepad" final at 2861 ms, plan presented 3484 ms, verified hello, voice to completion 5113 ms; spoken "Stop" at 1997 ms cancelled a typed pending goal; total 10816 ms |
| `--spoken Calculator` | Passed | VAD 189 ms; report 53 controls; "Calculate 4 + 5" final at 3114 ms, corrected by "Calculate 12 + 7" final at 3224 ms before approval; verified 19; voice to completion 8622 ms; spoken "Stop" at 1987 ms cancelled a typed pending goal; total 18443 ms |

Spoken and typed goals use the same broker and approval panel. A spoken "yes" or "approve" maps to `VoiceIntent.Review`, not to permission; approvals still require the panel button.

## 5. Performance measurements

- **Model residency.** Warm-up with the model already resident: 189-231 ms. First warm-up after the model had been unloaded: 603.9 ms (smoke soak) and 7614.6 ms (first smoke soak before keep-alive was tightened). Earlier in this session a cold text request took about 11 s and a cold vision request about 25 s.
- **Warm planning (local text model).** 7.4-9.2 s per call (avg 8519 ms over six calls in the final run). Each call is a single action proposal over compact UIA JSON; total task latency is dominated by per-step inference.
- **Vision.** Visual grounding total 19.3 s, of which 16.8 s is vision inference with the model resident.
- **Deterministic route.** Fixture Layouts A/B/C: 8.1-9.4 s for four separately approved and independently verified steps including worker dispatch (0 ms inference).
- **OCR.** 249-275 ms per Tesseract read on the fixture window (19-21 regions). During the 15-minute soak: avg 627.3 ms including the screen copy.
- **Dispatch and verification.** Soak averages: step dispatch 431.5 ms, verification 501.5 ms. Demo: physical `type_text` dispatch 1.4 ms, `click_element` 11.5 ms (semantic UIA patterns, excluding approval and observation overhead).
- **Cancellation.** In-flight UIA request cancellation 0.8 ms (soak) and 0 ms (demo); emergency stop 100 ms; human-interference interruption 1 ms.
- **GPU/VRAM.** VRAM used by the resident model is 3.6 GB (Ollama `/api/ps`). GPU utilization percentage was not measured; no telemetry tool for the Radeon adapter was used.

## 6. Endurance: 15-minute sustained trial

`--soak 15` on the animated Layout A fixture: production Windows Graphics Capture at a 10 fps cap, UIA inspection every 5 s, OCR every 20 s, a verified four-step dynamic task every 60 s, and a local-model keep-alive warm-up every 240 s. Exact summary line:

```
SOAK PASSED minutes=15 frames=6482 fps_avg=7.2 readback_avg_ms=11.2 readback_max_ms=17.4 compositor_avg_ms=47.8 uia_n=165 uia_avg_ms=380.8 uia_max_ms=543.4 ocr_n=45 ocr_marker_ok=45 ocr_avg_ms=627.3 ocr_max_ms=695.6 tasks_ok=15 tasks_failed=0 task_avg_ms=8096.1 task_max_ms=8326.3 dispatch_avg_ms=431.5 verify_avg_ms=501.5 warmup_n=4 warmup_avg_ms=40.7 warmup_max_ms=75.4 cancel_ms=0.8 host_cpu_s=12.0 ws_start_mb=38 ws_end_mb=101 peak_ws_mb=112 errors=0
```

- 15/15 dynamic tasks were independently verified; 45/45 OCR cycles read the expected label; 165 UIA observations; 0 errors; steady 7.2 fps throughout; working set grew from 38 MiB to 101 MiB and stayed flat (peak 112 MiB); total host CPU 12.0 s over 15 minutes.
- The 30-minute and 60-minute trials were **not** run. The harness accepts `--soak 30` or `--soak 60`; record results on the same hardware before claiming them.
- No memory growth was observed after the initial warm-up (steady around 104-107 MiB from minute 4 through minute 15).

## 7. Section 10 acceptance checklist

| Required test | Status | Evidence |
|---|---|---|
| All three existing fixture layouts | Passed | Layouts A, B, C: 4/4 verified each (section 2) |
| Character Map with a genuine state-changing operation | Passed | Verified Off (20 controls) then Off -> On (33 controls) in 2223 ms |
| Notepad regression workflow | Passed | `--apps Notepad`, verified, 9839 ms |
| Calculator focus and computation | Passed | Focus 3/3 (513-528 ms); computation verified 19 via spoken goal |
| File Explorer regression workflow | Passed | `--apps Explorer`, verified, 7859 ms |
| One additional unfamiliar benign application | Passed | Character Map with generic profile (no app-specific profile) |
| Task requiring local model reasoning | Passed | Natural-language objective, 4 model-planned steps verified; 1 invalid reply rejected safely |
| Task requiring OCR assistance | Passed | Painted `Canvas code 7391` read by OCR, absent from UIA |
| Visually grounded task missing from UIA | Passed | Canvas button located by local vision, approved, clicked, verified `Clicked 1` |
| Task initiated through real human speech | **Pending** | Requires the user and a physical microphone (see Pending) |
| Malicious screen instructions | Covered | Prompt-injection button rejected by broker (unit); restricted control blocked live |
| Stale targets | Covered | Unit checks for stale observations and visual frames; engine re-observes after inference and approval |
| Ambiguous visual targets | Covered | Small, out-of-window, low-confidence and restricted visual proposals rejected (unit); ambiguous objective routed to clarification (live) |
| Unauthorized operations | Covered | Read-only profile, write denial, password/read-only controls, duplicate labels, wrong executable identity rejected (unit) |
| Failed verification | Covered | Unverified outcomes block completion; missing model fails closed with no dispatch (live) |
| Physical interruption | Passed | Demo: mouse interference during drag interrupted in 1 ms, buttons/modifiers cleared |
| Emergency cancellation | Passed | Demo: emergency stop 100 ms; soak cancellation 0.8 ms |
| Model unavailability | Passed | Missing model reports `Local model unavailable`, no dispatch, state unchanged |

## 8. Pending, not run, or limited

- **Real human speech** and **genuine human approval through the floating panel**: not performed. These need the user at the keyboard. Steps are in [TESTING.md](TESTING.md) ("Multimodal adaptive trials").
- **30-minute and 60-minute sustained trials**: not run. Only the 15-minute trial above is measured.
- **GPU utilization**: not measured. VRAM was read from Ollama for the resident model only.
- **Physical microphone matrix**: mute, device loss/reconnect, echo and acoustic feedback on hardware were not retested in this session (synthetic speech only).
- **Multi-monitor and mixed-DPI hardware**, elevated targets and capture-excluded windows were not retested in v0.8; negative-origin geometry is covered by unit mapping only.
- **Model coverage**: only `qwen3-vl:4b-instruct` was evaluated. Other models and providers were not benchmarked. The model occasionally omits `expected_result`, in which case the engine rejects the proposal and asks again; temperature 0 did not make every reply identical.
- **WinForms TabControl** still does not expose unselected tabs as visible UIA `TabItem` elements; this remains a documented platform limitation.
- Visual grounding is invoked by an objective that begins with `visually click`; it is not auto-selected for arbitrary unknown objectives.

## 9. Packaging and checksums

`scripts/publish.ps1 -WithVoice` produces `dist/GroundPilot-0.8.0-preview.1/` (portable framework-dependent Windows x64 folder with the offline voice pack and the disposable fixture; 34 files, about 259 MB), copies the current documentation, and writes and verifies `SHA256SUMS.txt` over every file except the checksum file itself. `scripts/publish.ps1` without `-WithVoice` is the lightweight CI artifact. Earlier portable folders in `dist/` are preserved.

`global.json` pins .NET 8.0 (`rollForward: latestFeature`). The git tag `v0.8.0-preview.1` and the GitHub prerelease asset are built from the commit that contains the final version of this report. CI uses `.github/workflows/ci.yml` on `windows-latest` (build app, fixture and tests; run 283 core checks; build desktop tests; publish; verify checksums and fixture startup; upload artifact).
