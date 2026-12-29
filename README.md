# GroundPilot 0.9.0-preview.1 — desktop awareness

GroundPilot is a local-first Windows desktop assistant built around the [project blueprint](GroundPilot%20Project%20Blueprint.md). Voice and text share the same supervised workflows and permission broker.

## Assistant and setup

Use the **Assistant** tab to describe an objective, see progress, pause or stop. **Setup** discovers installed local models and remembers preferences for the next launch. Capture and application access require fresh authorization. **Advanced** contains the desktop preview, provider and capture controls, and session diagnostics. See the [usability acceptance checklist](docs/usability-preview.md).

## Observe and collaborate across applications

1. In **Observation scope**, choose **Entire desktop**, **Selected monitor**, **Selected application** or **Selected window**, then select **Start capture**. The floating assistant shows the scope and the active application. Switch to the **Displays** preview to see the consented monitors. **Follow active application** updates the active-window preview and its local semantic and OCR context when you change applications.
2. Ask **What can you see on my desktop?**, **What application am I using?** or **Locate Notepad**. With entire-desktop observation, **Open Calculator** and **Open Notepad** present launch approvals. The Notepad launch creates a disposable document.
3. In the floating assistant, use **App permissions** to grant supervised interaction for individual windows. Read-only access is the default. Ask **Switch to Notepad**, or **Go back to the previous application**. Activation requires an active destination grant and separate approval.
4. After launching a disposable Notepad document through the assistant and authorizing it and one Calculator window, try **Calculate 12 plus 7 and copy the result into this disposable document**. The assistant reads the integer from Calculator and writes it into the disposable document through the existing verified task workflow. This uses semantic text retrieval and leaves the Windows clipboard untouched.
5. With local Ollama vision enabled and an authorized Layout D fixture, try `Click the blue Canvas Preview Button then verify "Canvas state: Clicked 1"`. Review the region and approve the click. If the expected text cannot be independently confirmed, the panel reports uncertainty.

Use **Stop** or the displayed emergency shortcut to revoke observation and interaction. **Observation scope** and **App permissions** are available from the floating assistant. Changing observation scope starts a new consent session.

See the [v0.9 acceptance report](docs/acceptance-v0.9.md) and the [release procedure](docs/releasing.md).

## Multimodal foundation from 0.8

- **Unified perception.** `UnifiedPerception` combines UI Automation controls, local OCR text, optional vision observations and recently verified actions into one timestamped state with source confidence. Semantic (UIA) facts win when available; OCR, vision and established facts stay labeled as such. The floating panel shows what GroundPilot understands and which requirements are outstanding.
- **Adaptive routing.** `AdaptiveRouter` selects the cheapest available route: deterministic fast-path, the local text model (with OCR text supplied as context when OCR is enabled), or user clarification when no safe supported operation exists. Route names, success counts and latency are logged per step. Single-target click requests can invoke the supervised visual-grounding path when semantic grounding is unavailable.
- **Local model reasoning.** With a local Ollama model selected (for example `qwen3-vl:4b-instruct`), free-form objectives are planned one validated action at a time. The engine re-observes after slow inference and after human approval, never completes an objective with unresolved requirements, and independently verifies every outcome. Unavailable models fail cleanly without dispatch. Leaving the model field warms the model; keep-alive defaults to 5 minutes (`GROUNDPILOT_KEEP_ALIVE`).
- **Safe visual grounding.** In an authorized write session, a single-target click objective (including the explicit `visually click <description>` form) asks the local vision model to locate a visible control that is missing from UI Automation. The proposed region is drawn on a non-activating overlay and needs explicit approval within 30 seconds. Dispatch re-checks a fresh frame, the frame session and revision, window identity, executable identity, session expiry and action budget, geometry, hit testing and human input; the result is verified independently in UI Automation. Low-confidence, ambiguous, restricted, restricted-overlapping or stale targets are rejected.
- **Fixture Layout D** (`--layout D`) adds a custom-drawn canvas button and painted text that UI Automation cannot see, for OCR and visual-grounding trials.
- **Live trials.** `desktop-tests` adds `--dynamic` trials for Layout D OCR, supervised visual grounding and local model reasoning, plus a `--soak <minutes>` sustained trial that measures capture FPS, UIA, OCR, task dispatch/verification latency, memory, CPU and cancellation latency.

