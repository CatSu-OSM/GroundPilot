# Test procedure

Run the automated core tests with `dotnet run --project tests/GroundPilot.Tests.csproj -c Release`. They cover mode restrictions, approval, identity, freshness, stale targets, password exclusion, cancellation, OCR parsing, physical-pixel coordinate mapping and strict vision responses.

Manual Windows test:
1. Open the test workspace, select it, start capture and switch to it. Verify the preview and status show a fresh observation.
2. Return to GroundPilot, Observe mode; inspect. Try clicking; verify denied.
3. Guide mode: highlight Toggle status; switch to the workspace; verify the outline appears without clicking.
4. Copilot mode: click Toggle status, deny approval; verify no change. Then approve, switch to target and remain idle; verify label changes.
5. Type a short unique string into the demo field through Copilot; verify exact value and log.
6. Repeat but press Ctrl+Shift+F8 before target switch; verify capture stops and no action occurs.
7. Move target before execution or change focus; verify stale target or focus causes rejection.
8. Verify no screenshots/logs are written to disk and that built-in operation does not make network requests.
9. Enable Local OCR and capture the demo. Verify green boxes surround the painted text and **read screen** reports the code. Compare text against **inspect**, which lists accessibility elements.
10. Keep the target static, then run the demo's 10-second capture benchmark. Compare displayed FPS, change classification and OCR skips. Stop and record the session timings. Repeat at the desired FPS cap, window size and monitor scale.
11. Resize, minimize, restore and close the target. Verify the preview resizes and handling follows the capture status. Overlap the demo with a nonactivating window with distinct content and inspect the preview for scope isolation.
    Open the target's system menu with Alt+Space, then close it and use **Open demo dialog**. Check the two distinct status messages and verify that capture pauses for the dialog.
12. Configure a loopback Ollama vision model and enable the separate vision option. With OCR off, ask for the demo code. Repeat and press Ctrl+Shift+F8 before the request finishes, then verify capture clears and no late report appears.
13. Publish with `./scripts/publish.ps1` and launch `dist/GroundPilot/GroundPilot.exe` to check the portable entry point.

Repeat this procedure after changes to capture, planning or input. [Original interactive baseline](acceptance-2026-12-25.md) · [v0.2 acceptance and benchmarks](acceptance-v0.2.md)
