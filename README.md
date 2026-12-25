# GroundPilot 0.2 — visual perception preview

GroundPilot is a Windows-first, local-first desktop assistant. This implementation follows the [project blueprint](GroundPilot%20Project%20Blueprint.md), starting with the supervised perception–action–verification loop, not voice or autonomous operation.

## Try it

Requires Windows 11 and the .NET 8 Desktop Runtime (the SDK is needed to build). No account, model download or API key is required for the built-in planner.

```powershell
dotnet build apps/desktop-windows/GroundPilot.csproj -c Release
.\apps\desktop-windows\bin\Release\net8.0-windows\GroundPilot.exe
```

1. Select **Open test window**, or refresh and select an existing window.
2. Choose Observe, Guide or Copilot. Start capture, then switch to the target window. The preview refreshes while that window is foreground. Return to GroundPilot after a fresh observation.
3. Enter **inspect**, **highlight Toggle status**, **click Toggle status**, or **type Hello GroundPilot** (the test window has one edit field).
4. Select **Propose next step**. In Copilot, approve the exact proposed action, switch to the target within ten seconds and stop moving the mouse or typing.
5. Review the activity log. Clicks report observed UI changes. Text replacement is verified when the exact requested value is observed.

**Ctrl+Shift+F8** stops the current session, including capture. Copilot is disabled if the hotkey cannot be registered. The Stop button is also available. Capture starts off and stops when you change targets.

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
- Semantic activation/text replacement and hit-tested mouse fallback, guidance outline, in-memory activity, global stop and input-change checks.
- A test window and dependency-free automated core checks.

See the [v0.2 acceptance and benchmark report](docs/acceptance-v0.2.md) for measured results and remaining release gates.

## Development

```powershell
dotnet run --project tests/GroundPilot.Tests.csproj -c Release
```

See [architecture](ARCHITECTURE.md), [roadmap](ROADMAP.md), [security](SECURITY.md), [privacy](PRIVACY.md) and [contributing](CONTRIBUTING.md).