## Try general-purpose dynamic interaction

1. Launch the disposable multi-layout fixture (`apps\test-fixture\bin\Release\net8.0-windows\GroundPilot.TestFixture.exe --layout A`, or `--layout B` / `--layout C`).
2. In GroundPilot, select the fixture window and click **Authorize selected…** to inspect its verified executable identity and grant a bounded `Supervised` session (read-only by default; check **Allow bounded control interaction** to permit safe UIA controls and separately approved single visual clicks).
3. Try multi-step or single-step natural objectives such as:
   - Layout A: `set Profile Name to "Alice" then check Auto Sync then set slider Volume Level to 65 then click Apply Settings`
   - Layout B: `select Beta then set Item Note to "Ready" then check Pin Item then click Confirm Selection`
   - Layout C: `expand Options` or `set slider Brightness to 80 then check Night Mode then click Update Preview`
4. Restricted controls such as `Delete All Data` are automatically blocked by `PermissionBroker.CheckSemantic`.

## Try adaptive edits

Open **New Notepad**, grant editing on the disposable note and try these instructions one at a time. Keep the editor focused before dispatch. Check each proposed change and its expected result.

- `Write "teh blue kite" then replace "teh" with "the" then replace "blue" with "green"`
- `replace "kite" with "balloon"`
- With local Ollama selected, type `adapt change green to yellow` to propose substitutions using current text. Return to the disposable tab for observation. Check the exact text in the proposal before approving. Requests stop on missing or ambiguous spans. Use short single-line notes of at most 100 characters.
- In a fresh selected window use `capabilities` to summarize controls and conditional permissions. This cannot grant access.

The new task reader reuses an isolated process for reads. Execution still uses separate workers. Speech defaults to the CLI because the experimental worker was slower here. Set `$env:GROUNDPILOT_RESIDENT='1'` before starting GroundPilot to try it with the included English models. Use **Voice… → Test selected voice** to check playback without enabling input. See [measured results and pending acceptance](docs/acceptance-v0.6.md).

## Try voice

Use the voice-enabled portable folder or build it with `.\scripts\publish.ps1 -WithVoice`. First setup downloads and checks the local CPU engine and two English models. Keep the entire folder together. Allow about 1 GB free for setup and extraction. Normal launches do not download models. The lightweight CI artifact needs `.\scripts\install-voice.ps1 -Destination <extracted-folder>` from this checkout. Use the download option only when you want to install local speech models.

1. Open **Calculator** in GroundPilot. Activate the new calculator and review **Grant and capture**. This grants no microphone access.
2. On the floating panel hold **Hold to talk** with the mouse or focused Space. Wait for **Mic ON**, say “Calculate twelve plus seven” and release. Windows must allow desktop microphone access. A pause can end the turn before release.
3. Check **Final**, the objective and proposed actions. Edit the quick instruction and use **Run**, or speak a replacement. Only click **Approve** if the new plan is right. A spoken yes cannot approve it.
4. Try “What can you see?”, “Read the screen” with OCR enabled, “Write hello in Notepad” with editing granted in **New Notepad**, or “Find Sample.txt” in **Test folder**. For visual guidance use Guide and “Show me where the Toggle status is” in the test window.
5. **Voice…** mutes input and lets you choose Windows default or another device, recognition language, Microsoft desktop voice, rate, volume and silent mode. For continuous listening explicitly check the box and apply. Settings last for this session. For a disconnected device reconnect and select it again.

