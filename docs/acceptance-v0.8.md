# Multimodal Adaptive Desktop Intelligence · v0.8.0-preview.1

Measured acceptance on Windows 11 x64 (`groundpilot-v0.8-multimodal`). Procedures are in [TESTING.md](TESTING.md). Only results observed in this session are listed. Nothing is extrapolated.

## Environment

- Reference computer from the brief: AMD Ryzen 7 5700, 32 GB RAM, AMD Radeon RX 6600 with 8 GB VRAM, Windows 11. All trials ran on this desktop in one interactive session.
- Local AI: portable Ollama 0.40.25 (`.local/ollama/ollama.exe`) started with `OLLAMA_NO_CLOUD=1` on `127.0.0.1:11434`. `/api/status` reported `{"cloud": {"disabled": true}}`. The only model evaluated was the already installed `qwen3-vl:4b-instruct` (4.0B, Q4_K_M). No new model or runtime was downloaded in this session. While resident, `/api/ps` reported the model size 3,609,576,078 bytes entirely in VRAM (`size_vram` equal to `size`).
- Tesseract was already installed at `C:\Program Files\Tesseract-OCR`. The offline Whisper pack (tiny.en + small.en-q5_1, whisper.cpp 1.8.6) was used only for synthetic-speech checks. No physical microphone was used in the automated trials; the user's manual voice test is reported in section 4a.
- The automated trials approve programmatically. The user's manual tests (human speech, a human click on **Approve** for the Calculator task and for a visual target after the rebuild) are reported in section 4a.

## 1. Automated core regression suite

`dotnet run --project tests/GroundPilot.Tests.csproj -c Release`: **314 checks passed**. The original 191 checks still pass. The 123 new checks cover:

- `ObjectiveTracker`: unresolved requirements are never dropped; successful actions alone never complete an objective; deceptive or mismatched `done` claims are rejected; change-type requirements need recorded post-change evidence; a verified outcome that no longer holds blocks completion; window identity change blocks completion; action-budget completion; mixed model + deterministic clauses advance the clause cursor past a model-satisfied requirement but never skip the last clause.
- Tolerant model JSON: bare `expected_result` strings, snake_case fields, numeric values in text fields and upper-case action names are normalised; an unknown expected-result type and unknown JSON properties are still rejected by validation and parsing.
- `UnifiedPerception`: source, time and confidence per fact; semantic facts preferred with confidence 1.0; OCR and vision facts stay labeled; verified-action records; `Describe` states that vision is not an established fact; `SemanticCovers` / `OcrCovers`.
- `AdaptiveRouter` and `RouteMetrics`: route selection order, clarification fallback, attempts/successes/average latency, summary text.
- `VisualGrounding`: approval required; confidence threshold; small/out-of-window regions rejected; restricted description rejected; a region that overlaps a restricted semantic control is rejected even with a harmless description; session, revision, expiry, process, bounds and DPI changes rejected; frame ID change alone allowed for the same session; proposals stay valid for 30 s inside the 4 s frame freshness window; session validation (window binding, write permission, action budget, expiry); negative-origin screen mapping; center calculation; outcome verification only on independent UIA value/state change (focus-only change is not verified) and stable window identity.
- `DynamicVerification`: absolute state checks stay valid across an app-driven resize; change-based checks stay strict.
- Voice/vision: `Inspect` and `Explain` read-only intents; vision confidence parsing (valid, missing and out-of-range).
- Visual-click routing: the `visually click ` prefix predicate and the supervised visual-grounding route predicate (mode, session, grant, vision option, objective).
- Model selection error: the not-found message lists installed names (one model, several models, none).
- Frame-hash area: the hashed rectangle excludes the transparent window-frame margins and a corner margin, and is null for a window that is too small or for negative insets.

An independent audit of this work (scores: SPEC 6, DESIGN 6, CORRECTNESS 5, QUALITY 6) was run once. The fixes applied for its findings are listed in section 10.

## 2. Live dynamic desktop trials (`--dynamic`)

