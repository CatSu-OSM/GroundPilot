# Architecture

The foundation uses C#/.NET 8. WinForms was chosen for the first compact host because the installed Windows Desktop SDK supports it without external packages; evaluate WPF/Avalonia as the overlay and accessibility requirements expand. OS APIs remain in the Windows host.

```mermaid
flowchart LR
  U[User] --> P[Planner]
  C[Selected foreground window] --> O[Frame, change detector and optional OCR]
  O --> V0[Perception observation]
  A[UI Automation] --> V0
  V0 --> P
  V0 --> R[Optional local vision report and preview region]
  P --> B[Permission broker]
  U --> B
  B --> E[Native execution]
  E --> V[Re-observe and verify]
  V --> U
  S[Stop and human input checks] --> E
```

- `core/Protocol.cs`: typed observation, pattern-enriched `Target`, proposal, result, planner contract and fail-closed permission checks (no OS references).
- `core/Profiles.cs`: generic `AppProfile`, `AuthorizedSession`, and `ProfileRegistry` with identity verification and restricted-label guards.
- `core/SemanticActions.cs`: universal `SemanticOp`s, `SemanticCapabilities`, and `PermissionBroker.CheckSemantic`.
- `core/DynamicPlanner.cs`: deterministic fast-path + optional `OllamaDynamicPlanner`, compact `DynamicPlanRequest`, and `DynamicVerification` (10 semantic outcome types).
- `apps/desktop-windows/SemanticAdapter.cs`: isolated UIA worker execution for `Focus`, `Invoke`, `Expand`, `Collapse`, `SelectItem`, `SetValue`, `SetSlider`, `Toggle`, and `NavigateMenu`.
- `apps/desktop-windows/DynamicTaskEngine.cs`: 10-step bounded execution loop with separate planning, inference, approval, dispatch, and verification timings.
- `apps/test-fixture/`: disposable multi-layout WinForms fixture (`--layout A|B|C`) for general-purpose UIA testing.
- `core/OllamaPlanner.cs`: loopback text planning, model capability checks, and read-only visual descriptions with validated preview regions.
- `apps/desktop-windows/Desktop.cs`: window identity, privilege and display-affinity checks, UIA traversal, semantic dispatch and hit testing.
- `apps/desktop-windows/WindowCapture.cs`: capture provider interface and selected-window Windows Graphics Capture. The worker uses one native session while the target is foreground, a two-slot frame pool, pool recreation on resize, and D3D11 readback.
- `apps/desktop-windows/VisualPipeline.cs`: one replaceable pending frame and a reduced tile signature for changed-region detection and adaptive sampling.
- `core/Perception.cs`: frame and session IDs, geometry, DPI, timestamped OCR and vision observations, and rectangle transforms. Window-relative frame coordinates are physical pixels. Screen coordinates use measured native bounds when the dimensions match and can have negative origins.
- `apps/desktop-windows/LocalOcr.cs`: modular local OCR. Tesseract receives a resized in-memory PNG through stdin and returns word boxes and confidence through TSV on stdout.
- `apps/desktop-windows/PilotForm.cs`: consent, selection, operating mode, pending action approval and in-memory history.
- `apps/desktop-windows/Highlight.cs`: nonactivating click-through overlay.
- `tests/`: dependency-free regression checks.

## Desktop observation in 0.9

The Windows host polls native display geometry and runs one Windows Graphics Capture worker per consented monitor. Monitor frames render in a separate preview using the physical virtual-desktop origins. GPU staging textures are reused while dimensions match. The active-window perception pipeline has a separate lifecycle and starts a new frame session when the foreground window identity changes. Inventory scans run off the UI thread and collect native window state and executable identity independently of OCR and model inference.

The floating assistant owns a memory-only consent session and a set of separately granted window permissions. The host matches each dispatch to an unexpired grant by window, process, process start and executable identity. Activation and supported launch commands come from a typed desktop objective parser. The Calculator and disposable Notepad workflow verifies each application using its existing worker recipe and uses semantic text transfer. Display frames stay in the local preview. Only selected-window perception can enter local inference.

## Supervised execution

Version 1 proposals carry an action kind, observed runtime ID, optional argument and optional newly visible label for clicks. Unknown fields and versions fail closed. The built-in planner uses the selected session's cached observation. The UI screens proposals through PermissionBroker before presenting an approval. ActionPolicy classifies read-only, navigation, edit and restricted operations. The desktop process never accepts model coordinates.

