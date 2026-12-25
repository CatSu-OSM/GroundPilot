# GroundPilot 0.1.0 — foundation preview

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
5. Review the activity log. A changed UI is not proof of the intended outcome; an exact observed text value is verified. Repeat for another supervised step.

**Ctrl+Shift+F8** stops the current session, including capture. Copilot is disabled if the hotkey cannot be registered. The Stop button is also available. Capture starts off and stops when you change targets.

### Optional local AI

Start a compatible Ollama server with cloud disabled and install a model yourself. In PowerShell, set `$env:OLLAMA_NO_CLOUD="1"` before starting the server. Select Ollama in GroundPilot and enter its exact installed model name. The application checks that the loopback server reports cloud disabled. Only structured UI metadata (including visible non-password edit values) and instructions are sent, not screenshots. Use the built-in planner for entirely model-free operation. Models are not bundled.

### Portable build

```powershell
.\scripts\publish.ps1
```

Run `dist\GroundPilot\GroundPilot.exe`. This is a framework-dependent Windows x64 portable folder; install the .NET 8 Desktop Runtime on the destination computer. Copy the whole folder rather than the EXE alone.

## What v0.1 actually implements

- Native window selector, explicitly enabled foreground-window preview (~1.4 FPS target), UI Automation element inspection and active-window identity.
- Built-in restricted text planner and optional loopback Ollama text planner behind a common interface.
- Observe, Guide and Copilot; one structured proposal at a time, confirmation, re-observation and independent permission checks.
- Semantic activation/text replacement and hit-tested mouse fallback, guidance outline, in-memory activity, global stop and input-change checks.
- A test window and dependency-free automated core checks.

This is a **foundation preview**, not the completed MVP. Capture uses a foreground screen rectangle via GDI (it can include overlapping content); Windows.Graphics.Capture, OCR, vision input, raw keyboard shortcuts, autonomous workflows, voice, comprehensive OS integration and production-grade safety/performance are upcoming. No claim of verified click intent, real-time latency targets or full cross-platform support is made.

## Development

```powershell
dotnet run --project tests/GroundPilot.Tests.csproj -c Release
```

See [architecture](ARCHITECTURE.md), [roadmap](ROADMAP.md), [security](SECURITY.md), [privacy](PRIVACY.md) and [contributing](CONTRIBUTING.md).
