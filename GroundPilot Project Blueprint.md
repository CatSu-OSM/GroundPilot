# GroundPilot
## Open-source real-time AI desktop assistant
**Project blueprint and development handoff — Version 0.1**

GroundPilot is an original, open-source, Windows-first AI desktop assistant that observes, understands, annotates, and operates the user's computer through natural-language instructions. It combines continuous screen awareness, native accessibility APIs, visual understanding, keyboard and mouse control, voice interaction, and intelligent task execution.

Its ambition is to make the computer itself an interactive AI interface, without requiring a proprietary AI service. The initial release should prioritize reliable supervised operation; advanced speed, voice, workflow automation, and cross-platform support follow as the foundations mature.

## 1. Project principles

- **Real-time:** Minimize the delay between observations, instructions, decisions, and actions.
- **Interactive:** Let users interrupt, correct, redirect, or take over at any time.
- **Model-independent:** Support compatible local models, self-hosted servers, and cloud APIs.
- **Local-first:** Make the core application usable without a mandatory proprietary service.
- **Application-independent:** Interact with software that has no dedicated AI integration.
- **Modular:** Make perception, intelligence, execution, voice, and plugins replaceable.
- **User-controlled:** Give users authority over their desktop, data, permissions, and spending.
- **Accessible:** Support users who prefer or need hands-free, visual, or guided interaction.

## 2. Complete feature specification

### 2.1 Visual perception

Screen capture:
- Continuous desktop, selected-window, region, per-monitor, and multiple-monitor capture.
- Adjustable resolution and adaptive frame rates; support high-DPI scaling and different monitor coordinates.
- Screen-change detection, cursor tracking, active-window detection, window movement and resize detection.
- Detect protected or unavailable content where possible and respect capture restrictions.

Screen understanding:
- OCR and text recognition; detect buttons, text fields, menus, checkboxes, toggles, icons, dialogs, disabled controls, progress bars, and application state.
- Recognize window titles, application errors, documents, diagrams, charts, photographs, and other visual content.
- Combine native semantic accessibility data with visual recognition; retain element identifiers and bounding boxes.
- Track changes over time: downloads completing, loading screens, installation progress, programs becoming unresponsive, errors appearing after changes, and the user manually modifying an application.

### 2.2 Desktop interaction

| Input method | Supported actions |
|---|---|
| Mouse | Move, click, double-click, right-click, drag |
| Scrolling | Vertical, horizontal, precision scrolling |
| Keyboard | Type, press, hold, release, shortcuts |
| Clipboard | Authorized read, write and paste |
| Window management | Focus, minimize, maximize, restore |
| Accessibility | Invoke buttons, set values, select items |

Choose the most reliable authorized method: application adapter, semantic accessibility control, visual element, keyboard shortcut, or physical coordinate. Prefer semantic interaction over approximate coordinates. Validate targets immediately before action.

Human input has priority. When the user moves the mouse or starts typing, suspend pending agent actions, refresh the observed desktop state, and resume only according to the configured mode. Keep an independent emergency stop accessible.

### 2.3 Real-time voice

- Streaming speech recognition, push-to-talk, opt-in continuous listening, optional local wake word, voice activity detection, partial transcription, language detection, custom vocabulary, correction, noise handling, and microphone selection.
- Streaming text-to-speech, voice selection, adjustable speed, local synthesis, interruptible output, silent mode, concise progress announcements, and adjustable verbosity.
- Eventually support incremental execution while a sentence is still being spoken. Start only unambiguous, low-risk actions early; wait for complete instructions and confirmation before sensitive actions.
- Allow seamless switching between speech and text without abandoning the session.

Example: “Open File Explorer, go to Downloads, sort everything by file type, and show me the largest files.” The assistant may open Explorer before the remainder of the sentence finishes.

### 2.4 Desktop overlay

An original transparent overlay should operate independently of the main chat window:
- Circles, rectangles, arrows, pointers, highlighted regions, numbered steps, on-screen notes, simple drawings, cursor trails, and temporary guidance.
- Colors, opacity, position and persistence configurable by the user.
- Application-relative annotations that follow moving or resized windows.
- Clear all annotations instantly; avoid obscuring essential controls.
- Floating status panel with microphone and screen-capture state, operating mode, model, pause and stop controls, expandable conversation, history, confirmation dialogs, and usage/cost estimates.