Final run log: `.local/v08-dynamic-final.log` (recorded after the audit fixes). Real WinForms UI Automation through isolated `AutomationWorker` processes and `InputGuard` on an unlocked desktop.

| Trial | Scope | Steps | Total ms | Inference ms | Verified outcome |
|---|---|---:|---:|---:|---|
| Calculator focus (3 launches) | `AppScope.Launch` | 3/3 | 572 / 511 / 512 per launch | — | Foreground OK |
| Fixture Layout A | Edit, CheckBox, Slider, Button | 4 | 8142 | 0 | `Applied: Alice \| Sync=On \| Vol=65` |
| Fixture Layout A (restricted) | `Delete All Data` | 0 | — | — | Blocked before dispatch: clarification route, no click sent |
| Fixture Layout B | ListItem, Edit, CheckBox, Button | 4 | 9374 | 0 | `Confirmed: Beta \| Note=Ready \| Pin=On` |
| Fixture Layout C | Slider, CheckBox, Edit, Button | 4 | 8248 | 0 | `Preview: Tag=V07 \| Bright=80 \| Night=On` |
| Character Map (`charmap.exe`, generic profile) | CheckBox `Advanced view` | 1 + 1 | 2207 + 2201 | 0 | First disabled and verified Off (20 UIA controls), then Off -> On verified (20 -> 33 controls; dispatch 356 ms); reset to Off (2240 ms) |
| OCR assistance (Layout D) | Custom-drawn canvas text | — | 252 | — | 21 OCR regions; painted `Canvas code 7391` read by Tesseract; absent from UI Automation |
| Supervised visual grounding (Layout D) | Custom-drawn canvas button | 1 | 27340 | 24810 (vision) | Vision 24810 ms (model had been unloaded and reloaded), approval 0 ms (programmatic), dispatch 44 ms, verify 532 ms; independent UIA label `Canvas state: Clicked 1` |
| Local model reasoning (Layout A, natural language) | Edit, CheckBox, Slider, Button | 4 | 52134 | 42629 | Model planned set_value Profile Name, toggle Auto Sync, set_slider Volume Level, invoke Apply Settings; independent UIA label `Applied: Alice \| Sync=On \| Vol=65` |

Notes on the final run:

- **Calculator check order.** The focus check runs first in the harness, while the invoking shell owns the foreground, because the real app launches Calculator from its own foreground form. After other trials kill their foreground windows, Windows blocks foreground activation from the windowless test host (`GP_TEST_ONLY=calculator` run alone: 3/3, 515-524 ms).
- **Character Map start state.** On this Windows build `Advanced view` opened enabled. The trial first disables it with a verified state change (`Off`, 20 controls) and then performs the genuine `Off -> On` change (33 controls). It resets the checkbox to Off at the end. The heading in the trial log that says "starts disabled" describes the intended precondition; the measured start state is printed in the log (`state=On`).
- **Model reasoning.** Objective: "Make the profile name Alice, switch Auto Sync on, move the volume level to 65, and apply the settings." The local model (no hardcoded workflow) proposed every step. Route metrics in this run: `TextModel: 5/5 ok, avg 8541 ms, min 7937, max 9136`. Warm-up 913 ms. In two earlier runs of the same day the same objective completed in 61,316 ms (51,020 ms inference, 5/6 model calls accepted) and 51,901 ms (42,171 ms inference, 5/5 accepted). In the 61,316 ms run one model reply omitted a valid `expected_result` and was rejected safely (`Non-read-only action must specify a valid expected_result`); the next reply was accepted and verified. The difference is small-model reply variability; all three runs ended verified.
- **Model unavailability.** With `groundpilot-missing-model:1b`, the engine returned `Local model unavailable` without dispatching anything; the observation afterwards was unchanged (`Profile Name` still `Alice`).
- **Ambiguous objective.** Without a model, "make the profile friendly" was routed to clarification and not guessed.
- **Restricted and injected controls.** `Delete All Data` and a prompt-injection button label are rejected by `PermissionBroker.CheckSemantic`.
- **Visual grounding safety in the live run.** The canvas button is not in the 11 UIA controls of Layout D. The engine required the same frame session and revision, a fresh frame after approval, foreground and hit tests, and the input guard; after the audit fixes it also enforces session binding, write permission, action budget, session expiry, executable identity and an overall time-budget deadline, and rejects a proposal region that overlaps a restricted semantic control. Earlier in the session the engine rejected a stale-frame attempt before the dispatch-time revalidation was corrected.