**Quiet** suppresses replies. **Mute mic** cancels input, transcription and speech. **Clear voice** also clears the instruction and activity. Say “Pause”, “Cancel that”, “Start over” or “Resume” between replies. Resume replans with fresh checks. During replies recognition is gated. Use Hold to talk to cut off playback and switch to one turn, then wait for listening. Use the panel Stop or registered hotkey in an emergency. Speech recognition can miss a stop.

English commands only. For another recognition language supply a trusted compatible multilingual whisper.cpp model via an absolute `GROUNDPILOT_MODEL` path. Set `GROUNDPILOT_VOICE` to the absolute voice directory for a development build. The [voice report](docs/acceptance-v0.5.md) distinguishes synthetic tests from microphone acceptance.

## Try it

Requires Windows 11 and the .NET 8 Desktop Runtime (the SDK is needed to build). No account, model download or API key is required for the built-in planner.

```powershell
dotnet build apps/desktop-windows/GroundPilot.csproj -c Release
.\apps\desktop-windows\bin\Release\net8.0-windows\GroundPilot.exe
```

1. Select **Open test window**, or refresh and select an existing window.
2. Choose Observe, Guide or Copilot, start capture and switch to the selected window. Wait for an accessibility observation.
3. Use **Run** on the movable floating panel or **Propose next step** in the main window. Try `inspect` in Observe or `highlight Toggle status` in Guide.
4. In Copilot review each action on the panel. Approve and leave the keyboard and mouse still. GroundPilot attempts to return focus only from its own controls and validates the target again.
5. Check the outcome before continuing. A changed interface alone does not verify completion.

**Ctrl+Shift+F8** stops the session. If already registered, GroundPilot tries **Ctrl+Shift+F9**. Check the panel title for the active binding. Copilot is unavailable if both fail. Pause clears capture and pending work. Use Start capture to resume a new session.

### Real Windows applications

Use **New Notepad**, **Test folder** or **Calculator**. These open real applications and create any required disposable files before the permission dialog. Bring the new target to the foreground within 24 seconds if Windows does not do so. Check the executable, target, working folder, allowed operations, duration and action limit. Select editing, export or single-task approval only if wanted. Choose **Grant and capture**. Use **Permissions** to review and narrow access. **Revoke / reset** or Stop clears the grant.

| Application | Example objective | Scope |
|---|---|---|
| Windows Notepad | Write a short test message, correct the spelling, undo, navigate menus and save | Enable editing and export. The correction is a built-in example. Save makes a new Result.txt copy in the displayed folder and always requires its own approval. |
| Windows Notepad | Write "Hello desktop" | Replaces an empty disposable editor only. Use a new session for another document. |
| File Explorer | Find Sample.txt, sort by size and show list view | Only the generated Examples folder. Details and name sorting are also supported. |
| Windows Calculator | What is 12 plus 7? | A new Standard window. Two nonnegative integers up to four digits each with addition, subtraction or multiplication. |

In **Supervised** mode enter the goal in the panel. Read the concrete plan before approval. Pause or edit the instruction to cancel outstanding work. **Replan** starts with a new approval and fresh observations. It may require a new empty document after an interruption. Capture stays on during a task pause and stops on revocation or expiry. The session lasts ten minutes. The default budget is 16 actions and 60 seconds.

These are constrained recipes. Unrecognized wording can be translated by an explicitly selected local Ollama model. Check the interpreted instruction and proposed steps carefully. Vision remains advisory. Notepad may open a new tab in an existing window. Use a clean desktop and close private tabs before enabling capture.

### Built-in Copilot instructions

| Try in the test workspace | What to watch |
|---|---|
| `type Hello then click Practice check` | Exact edit value and checkbox state, each separately approved |
| `click Toggle status` or `slider 45 Level` | New label or slider value |
| `press ctrl+a`, `press shift+right`, `press delete`, `press backspace` | Focus Demo text first. Selection may require inspection. |
| `press tab`, `press shift+tab`, `press alt+p` | Move focus or open the Practice menu |
| `move Practice pad`, `tap Practice pad`, `double Practice pad`, `right Practice pad` | Pointer location or workspace feedback |
| `scroll down Practice pad`, `scroll right Practice pad`, `drag Practice pad` | Counters or completed drop |