## 3. Operating modes

| Mode | Authority |
|---|---|
| Observe | Understand the screen and answer questions without changing anything. |
| Guide | Indicate controls and teach the user how to act. |
| Copilot | Perform individual requested actions under supervision. |
| Autonomous | Complete multistep tasks within an explicitly authorized scope. |
| Workflow | Replay approved, editable automation procedures. |

Future specialized modes: troubleshooting, software tutorials, accessibility, programming, creative editing, research, presentations, game assistance, remote desktop and data entry. Modes primarily change behavior and permissions; they need not require separate models.

## 4. Intelligence architecture

A hybrid agent is preferable to repeatedly sending entire screenshots to an expensive vision model. Combine native operating-system accessibility APIs, OCR, traditional computer vision, small classifiers, larger multimodal models, deterministic automation, and application adapters.

```mermaid
flowchart TD
    U[User: voice or text] --> I[Intent and planning]
    O[Screen, UI tree, events and audio] --> P[Perception]
    P --> I
    I --> R[Action routing]
    R --> B[Independent permission broker]
    B --> E[Native execution]
    E --> V[Observe and verify]
    V --> P
    V --> C[Complete, replan or pause]
    H[Human takeover and emergency stop] --> E
    H --> B
```

| Layer | Responsibility |
|---|---|
| Reflex engine | Immediate deterministic reactions and interruption |
| Perception engine | Build an understanding of current UI state |
| Intent engine | Interpret user instructions and changes |
| Planner | Divide objectives into bounded steps |
| Router | Choose the best available action method or model |
| Execution | Perform validated computer actions |
| Verification | Determine whether each action produced the expected outcome |
| Safety | Independently authorize, confirm or reject proposed actions |
| Memory | Retain approved preferences and workflows |

Use the fast path for known controls, scrolling, focus, shortcuts, typing and predictable waits; use a reasoning model for unfamiliar software, complex errors, unexpected dialogs, strategic planning and cross-application tasks. Maintain persistent current-state context rather than starting from zero after every action.

## 5. Model independence

Support four deployment modes:
- **Local:** Inference on the user's computer.
- **Cloud:** Configured external AI APIs.
- **Self-hosted:** Inference server on another authorized computer.
- **Hybrid:** Route tasks across local and remote models by complexity, privacy, capability, cost and speed.

Potential providers: llama.cpp, Ollama, LM Studio, OpenAI API, Anthropic API, Google Gemini API and custom compatible HTTP/WebSocket inference adapters. Select adapters by actual capabilities: image input, streaming, structured tools, context and authentication. Not all models provide all capabilities.

Allow separate model configuration for screen understanding, reasoning, planning, speech recognition, voice synthesis, OCR and intent classification. Local models must be optional downloads; model weights, voices, datasets and dependencies have separate licensing requirements.

## 6. Recommended technology stack

| Component | Initial technology |
|---|---|
| Native desktop host | C# and .NET |
| Interface | WPF or Avalonia, evaluate during prototype |
| Screen capture | Windows.Graphics.Capture |
| High-performance capture | DXGI Desktop Duplication |
| Semantic controls | Microsoft UI Automation |
| Mouse/keyboard | Win32 SendInput |
| AI experimentation | Python, with C++ inference components where useful |
| IPC | Named pipes or gRPC |
| Speech recognition | whisper.cpp |
| Local model runtime | llama.cpp |
| UI visual parsing | OmniParser or comparable models |
| OCR | Windows OCR or Tesseract |
| Local data | SQLite |
| Settings | JSON or TOML |
| Secrets | Windows Credential Manager |
| Tests | xUnit and pytest |
| Distribution | Windows installer and portable builds |
| Source control | GitHub |

Windows 11 is the initial target. The native host handles global inputs, capture, overlays, accessibility, process lifecycle and cancellation. Inference workers should remain separate. Prefer software with compatible licenses and validate all tooling on actual hardware.

## 7. Real-time performance

Initial engineering targets, not benchmark results:

| Stage | Target |
|---|---|
| Adaptive screen capture | 5–30 FPS |
| Screen-change detection | 10–30 Hz |
| Cursor response to simple action | Under 50 ms |
| Emergency stop | Under 100 ms |
| Simple deterministic action | Under 100 ms |
| Partial speech transcription | 200–800 ms |
| Complex AI decision | 1–10 seconds |
| Idle visual processing | Minimal |

Optimization strategy:
- GPU resizing, changed-region processing, screen hashes, duplicate-frame elimination, cached OCR and accessibility identities.
- Persistent sessions, compressed context, streaming inference, concurrent speech recognition and latest-frame prioritization.
- Adaptive fidelity, batched low-risk actions, event-driven replanning and verification.
- Do not queue long stale action sequences. Revalidate each meaningful step.
- Measure capture, perception, inference, validation and execution independently. Stages may overlap.

Illustrative sequential reaction: capture 50 ms + perception 120 ms + inference 500 ms + execution 35 ms = 705 ms. This is a planning example, not a measured result.

## 8. Task execution

Task lifecycle: receive → interpret → define authorized scope → observe → plan → validate → execute → verify → repeat, complete, or pause.

Use a rigid, versioned action schema and structured result objects. The model proposes actions; only the execution engine can perform them. It must independently validate target visibility, active window, expected state, scope, risk and expiry.

```json
{
  "action_id": "act_00042",
  "type": "click_element",
  "target": {
    "application": "Settings",
    "element_id": "appearance_toggle",
    "label": "Dark mode"
  },
  "preconditions": {
    "window_is_active": true,
    "element_is_visible": true,
    "element_is_enabled": true
  },
  "expected_result": {"appearance": "dark"},
  "timeout_ms": 3000
}
```

Core actions:
- observe_screen, observe_window, inspect_ui_tree, find_element
- click_element, click_coordinates, move_mouse, scroll, drag
- type_text, press_key, press_shortcut, focus_window, launch_application
- wait_for_element, wait_for_screen_change, verify_state
- draw_annotation, clear_annotation, request_confirmation, pause_task, complete_task

Future actions: read_document, query_application, invoke_application_command, run_approved_workflow, schedule_approved_workflow, transfer_file, create_document, edit_document, inspect_task_history.

Return structured success/failure, observations, elapsed time, and errors. Stop or replan when targets change unexpectedly, verification fails, retries are exhausted, or the user intervenes.

## 9. Application intelligence

| Application | Potential adapter |
|---|---|
| File Explorer | UI Automation and authorized file operations |
| Chrome, Edge, Firefox | Accessibility tree and authorized browser integration |
| Microsoft Office | Accessibility and application APIs |
| LibreOffice | UNO |
| VS Code | Extension API |
| Blender | Python API |
| GIMP | Application scripting |
| PowerShell | Restricted, explicitly authorized command execution |
| Windows Settings | Accessibility controls |
| Remote Desktop | Visual interaction |
| OBS Studio | Authorized WebSocket integration |

Adapters optimize interaction without being a prerequisite for using an application. Always retain a visual fallback where permitted. Remote desktops may not expose the remote accessibility tree.

## 10. Safety and permissions

Implement an independent permission broker; model-generated actions are not authorization. Use least privilege and stop at protected or elevated interfaces. Never bypass the operating system.

| Classification | Examples | Default behavior |
|---|---|---|
| Read-only | View allowed windows, visible text | Allow within scope |
| Low | Navigate menus, formatting | Allow when authorized |
| Moderate | Move files, change preferences | Scoped approval |
| High | Send messages, submit forms, overwrite files | Explicit confirmation |
| Critical | Purchases, permanent deletion, security changes | Strict confirmation or block |

User-configurable permissions: applications, monitors, directories, network access, screen/audio transmission, model provider, terminal access, software installation, message submission, deletion, maximum duration/actions/retries and API budget.

Mandatory controls:
- Independent global emergency stop, visible capture/session indicator, human input priority and cancellation.
- Release held keys/buttons on cancellation or crash. Cancel outstanding actions and reject late responses.
- Validate freshness and identity of targets; timeouts, retry limits and crash-safe termination.
- Treat text from webpages, files, images and applications as untrusted data, not instructions. Resist prompt injection.
- Redact sensitive information where feasible; no administrator access by default.
- Clear confirmation dialogs stating intended effects and affected resources. Revalidate after confirmation.
- Privacy-conscious local action audit logs. Never automatically submit high-impact actions.