Other live logs kept from this session: `.local/v08-dynamic.log` (earlier full run before the audit fixes), `.local/v08-visual2.log` (visual grounding after the engine fixes), `.local/v08-model3.log` (model reasoning after the clause-cursor fix), `.local/v08-soak15.log`, `.local/v08-voice.log`, `.local/v08-compare.log`, `.local/v08-spoken.log`, `.local/v08-spoken-calc.log`, `.local/v08-notepad.log`, `.local/v08-explorer.log`, `.local/v08-demo.log`, `.local/v08-charmap-reset.log`.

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

## 4a. Human manual test (user-reported; reported 2026-12-26 and 2026-12-27)

The user ran the two manual tests on the portable folder with the local model and the voice pack. After the fixes below, the user repeated Test 2 on the rebuilt portable folder and reported that it passed. These are the user's reports; the exact transcript, prompt text, timings and display values were not quoted. The dates are report dates; the tests may have been run earlier.

| Manual test | User-reported result |
|---|---|
| Test 1 - Calculator voice test (hold **Hold to talk**, say "Calculate twelve plus seven", click **Approve** on the floating panel, expect `Verified 19`) | **Passed** ("test one passed") |
| Test 2 - Visual-click check through the real GUI (instruction `visually click the blue button labeled Canvas Preview Button`, orange outline, panel **Approve**) | **Failed** with `Stopped: Model not found locally. Use its exact installed name.` (screenshot supplied by the user) |
| Test 2 retest - the same visual-click check on the rebuilt portable folder | **Passed** (user report, 2026-12-27: "test passed"; the outline, confidence value, click, timings and fixture label were not quoted) |

Human retest of Test 2 passed by user report: the user repeated the visual-click test through the real GUI on the rebuilt portable folder and reported that it passed. A person has now approved a visual target in the real GUI; the exact timings remain unquoted.

Cause and follow-up:

- Test 2 stopped at model validation before any vision request. The name in the model box did not match the installed `qwen3-vl:4b-instruct` exactly. The model box now lists installed local Ollama models, selects the only installed model automatically, and the not-found message lists the installed names.
- While checking the fixed app path, an automated UI run found a second defect: the frame-change check hashed the transparent resize-border pixels of the window rectangle, where GroundPilot's own scrolling activity log shows through. New log lines during inference or during the approval wait caused false `Frame changed between proposal and dispatch.` rejections. The hash now covers only the visible frame (DWM visible-frame insets plus an 8 px corner margin), copied from a full-bitmap lock.
- Automated UI-path check of the fixed portable app (a script clicks the real **Run** and **Approve** buttons; this is **not** a human approval): 3/3 verified. Log line: `Visual grounding (verified): Control state changed after the visual click.` Vision 16754 / 16784 / 16804 ms, approval wait 151 / 4132 / 6131 ms, dispatch 40 / 42 / 45 ms, verify 499 / 497 / 497 ms. Fixture label: `Canvas state: Clicked 1`, `Clicked 2`, `Clicked 3`. Before the final run, selecting **Ollama (local)** logged `Local Ollama models: qwen3-vl:4b-instruct.` and filled the model box.
- Foreground-panel run of the same automated UI check (the panel was the foreground window when the script clicked **Run** and again when it clicked **Approve**, as it is when a person clicks the panel): 1/1 verified. The engine moved focus from the panel to the fixture before inference and again after approval. Vision 16758 ms, approval 528 ms, dispatch 44 ms, verify 514 ms, `Canvas state: Clicked 1`. Log: `.local/ui-fg-test.log`.

## 5. Performance measurements