Copilot execution stays inside the bundled workspace. Only Supervised mode can use the real application profiles. Keep the panel clear of the target. The built-in planner permits up to three separately approved text or Practice check steps joined by ` then `. There are no automatic retries.

### Visual perception

The selected foreground window is captured through Windows Graphics Capture. **Max FPS** caps sampling at 5–30 FPS. Capture slows on unchanged content, and Windows can stop producing frames for a static window. The preview shows the measured frame rate and processing times.

Install [Tesseract](https://tesseract-ocr.github.io/tessdoc/Installation.html) with English language data to use **Local OCR**. GroundPilot looks in `%ProgramFiles%\Tesseract-OCR` by default. Set `GROUNDPILOT_TESSERACT` to the full path of a trusted executable if installed elsewhere. Enable **Local OCR**, capture the target, and enter **read screen** to see the latest recognized words in the log. Green boxes mark OCR regions in the preview. Try this on the demo's painted test code.

### Optional local AI

Start Ollama with `$env:OLLAMA_NO_CLOUD="1"` and bind it to `127.0.0.1:11434`. Select **Ollama (local)** and enter the exact installed model name. The text planner sends instructions and structured UI metadata to that server. For a vision-capable model such as `qwen3-vl:4b-instruct`, enable **Send selected frame to local Ollama for description**, capture a fresh frame, and ask what is visible. The result is a read-only report. A valid region from the model can appear in gold in the preview in Guide or Copilot mode. OCR can be enabled independently.

In v0.8 the selected model drives free-form planning in a `Supervised` dynamic session and visual grounding (`visually click …`). GroundPilot checks that the server reports cloud disabled and that the exact model is installed locally before each request. Small models are handled tolerantly: snake_case JSON, numeric values in text fields and bare expected-result strings are normalised, while action, target and permission validation stay strict.

### Portable build

```powershell
.\scripts\publish.ps1
```

Run `dist\GroundPilot-0.8.0-preview.1\GroundPilot.exe`. This is a framework-dependent Windows x64 portable folder; install the .NET 8 Desktop Runtime on the destination computer. Copy the whole folder rather than the EXE alone. The script checks every required file and writes a verified `SHA256SUMS.txt`. Add `-WithVoice` to bundle the offline speech pack.

## What the foundation preview implements

- Continuous selected-window capture, bounded frame buffering, change detection, optional OCR, and combined visual and accessibility observations.
- Built-in restricted text planner, loopback Ollama dynamic planning (one validated action per step), optional read-only local vision, unified perception and adaptive routing with clarification fallback.
- Observe, Guide and Copilot; one structured proposal at a time, visible approval, re-observation and independent permission checks in the broker and in an isolated worker.
- Supervised visual grounding for custom-drawn controls: overlay, fresh-frame check, approval, hit-tested click and independent UIA verification.
- Semantic activation/text replacement and hit-tested mouse fallback, guidance outline, in-memory activity, isolated UI Automation workers and temporary input hooks.
- A disposable multi-layout test fixture (Layouts A–D) and dependency-free automated core checks (314 checks).

See the [v0.8 acceptance report](docs/acceptance-v0.8.md), [v0.7 acceptance report](docs/acceptance-v0.7.md) and [test procedure](docs/TESTING.md) for measured results and remaining release gates.

## Development

```powershell
dotnet run --project tests/GroundPilot.Tests.csproj -c Release
```

See [architecture](ARCHITECTURE.md), [roadmap](ROADMAP.md), [security](SECURITY.md), [privacy](PRIVACY.md) and [contributing](CONTRIBUTING.md).