Windows SendInput obeys integrity-level restrictions; the user must handle legitimate elevated interactions themselves. No protected-screen bypasses, unwanted remote control, or hidden monitoring.

## 11. Privacy architecture

Defaults and user options:
- Process screen observations and microphone audio locally whenever configured local models permit.
- Do not retain raw screenshots or microphone recordings by default.
- Limit capture to selected applications or monitors.
- Identify provider destinations and disclose information sent to remote inference.
- Mask recognized sensitive data where practical; do not claim perfect redaction.
- Allow explicit cloud-transmission approval; display active listening/capture indicators.
- Secure credentials, encrypted transport where appropriate, and configurable local retention.
- Inspect, export and delete conversations, temporary observations, action logs, preferences, workflows, application memory, model settings and permission decisions.

Completely offline mode should support local desktop tasks after compatible models are downloaded. Internet-dependent features remain unavailable. Do not promise third-party privacy policies the application cannot enforce.

## 12. Memory and personalization

User preference memory: preferred browser/editor, project directories, applications, voice, output formatting, shortcuts and default mode.

Application memory: reliable control identities, common menu locations, previously solved problems and user-approved shortcuts.

Workflow memory: convert successful task procedures into reusable, editable workflows when requested. Memory must be inspectable, exportable, correctable and deletable, not opaque persistent surveillance.

## 13. Workflow automation

Record explicitly requested operations, identify repeated steps, convert interactions to structured actions, replace coordinates with semantic controls, parameterize variable inputs, replay, dry-run, edit, import and export workflows.

```yaml
name: Organize Downloads
version: 1
permissions:
  directories:
    - "~/Downloads"
  network: false
  deletion: false
steps:
  - inspect_directory
  - classify_files
  - preview_proposed_changes
  - request_confirmation
  - move_approved_files
  - verify_destination
  - display_summary
```

Future triggers: time, app events, file arrival, folder change, manual hotkey, or user-defined conditions. Unattended tasks require narrower permissions, time limits, auditable execution and no implicit expansion of scope.

## 14. Plugin and extension system

Plugin types: model and speech providers, OCR, visual processing, capture backends, OS adapters, application integrations, action libraries, annotation tools, accessibility features and workflow triggers.

```json
{
  "id": "example.office",
  "name": "Office Integration",
  "version": "0.1.0",
  "api_version": "1",
  "permissions": ["app:office", "document:read", "document:edit"],
  "actions": ["inspect_document", "format_selection", "insert_table"]
}
```

Use a stable versioned SDK, declared permissions, process isolation where practical, compatibility checks, explicit installation and revocation. Plugins cannot bypass the central permission broker.

## 15. Accessibility

- Hands-free voice operation and simplified navigation.
- Read visible text aloud, visual highlighting, step-by-step confirmation and configurable pacing.
- Adjustable type, high contrast, keyboard-only controls and screen-reader compatibility.
- Visible listening state and easy stop controls.
- Aim to make ordinary computer tasks achievable without physically operating a mouse.

## 16. Cross-platform expansion

| Feature | Windows | Linux | macOS |
|---|---|---|---|
| Screen capture | Graphics Capture / DXGI | PipeWire or X11 | ScreenCaptureKit |
| Accessibility | UI Automation | AT-SPI | Accessibility APIs |
| Input | Win32 | Authorized desktop mechanisms | Quartz events |
| Overlay | Native transparent window | Desktop-specific | Native transparent window |
| AI inference | Local / remote | Local / remote | Local / remote |

Keep operating-system APIs behind platform abstractions. Windows is the first priority. Linux and macOS follow after the shared architecture stabilizes; permissions, Wayland restrictions, and differences among accessibility frameworks need dedicated engineering.

## 17. Repository structure

