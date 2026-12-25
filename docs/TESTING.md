# Test procedure

Run the automated core tests with `dotnet run --project tests/GroundPilot.Tests.csproj -c Release`. They cover mode restrictions, approval, target identity, freshness, known action validation, password exclusion, strict JSON and cancellation.

Manual Windows test:
1. Open the test workspace, select it, start capture and switch to it. Verify the preview and status show a fresh observation.
2. Return to GroundPilot, Observe mode; inspect. Try clicking; verify denied.
3. Guide mode: highlight Toggle status; switch to the workspace; verify the outline appears without clicking.
4. Copilot mode: click Toggle status, deny approval; verify no change. Then approve, switch to target and remain idle; verify label changes.
5. Type a short unique string into the demo field through Copilot; verify exact value and log.
6. Repeat but press Ctrl+Shift+F8 before target switch; verify capture stops and no action occurs.
7. Move target before execution or change focus; verify stale target or focus causes rejection.
8. Verify no screenshots/logs are written to disk and that built-in operation does not make network requests.

See [interactive baseline results](acceptance-2026-12-25.md) for the actual 0.1.0 desktop test, including the verification gap and untested cases. Repeat this procedure after changes to capture, planning or input.
