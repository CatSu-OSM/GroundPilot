# GroundPilot 0.3 — supervised desktop interaction preview

GroundPilot is a Windows-first, local-first desktop assistant. This implementation follows the [project blueprint](GroundPilot%20Project%20Blueprint.md), starting with the supervised perception–action–verification loop, not voice or autonomous operation.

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

### Built-in Copilot instructions

| Try in the test workspace | What to watch |
|---|---|
| `type Hello then click Practice check` | Exact edit value and checkbox state, each separately approved |
| `click Toggle status` or `slider 45 Level` | New label or slider value |
| `press ctrl+a`, `press shift+right`, `press delete`, `press backspace` | Focus Demo text first. Selection may require inspection. |
| `press tab`, `press shift+tab`, `press alt+p` | Move focus or open the Practice menu |
| `move Practice pad`, `tap Practice pad`, `double Practice pad`, `right Practice pad` | Pointer location or workspace feedback |
| `scroll down Practice pad`, `scroll right Practice pad`, `drag Practice pad` | Counters or completed drop |

Outside the bundled workspace, Copilot permits only movement over selected control types and scrolling on named document, list, grid or tree controls. External clicks, edits, shortcuts and arbitrary coordinates are blocked. Keep the panel clear of the target. The built-in planner permits up to three separately approved text or Practice check steps joined by ` then `. There are no automatic retries.

### Visual perception

The selected foreground window is captured through Windows Graphics Capture. **Max FPS** caps sampling at 5–30 FPS. Capture slows on unchanged content, and Windows can stop producing frames for a static window. The preview shows the measured frame rate and processing times.

Install [Tesseract](https://tesseract-ocr.github.io/tessdoc/Installation.html) with English language data to use **Local OCR**. GroundPilot looks in `%ProgramFiles%\Tesseract-OCR` by default. Set `GROUNDPILOT_TESSERACT` to the full path of a trusted executable if installed elsewhere. Enable **Local OCR**, capture the target, and enter **read screen** to see the latest recognized words in the log. Green boxes mark OCR regions in the preview. Try this on the demo's painted test code.

### Optional local AI

Start Ollama with `$env:OLLAMA_NO_CLOUD="1"` and bind it to `127.0.0.1:11434`. Select **Ollama (local)** and enter the exact installed model name. The text planner sends instructions and structured UI metadata to that server. For a vision-capable model such as `qwen3-vl:4b-instruct`, enable **Send selected frame to local Ollama for description**, capture a fresh frame, and ask what is visible. The result is a read-only report. A valid region from the model can appear in gold in the preview in Guide or Copilot mode. OCR can be enabled independently.

### Portable build

```powershell
.\scripts\publish.ps1
```

Run `dist\GroundPilot\GroundPilot.exe`. This is a framework-dependent Windows x64 portable folder; install the .NET 8 Desktop Runtime on the destination computer. Copy the whole folder rather than the EXE alone.

## What the foundation preview implements

- Continuous selected-window capture, bounded frame buffering, change detection, optional OCR, and combined visual and accessibility observations.
- Built-in restricted text planner, loopback Ollama text planning, and optional read-only local vision.
- Observe, Guide and Copilot; one structured proposal at a time, confirmation, re-observation and independent permission checks.
- Semantic activation/text replacement and hit-tested mouse fallback, guidance outline, in-memory activity, isolated UI Automation workers and temporary input hooks.
- A test window and dependency-free automated core checks.

See the [v0.3 acceptance report](docs/acceptance-v0.3.md) and [test procedure](docs/TESTING.md) for measured results and remaining release gates.

## Development

```powershell
dotnet run --project tests/GroundPilot.Tests.csproj -c Release
```

See [architecture](ARCHITECTURE.md), [roadmap](ROADMAP.md), [security](SECURITY.md), [privacy](PRIVACY.md) and [contributing](CONTRIBUTING.md).