ActionEngine uses a fresh AutomationWorker process for each request. JSON travels over redirected anonymous pipes. A linked deadline (3 s) terminates a stalled worker and rejects late replies. Each call checks worker exit, identity and foreground state. A subsequent observation launches a clean worker. No timed-out action is replayed. The worker checks scope, approval, identity, target equality, enabled state, freshness (30 s original, 3 s current), window bounds, DPI, input stamp and hit target. It prefers Value, RangeValue, Toggle and Invoke patterns. For physical requests the host repeats the broker decision before PhysicalInput dispatches tagged SendInput batches in virtual-desktop coordinates. Drag validates each point and releases the button on exit.

The panel shares the main form's state machine. Idle advances to Observing on consent. Planning uses local control lookup unless another provider was explicitly selected. AwaitingApproval expires after 25 s. Executing and Verifying use temporary input monitoring. Completion requires action-specific evidence to advance a sequence. Uncertain results halt it. Pause and Stop discard pending approvals and observations. The built-in sequence has a 60 s budget and zero retries. Visibility changes, focus movement, edit values, checkbox state, slider values, cursor position and demo feedback provide evidence. A generic change never authorizes another step.

The UI keeps a single current preview, runs UI Automation and OCR off the UI thread, and annotates OCR only if its visual revision still matches. A foreground change pauses capture, and stop cancels the session, clears the preview, and discards late results. UI Automation supplies progress and text cues. Win32 menu state and same-process ownership distinguish open Windows menus and foreground dialogs. Separate top-level windows have their own capture scope.

## Application tasks in 0.4

The Windows profile launcher creates disposable inputs under a unique temporary path. The user grants a ten-minute session and optionally allows task-wide approval. The runtime binds the exact HWND, executable, process start time and packaged app owner. Real applications cannot use the practice gesture path.

GoalPlanner expands a supported objective into a typed versioned plan. Each plan carries an identifier, objective, scope, steps with preconditions, risks and postconditions, final outcome, two read retries and a deadline. TaskRun owns cancellation and ordered results. Optional local text translation supplies a candidate objective on a parser miss. The translated recipe is presented before dispatch. OCR and vision never authorize a task step.

TaskEngine requests approval, restores focus, arms the input guard and reads the target. It can omit satisfied steps. PermissionBroker regenerates the canonical recipe and checks each ticket, session, time, scope and geometry. The worker rechecks native process identity, fresh observations and control preconditions. AppAdapter uses UI Automation for Calculator buttons and Notepad values, ranges and menus. A narrow host keyboard catalog supports selection, a reversible test edit and menu navigation. Explorer uses the Shell view belonging to the authorized HWND. A separate export step reads editor text and creates an exclusive new file, then reopens it for comparison.

Every dispatched operation requires fresh evidence before the next. Only observations may be retried. Editing the goal cancels the current request. Replan requires new approval. A task pause retains the visible session for replanning. Stop revokes access.

## Voice coordination in 0.5

VoiceBar owns one VoiceSession per panel. WindowsMicrophone requests WinMM conversion to 16 kHz mono signed PCM16 and cycles eight 20 ms buffers on a worker. A two-second stall or incomplete buffer fails closed. SpeechSegments tracks RMS against an adaptive noise floor with 240 ms of pre-roll, four onset frames, eight minimum voiced frames, 29 quiet frames and a 600-frame limit including pre-roll. Overlong segments are discarded.

VoiceSession snapshots active audio roughly every 1.1 seconds. A semaphore serializes inference. A final preempts a partial and a new utterance invalidates an older decode. WhisperRecognition pipes WAV bytes to one local process per snapshot, draining output concurrently with a 15 s deadline. There is no permanent inference service. Generation, utterance, revision and UI turn checks reject stale callbacks. During SAPI playback and 300 ms afterward, capture frames are ignored and segment state reset. WindowsSpeech delegates both synthesis and asynchronous rendering to SAPI. New replies cancel older ones.

Speech onset requests cancellation. Partial text only previews the relevant application scope. Final VoiceCommands are parsed separately from model output. PilotForm refreshes target accessibility before planning and routes commands through the existing PlanAsync and TaskEngine with local rules. Manual approvals stay on the panel. OCR uses the latest available observation and may lag. Stop also tears down voice. Mute alone leaves desktop consent intact.