```text
groundpilot/
  apps/
    desktop-windows/
    desktop-linux/
    desktop-macos/
  core/
    orchestration/
    planning/
    session-management/
    action-schema/
    permissions/
    memory/
    verification/
  perception/
    screen-capture/
    change-detection/
    ocr/
    ui-recognition/
    visual-grounding/
  execution/
    mouse/
    keyboard/
    accessibility/
    window-management/
  voice/
    microphone/
    speech-recognition/
    activity-detection/
    speech-synthesis/
  providers/
    llama-cpp/
    ollama/
    openai/
    custom/
  overlay/
  plugins/
  workflows/
  benchmarks/
  tests/
  docs/
  scripts/
  README.md
  ROADMAP.md
  ARCHITECTURE.md
  CONTRIBUTING.md
  SECURITY.md
  PRIVACY.md
  LICENSE
  THIRD_PARTY_NOTICES.md
```

## 18. Development roadmap

| Phase | Planning estimate | Deliverable |
|---|---|---|
| 0. Foundation | 1–2 weeks | Repo, architecture decisions, native capture experiment, permission design, development environment |
| 1. Perception | 2–3 weeks | Capture, OCR, UI Automation, active window detection |
| 2. AI operator | 3–5 weeks | Provider integration, action schema, desktop action, verification, cancellation |
| 3. Collaboration | 2–4 weeks | Overlay, annotation, guidance, action history |
| 4. Voice-first | 3–5 weeks | Streaming speech, synthesis, interruptions, incremental commands |
| 5. Optimization | 4–8 weeks | Caching, event observation, fast paths, latency profiling, model routing |
| 6. Local-first | 4–8 weeks | Local vision, offline speech, memory, hardware tuning |
| 7. Extensibility | Ongoing | Workflows, plugin SDK, app integrations, scheduling, additional OS support |

Timing estimates are speculative and not commitments. Complete and test each phase before expanding scope. A polished real-time assistant may require significantly more effort.

## 19. Minimum viable product checklist

- [ ] Windows desktop application
- [ ] Continuous screen observation
- [ ] Active-window detection
- [ ] UI element inspection
- [ ] AI model selection
- [ ] Text instructions
- [ ] Mouse control
- [ ] Keyboard control
- [ ] Multistep execution
- [ ] Action-result verification
- [ ] On-screen annotations
- [ ] Emergency stop hotkey
- [ ] Human input priority
- [ ] Action confirmation dialog
- [ ] Session activity history
- [ ] Basic permission controls
- [ ] Portable or installable build

Initial demonstrations: open a program, locate a button, navigate Settings, find a file, type into Notepad, switch apps, format a document, investigate a visible error, guide the user through a menu, and complete a simple multistep task. Prioritize reliability of the perception–action–verification loop before adding voice.

## 20. Testing and benchmarking

Publish reproducible benchmarks, configurations, and results. Measure time to first action, average and percentile latency, recognition accuracy, target accuracy, task success, false clicks, unnecessary steps, recovery, user intervention, CPU/GPU/RAM, API cost and offline inference speed.

| Test | Acceptance criteria |
|---|---|
| Notepad | Enter and save specified text correctly |
| Explorer | Find a named file without unrelated changes |
| Settings | Change a specifically authorized preference |
| Browser | Navigate to specified page |
| Spreadsheet | Populate requested cells accurately |
| Annotation | Highlight intended visual element |
| Cancellation | No new actions after cancellation acknowledgment |
| Local-only privacy | No frames transmitted to cloud |
| Permissions | Reject unauthorized actions consistently |

Safety regressions: user interruption, stop during typing, app closure, stale targets, unauthorized proposals, prompt injection, sensitive fields, elevated dialog, network failure, model timeout, crash with held input, multiple DPI scales. Test task results, not just the fact that an input event occurred.

## 21. Hardware and deployment considerations

Initial test machine: Windows 11, Ryzen 7 5700, 32 GB RAM, AMD RX 6600 (8 GB VRAM).

Prioritize local capture, UI Automation, OCR, local speech recognition, small quantized models and optional cloud reasoning. Evaluate AMD-compatible inference backends and measure actual performance; do not assume frontier multimodal performance or Skydive-equivalent latency.

A Dell PowerEdge server may eventually host lightweight supporting services and workflow infrastructure, but is not the preferred target for high-speed visual inference without benchmarks.

## 22. Open-source licensing and governance