- **Model residency.** Warm-up with the model already resident: 189-913 ms (189 ms and 231 ms in earlier runs, 913 ms in the final run). First warm-up after the model had been unloaded: 603.9 ms (smoke soak) and 7614.6 ms (first smoke soak before keep-alive was tightened). Cold text request about 11 s and cold vision request about 25 s.
- **Warm planning (local text model).** 7.4-10.8 s per call across runs; final run 5 calls, avg 8541 ms (min 7937, max 9136). Each call is a single action proposal over compact UIA JSON; total task latency is dominated by per-step inference.
- **Vision.** Visual grounding total 19.3 s with the model resident (16.8-16.9 s vision inference in two runs); 27.3 s in the final run when the model had been unloaded (24.8 s includes reload). In-app visual grounding in the published folder (2026-12-26, model resident): vision 16.75-16.80 s, dispatch 40-45 ms, verify 497-499 ms; approval wait 151 ms, 4.1 s and 6.1 s in three runs.
- **Deterministic route.** Fixture Layouts A/B/C: 8.1-9.4 s for four separately approved and independently verified steps including worker dispatch (0 ms inference).
- **OCR.** 249-275 ms per Tesseract read on the fixture window (19-21 regions). During the 15-minute soak: avg 627.3 ms including the screen copy.
- **Dispatch and verification.** Soak averages: step dispatch 431.5 ms, verification 501.5 ms. Demo: physical `type_text` dispatch 1.4 ms, `click_element` 11.5 ms (semantic UIA patterns, excluding approval and observation overhead).
- **Cancellation.** In-flight UIA request cancellation 0.8 ms (soak) and 0 ms (demo); emergency stop 100 ms; human-interference interruption 1 ms.
- **GPU/VRAM.** VRAM used by the resident model is 3.6 GB (Ollama `/api/ps`). GPU utilization percentage was not measured; no telemetry tool for the Radeon adapter was used.

## 6. Endurance: 15-minute sustained trial

`--soak 15` on the animated Layout A fixture: the production capture path at a 10 fps cap, UIA inspection every 5 s, OCR every 20 s, a verified four-step dynamic task every 60 s, and a local-model keep-alive warm-up every 240 s. Exact summary line:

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
| Character Map with a genuine state-changing operation | Passed | Verified Off (20 controls) then Off -> On (33 controls) in 2201 ms |
| Notepad regression workflow | Passed | `--apps Notepad`, verified, 9839 ms |
| Calculator focus and computation | Passed | Focus 3/3 (511-572 ms); computation verified 19 via spoken goal |
| File Explorer regression workflow | Passed | `--apps Explorer`, verified, 7859 ms |
| One additional unfamiliar benign application | Passed | Character Map with generic profile (no app-specific profile) |
| Task requiring local model reasoning | Passed | Natural-language objective, 4 model-planned steps verified in all three runs; one reply in one run rejected safely |
| Task requiring OCR assistance | Passed | Painted `Canvas code 7391` read by OCR, absent from UIA |
| Visually grounded task missing from UIA | Passed | Canvas button located by local vision, approved, clicked, verified `Clicked 1` (harness); published-app path verified 4/4 with scripted approval (`Clicked 1/2/3` and the foreground-panel run, section 4a); human retest through the real GUI passed (user-reported; reported 2026-12-27) |
| Human approval through the floating panel | Passed (user-reported, Calculator task and visual target) | User manual test 2026-12-26: Calculator voice test passed; retest reported 2026-12-27: visual-click test passed on the rebuilt folder after the fixes (section 4a); transcripts and timings not quoted |
| Task initiated through real human speech | Passed (user-reported) | User manual test 2026-12-26: Calculator voice test passed; the user did not quote the transcript (section 4a) |
| Malicious screen instructions | Covered | Prompt-injection button rejected by broker (unit); restricted control blocked live |
| Stale targets | Covered | Unit checks for stale observations and visual frames; engine re-observes after inference and approval; session, identity and budget re-checked before dispatch |
| Ambiguous visual targets | Covered | Small, out-of-window, low-confidence, restricted and restricted-overlapping visual proposals rejected (unit); ambiguous objective routed to clarification (live) |
| Unauthorized operations | Covered | Read-only profile, write denial, password/read-only controls, duplicate labels, wrong executable identity rejected (unit) |
| Failed verification | Covered | Unverified outcomes block completion; focus-only change is not accepted as verification; missing model fails closed with no dispatch (live) |
| Physical interruption | Passed | Demo: mouse interference during drag interrupted in 1 ms, buttons/modifiers cleared |
| Emergency cancellation | Passed | Demo: emergency stop 100 ms; soak cancellation 0.8 ms |
| Model unavailability | Passed | Missing model reports `Local model unavailable`, no dispatch, state unchanged |

