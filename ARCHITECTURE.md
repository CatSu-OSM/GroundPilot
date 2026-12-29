# GroundPilot architecture

The Windows preview uses a Rust core, a native egui desktop window, a Windows UI Automation adapter, and a local Ollama provider. The core owns the action protocol, app grants, progress feedback, and state verification. A desktop adapter supplies observations and dispatches typed actions. An inference provider turns each observation and the user objective into a structured proposal.

```mermaid
flowchart LR
    U[Conversation and task grants] --> A[Rust task runner]
    A --> O[Scoped Windows UI Automation]
    O --> A
    A --> M[Loopback Ollama]
    M --> A
    A --> G[Permission and live target checks]
    G --> D[Native dispatch]
    D --> O
    A --> U
```

- `rust/src/agent.rs` defines the observation, proposal, evidence, and provider contracts. It requests one step at a time, checks that the expected result can be observed, and evaluates that result against an independent observation after dispatch. A missing postcondition ends the run without repeating the operation.
- `rust/src/windows_desktop.rs` recognizes supported windows by native handle, executable identity, process ID, and creation time. It reads an allowlist of Calculator UIA controls and checks a blank untitled Notepad editor before a semantic write. It rereads the target and checks last-input and foreground state before issuing an operation. It does not expose shell commands, arbitrary keys or coordinates, save, or external communication.
- `rust/src/ollama.rs` uses a fixed loopback address, disables redirects and proxies, and checks the server's cloud setting and the installed model list before sending task context. Tokio handles cancellable inference on the task thread. UI updates and the emergency shortcut run independently of that thread. An in-progress Windows UI Automation call can still return late, so cancellation is checked again before the next dispatch.
- `rust/src/ui.rs` owns observation and interaction consent, streams task progress, and retains the objective when a clarification is answered. Grants stay in memory. Desktop text is represented to the model as data. Only the UI can change authorization.

## Research decisions

| Area | Decision and evidence |
| --- | --- |
| Desktop UI | Use egui for this native Rust milestone. Tauri 2 is a candidate for richer text and voice surfaces if its WebView2 and IPC tradeoffs justify migrating. The UI is outside the core task runner either way. [egui](https://github.com/emilk/egui) · [Tauri prerequisites](https://v2.tauri.app/start/prerequisites/) |
| Local inference | Start with an installed Ollama model and a provider interface. Evaluate llama.cpp's Vulkan backend as an optional local provider using the RX 6600. Measure cold start, ongoing decode, vision prefill, cancellation, and peak RAM and VRAM for the same acceptable task outcomes. [Ollama structured output](https://docs.ollama.com/capabilities/structured-outputs) · [llama.cpp Vulkan build](https://github.com/ggml-org/llama.cpp/blob/master/docs/build.md) |
| Integrated inference and workflow | LocalMaxxer combines Rust and Vulkan with a GPU expert cache and CPU execution for other experts. Its PC Maxxer uses semantic control lists, voice, and an in-context stop. The relevant design lesson is to integrate model choice and computer control into the conversation. Its reported performance is workload-specific. No LocalMaxxer source is incorporated. [LocalMaxxer](https://github.com/LocalMaxxer/LocalMaxxer) |
| Trust and verification | Use explicit task grants, typed operations, fresh targets and postconditions. OpenAdapt is a reference for verification at consequential workflow points. The legacy GroundPilot worker isolation, prompt-injection boundary and test fixtures offer the closest regression baseline. [OpenAdapt](https://github.com/OpenAdaptAI/OpenAdapt) · [Legacy GroundPilot architecture](https://github.com/CatSu-OSM/GroundPilot/blob/legacy-csharp/ARCHITECTURE.md) |
| Capture and input | Evaluate Windows Graphics Capture for scoped windows and DXGI Desktop Duplication for consented monitors. Use physical monitor coordinates with per-monitor DPI awareness. Keep coordinate input behind independent focus, capture freshness, hit testing and interruption checks. [Windows Graphics Capture](https://learn.microsoft.com/en-us/windows/apps/develop/media-authoring-processing/screen-capture) · [Desktop Duplication](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/desktop-duplication-api) · [UI Automation scaling](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-screenscaling) · [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput) |
| Voice | Evaluate CPAL and its Windows WASAPI backend for low-latency device I/O, a resident whisper.cpp process for local streaming ASR and VAD, and Windows speech for output. Treat voice turn ownership, echo handling, and spoken interruption as integration requirements. [CPAL](https://github.com/RustAudio/cpal) · [whisper.cpp](https://github.com/ggml-org/whisper.cpp) |

The Rust implementation is original to GroundPilot. Platform-specific adapters are the extension point for future macOS and Linux implementations.