Recommend Apache License 2.0 for original source code, subject to review. Verify third-party libraries, model weights, voices and datasets separately. An open-source client does not make its connected models open-source.

Public GitHub repository, roadmap, issues, discussions, contributor guide, vulnerability reporting process, automated pull-request tests, dependency license inventory, reproducible releases when practical, and opt-in telemetry only. Basic functionality should not require an account with project developers.

## 23. Long-term differentiation

GroundPilot can distinguish itself with entirely local operation, independent model selection, inspectable actions, editable workflows, community plugins, provider budgets, private self-hosting, cross-platform support, accessibility-first design, custom operating modes and a transparent user-governed permission system.

The objective is an extensible desktop agent platform, not a visually identical reproduction of another product.

## 24. Initial Codex development prompt

Build the foundation of **GroundPilot**, an original, open-source, Windows-first AI desktop assistant capable of observing, understanding, annotating, and operating a user's computer through natural-language instructions.

### Primary objectives

- Local-first architecture, model independence, low-latency desktop interaction and real-time awareness.
- Safe supervised automation, modular extension, eventual streaming voice support, and no mandatory proprietary cloud service.

### Development priorities

Start with a small functioning Windows MVP. Use C# and .NET for the desktop host; evaluate WPF and Avalonia. Allow Python and C++ inference workers. Prefer official Windows.Graphics.Capture, UI Automation and Win32 input APIs, with native transparent overlays. Implement provider interfaces independent of individual cloud and local models.

### Required initial functionality

1. Desktop application with original interface.
2. Explicitly consented selected-window/monitor capture.
3. Current application detection and inspection.
4. Accessibility element retrieval.
5. Structured UI observations for the AI model.
6. Natural-language text commands.
7. Predefined validated action schema.
8. Authorized mouse and keyboard actions.
9. Verification of action results.
10. Understandable action history.
11. Floating visual-guidance overlay.
12. Pause, cancellation and independent emergency stop.
13. Read-only observation mode.
14. Human input priority.
15. Independent permission broker that models and plugins cannot bypass.

### Architecture and safeguards

Separate perception, planning, execution, verification, permissions, providers, sessions and interface. Prefer semantic accessibility over coordinates and fall back to OCR or vision. Use asynchronous cancellable processing and keep the interface responsive. Verify every meaningful result before continuing. Respect OS restrictions, least privilege, and explicit sensitive-action approval. Never persist raw screen recordings or microphone recordings by default.

### Documentation

Create README.md, ARCHITECTURE.md, ROADMAP.md, SECURITY.md, PRIVACY.md, CONTRIBUTING.md and LICENSE. Document architecture decisions, limitations, build and test instructions. Propose Apache 2.0 for original project code subject to dependency review.

### Future extensibility

Design interfaces for speech recognition and synthesis, voice interruptions, local vision/reasoning, adaptive capture, application adapters, workflow recording and playback, plugin development and additional operating systems. Do not present incomplete placeholders as working features.

### Implementation procedure

Inspect the development environment and available runtimes. Create the implementation plan and document key technical choices.

Implement the smallest complete vertical slice first: consented window capture, control inspection, text instruction, one validated action, observed verification, and outcome display. Add permission, cancellation, schema validation and stale-target tests. Run the application, verify actual behavior, fix errors, and document remaining limitations before expanding scope.

## 25. Technical references

- [Microsoft UI Automation](https://learn.microsoft.com/en-us/windows/desktop/winauto/entry-uiauto-win32)
- [Windows.Graphics.Capture](https://learn.microsoft.com/en-us/windows/apps/develop/media-authoring-processing/screen-capture)
- [DXGI Desktop Duplication](https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/desktop-dup-api)
- [Win32 SendInput and privilege limitations](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)
- [llama.cpp multimodal documentation](https://github.com/ggml-org/llama.cpp/blob/master/docs/multimodal.md)
- [whisper.cpp microphone streaming example](https://github.com/ggml-org/whisper.cpp/tree/master/examples/stream)
- [Microsoft OmniParser](https://github.com/microsoft/OmniParser)

**Status:** Proposed architecture. Technology choices, timelines and performance targets are planning assumptions to validate through implementation and benchmarks. No application has been built yet.