## Adaptive preview

A task-scoped reader accepts sequential observation requests for one plan on private redirected pipes. It checks sequence, window and process on return. The host imposes a three-second deadline and terminates the child on failure or disposal. The reader accepts no approved command. Every dispatch still goes through the disposable worker and broker. A new reader can be opened inside the existing bounded read retry budget.

Adaptive.Compose simulates ordered exact replacements against the source, compiling each to selection and full-value write with explicit before and expected text. The broker rebuilds this sequence and the adapter checks the live disposable document, focus, menu and selection. For typed adapt requests Ollama proposes structured substitutions, constrained by independent parsing and fresh reread. Its reason is required but untrusted. The user reviews the resulting edits. No model-supplied action or permission enters the worker. Changed content requires explicit replanning.

Voice generations, UI turn counters, planning cancellation, session tokens and frame revisions invalidate obsolete work. Partial input advances the next accessibility poll. Capabilities summarizes non-password controls and grant operations. Exact unique recent label matches can route guidance locally. OCR text requests bypass visual inference. Visual descriptions are discarded on revision changes. No visual coordinate grants execution.

## Multimodal adaptive intelligence in 0.8

`core/Multimodal.cs` merges semantic (UIA), OCR, vision-model and verified-action facts into one `UnifiedState`. Each `PerceivedFact` records its source, confidence and timestamp. `UnifiedPerception.Build` prefers semantic facts for controls, keeps OCR and vision as labeled fallbacks, adds recently verified actions from the engine callback, and `Describe` renders a short summary for the panel and spoken reports. `SemanticCovers` and `OcrCovers` tell the router whether semantic or OCR evidence already addresses the clause, so unchanged visual frames are not sent to the vision model again (vision reports stay cached per frame revision and OCR revision).

`core/Routing.cs` defines `RouteKind` (Deterministic, TextModel, OcrAssisted, VisionModel, Clarification), `AdaptiveRouter.Select` and `RouteMetrics`. The dynamic engine records success and planning latency for each route and prints the summary; the panel shows the route used per step. `VisionModel` is currently not selected by the engine (visual tasks use the dedicated grounding engine), and OCR text is supplied to the text-model plan when available.

`core/DynamicPlanner.cs` (v0.8) keeps unresolved requirements in `ObjectiveTracker`, requires final fresh-observation evidence for every requirement and every change-based verified outcome, and normalises small-model JSON (snake_case, bare expected-result strings, numbers in text fields) without relaxing validation. `OllamaDynamicPlanner` re-checks local-only status and model availability, supports warm-up (`WarmupAsync`) and keep-alive, and gives the model explicit expected-result rules for each action type. In `DynamicTaskEngine`, the observation the model planned against is kept as `planObs`; the engine re-observes after model inference and again after approval, so slow inference or long human approvals never dispatch against an expired snapshot.

`core/VisualGrounding.cs` binds a model proposal to the frame session, content revision and proposal time (`ProposedAt`, 30 s lifetime). `Validate` rejects low confidence, expired proposals, changed sessions/revisions, renamed or resized windows, restricted descriptions and regions overlapping restricted semantic controls; `ValidateSession` checks window binding, write permission, action budget and expiry; `ToScreen` maps the window-relative region through measured bounds and DPI and clamps to the window; `VerifyOutcome` requires an independently observed UIA change after the click while ignoring focus-only changes. `apps/desktop-windows/VisualGroundingEngine.cs` runs the flow under a session-budget deadline: session and executable identity checks, fresh frame, local vision proposal, overlay, explicit approval, focus restore, fresh re-observation and revalidation (including session and identity checks), armed `InputGuard`, hit-tested click through `PhysicalInput.ClickPointAsync`, then fresh observation and verification. The input stamp is recorded after the guard hook is installed; the guard token covers real human input during pointer movement, while injected moves are ignored by the marker. The app path supplies a fresh screen capture per frame request with a content-hash revision; a verified click uses one action of the session budget.

`apps/test-fixture` Layout D paints a canvas button and text that UI Automation does not expose. It also supports an opt-in `--animate` tick used by the sustained soak harness (`desktop-tests/SoakTrial.cs`, `--soak <minutes>`) to keep Windows Graphics Capture producing frames while it measures capture FPS, readback, UIA and OCR latency, repeated verified dynamic tasks, model warm-up latency, cancellation latency, CPU and memory.