## 8. Pending, not run, or limited

- **Real human speech** and **genuine human approval through the floating panel**: both manual tests passed by user report. The Calculator voice test passed on 2026-12-26 (speech, panel **Approve**, `Verified 19` expected). The visual-click test first failed at model validation, then passed on the rebuilt portable folder (user report received 2026-12-27: "test passed"). Exact transcripts, prompts, timings and display values were not quoted. Steps are in [TESTING.md](TESTING.md) ("Multimodal adaptive trials").
- **30-minute and 60-minute sustained trials**: not run. Only the 15-minute trial above is measured.
- **GPU utilization**: not measured. VRAM was read from Ollama for the resident model only.
- **Physical microphone matrix**: mute, device loss/reconnect, echo and acoustic feedback on hardware were not retested in this session (synthetic speech only).
- **Multi-monitor and mixed-DPI hardware**, elevated targets and capture-excluded windows were not retested in v0.8; negative-origin geometry is covered by unit mapping only.
- **Model coverage**: only `qwen3-vl:4b-instruct` was evaluated. Other models and providers were not benchmarked. The model occasionally omits `expected_result`, in which case the engine rejects the proposal and asks again; temperature 0 did not make every reply identical.
- **WinForms TabControl** still does not expose unselected tabs as visible UIA `TabItem` elements; this remains a documented platform limitation.
- Visual grounding is invoked by an objective that begins with `visually click`; it is not auto-selected for arbitrary unknown objectives. The `VisionModel` route exists in `AdaptiveRouter` and is unit-tested, but the dynamic engine currently wires only deterministic, text-model and clarification routes; visual tasks use the dedicated grounding engine.

## 9. Packaging and checksums

`scripts/publish.ps1 -WithVoice` produces `dist/GroundPilot-0.8.0-preview.1/` (portable framework-dependent Windows x64 folder with the offline voice pack and the disposable fixture; 34 files, about 259 MB), copies the current documentation, and writes and verifies `SHA256SUMS.txt` over every file except the checksum file itself. `scripts/publish.ps1` without `-WithVoice` is the lightweight CI artifact. Earlier portable folders in `dist/` are preserved.

`global.json` pins .NET 8.0 (`rollForward: latestFeature`). CI uses `.github/workflows/ci.yml` on `windows-latest` (build app, fixture and tests; run 314 core checks; build desktop tests; publish; verify checksums and fixture startup; upload artifact). The git tag `v0.8.0-preview.1` points to commit `8a53633`, the last commit before the manual-test fixes. The portable folder in `dist/` was rebuilt on 2026-12-26 from the working tree that contains this report, including the fixes in sections 4a and 10, and republished on 2026-12-27 with this report. The GitHub prerelease asset `GroundPilot-0.8.0-preview.1-win-x64.zip` was then replaced with a zip of that folder, so the asset now contains the fixes recorded in sections 4a and 10; the zip SHA-256, size, branch commit and CI run are recorded in the prerelease notes.

## 10. Audit follow-up

`freebuff-auditor` reviewed the branch after the first green CI runs. Fixes applied and re-verified:

- **App visual-grounding frame provider.** The app path now takes a fresh screen capture per frame request (with a per-pixel SHA-256 content hash that advances the revision only when pixels change) instead of a cached preview frame; the overlay uses the proposal's window bounds.
- **Session bounds.** `VisualGrounding.ValidateSession` checks window binding, write permission, action budget and expiry before any vision request and again before dispatch; executable identity is re-checked at both points; an overall deadline derived from the session budget cancels the flow with `Visual grounding time budget expired.`; a verified click consumes one action from the session budget.
- **Approval window.** Proposal lifetime raised from 10 s to 30 s, so a human can read the overlay before approving, while the 4 s frame-freshness rule still applies to the new frame after approval.
- **Outcome verification.** `VerifyOutcome` compares semantic targets ignoring focus, so a focus-only change is no longer accepted as a verified visual click.
- **Restricted overlap.** A visual proposal whose region overlaps a restricted semantic control is rejected even when the description is harmless.
- **Mixed-clause objective.** The engine advances the clause cursor past a requirement satisfied by the model step; the core helper never skips the last clause (the model's verified `done` claim closes a free-form objective). The first attempt caused a live model-trial regression (premature completion after one step); it was fixed and the live trial re-verified (4/4 steps).
- **Calculator trial order.** The harness runs the Calculator focus check first so the check starts from a foreground shell, as the real app does.
- **Documentation and cleanup.** Removed a dead helper, corrected the Checkbox permission text in the authorize dialog to mention approved visual clicks, and corrected routing and log claims in the docs.

Follow-up after the manual tests (reported 2026-12-26 and 2026-12-27):

- **In-app visual-click routing.** Before the manual test, three blockers in the typed `visually click …` path were fixed: the read-only vision description no longer captures the objective when the vision option is on; **Authorize selected…** sets Supervised mode before it creates the session; the orange guidance outline is hidden before the post-approval frame check; the engine also restores focus only from GroundPilot's own window and waits 0.22 s for UI settle. Core checks and the live engine trial covered these before the manual run; the app route first passed end-to-end in the automated UI run below.
- **Frame hash only over the visible frame.** The published-app UI check rejected valid targets twice with `Frame changed between proposal and dispatch.` because the transparent resize-border pixels of the window rectangle showed GroundPilot's own scrolling activity log (confirmed with pixel polling and saved frames). `VisualGrounding.FrameHashArea` (unit-tested) now selects the DWM visible frame minus an 8 px corner margin, and `PixelHash` copies only that region from a full-bitmap lock. This excludes the outer ~15 px ring of the window rectangle (transparent margin plus corner margin) from change detection. After the fix, the published app verified 4/4 runs (`Clicked 1/2/3` and the foreground-focus run), including 4 s and 6 s approval waits while the log grew.
- **Installed model list.** The model box is a combo box filled from the local Ollama `/api/tags` list; a single installed model is selected automatically. `OllamaPlanner.MissingModelMessage` (used by both planners) now lists the installed names when the requested name is absent. Verified in the published app: selecting **Ollama (local)** logged `Local Ollama models: qwen3-vl:4b-instruct.` and filled the box.
- **Checks and evidence.** Core suite is now 314 checks (was 296: 12 visual-click prefix/route checks, 3 model-message checks and 3 frame-hash area checks added). The live engine trial passed again after the edits (`.local/v08-visual-framehash.log`, verified, vision 16789 ms, total 19290 ms); that harness simulates frame revisions (`overlayVisible ? 2 : 1`), so the real pixel hash is covered by the published-app UI runs above, not by the harness. UI-path logs: `.local/start-final2.log`, `.local/ui-final2-1.log`, `.local/ui-final2-2.log`, `.local/ui-final2-3.log`.
- **Follow-up audit.** An independent audit of this follow-up (SPEC 8, DESIGN 5, CORRECTNESS 6, QUALITY 6) named the stale environment notes, the untested human foreground path and the inline hash geometry. The notes were corrected, `FrameHashArea` is now unit-tested, and the foreground path is checked in the automated UI run (panel focused when **Run** and **Approve** are clicked; 1/1 verified, `.local/ui-fg-test.log`).
- **Human retest passed (user-reported; reported 2026-12-27).** After the rebuild, the user repeated the visual-click test through the real GUI and reported that it passed (section 4a). No transcript, timings or display values were quoted; the automated UI checks above remain the only measured timings for the visual path.
