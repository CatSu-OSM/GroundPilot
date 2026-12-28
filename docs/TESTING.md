# Test procedure

For the desktop awareness preview, see the [v0.9 demonstrations and check matrix](acceptance-v0.9.md).

Run the automated core tests with `dotnet run --project tests/GroundPilot.Tests.csproj -c Release`. They cover mode restrictions, approval, identity, freshness, stale targets, password exclusion, cancellation, OCR parsing, physical-pixel coordinate mapping and strict vision responses.

Manual Windows test:
1. Open the test workspace, select it, start capture and switch to it. Verify the preview and status show a fresh observation.
2. Return to GroundPilot, Observe mode; inspect. Try clicking; verify denied.
3. Guide mode: highlight Toggle status; switch to the workspace; verify the outline appears without clicking.
4. Copilot mode: click Toggle status, deny approval; verify no change. Then approve from the panel and remain idle; verify label changes.
5. Type a short unique string into the demo field through Copilot; verify exact value and log.
6. Repeat but press the displayed stop shortcut during approval; verify capture stops and no action occurs.
7. Move target before execution or change focus; verify stale target or focus causes rejection.
8. Verify no screenshots/logs are written to disk and that built-in operation does not make network requests.
9. Enable Local OCR and capture the demo. Verify green boxes surround the painted text and **read screen** reports the code. Compare text against **inspect**, which lists accessibility elements.
10. Keep the target static, then run the demo's 10-second capture benchmark. Compare displayed FPS, change classification and OCR skips. Stop and record the session timings. Repeat at the desired FPS cap, window size and monitor scale.
11. Resize, minimize, restore and close the target. Verify the preview resizes and handling follows the capture status. Overlap the demo with a nonactivating window with distinct content and inspect the preview for scope isolation.
    Open the target's system menu with Alt+Space, then close it and use **Open demo dialog**. Check the two distinct status messages and verify that capture pauses for the dialog.
12. Configure a loopback Ollama vision model and enable the separate vision option. With OCR off, ask for the demo code. Repeat and press Ctrl+Shift+F8 before the request finishes, then verify capture clears and no late report appears.
13. Publish with `./scripts/publish.ps1` and launch `dist/GroundPilot-0.9.0-preview.1/GroundPilot.exe` to check the portable entry point.

## Interactive fixture

Use an isolated, unlocked Windows desktop with no active work. This opt-in test sends real input, moves the pointer, automatically approves disposable demo steps, and deliberately blocks its own window thread briefly. CI builds the fixture without running it. If Windows denies foreground activation the fixture must fail safely. Do not retry until the desktop is idle.

```powershell
./scripts/publish.ps1
$env:GP_TEST_PORTABLE = (Resolve-Path dist/GroundPilot-0.9.0-preview.1/GroundPilot.exe).Path
dotnet run --project desktop-tests -c Release -- --demo
```

For an optional separate local vision trial, run with GP_TEST_VISION=1 and the documented local qwen3-vl:4b-instruct server. The vision trial pauses capture on the panel to hold the image revision fixed and prints the model result for inspection.

Also try a physical mouse movement during drag and the displayed stop key during approval. Verify no further steps, button release, a clear activity message and a new approval on retry. Open a dialog while awaiting approval. Move or cover a target and confirm no dispatch. Try arbitrary buttons and shortcuts in an unrelated disposable document. Verify refusal. Repeat across monitors with different scaling, including a left-hand monitor, and confirm moved targets require fresh observations. Test elevated and capture-excluded targets only for denial.

Repeat this procedure after changes to capture, planning or input. [Original interactive baseline](acceptance-2026-12-25.md) · [v0.2 acceptance and benchmarks](acceptance-v0.2.md)

## Supervised application trials

Run only on an unlocked disposable desktop with no private work. The following opt-in fixture launches real apps, creates temporary files, grants its own test profiles and approves steps without UI prompts. Each invocation uses one profile. Activate the new target promptly if Windows does not foreground it. Stay idle until the fixture finishes. Do not use a personal document. Inspect the printed folder, timings, outcomes and exit status.

```powershell
dotnet run --project desktop-tests -c Release -- --apps Notepad
dotnet run --project desktop-tests -c Release -- --apps Explorer
dotnet run --project desktop-tests -c Release -- --apps Calculator
$env:GP_TEST_INTERRUPT = '1'
dotnet run --project desktop-tests -c Release -- --apps Explorer
Remove-Item Env:GP_TEST_INTERRUPT
```

For optional translation cancellation, run the documented cloud-disabled local Ollama model and use `dotnet run --project desktop-tests -c Release -- --inference`. The first request must still be pending at 1.5 seconds. The second prints a candidate translation.

In the portable UI try the README goals. Deny editing, deny export, set a one-action budget, decline approval, correct a pending goal, replan, revoke and attempt an unrelated target. Confirm each refusal. Test the ten-minute expiry, a tab switch, foreground dialog and occupied shortcut. Ensure exported text matches the editor and a second export never replaces an existing Result.txt. Verify no navigation outside the fixture folder. Repeat without task-wide approval. Close only the test windows or tabs and review disposable files before cleanup.

Set GP_TEST_PANEL=1 for a separate Explorer trial with the same --apps Explorer command. This fixture drives the real permission form and panel programmatically, pauses a pending approval, replans and stops after verification. Clear the variable afterwards. A desktop session must have an available emergency hotkey. The app may require a manual foreground switch at launch. Older evidence is in [v0.3 acceptance](acceptance-v0.3.md).

## Voice preview

Use an idle Windows x64 test desktop. Always ask for direct consent before opening a real input. The synthetic tests use Microsoft SAPI and speakers. They require an installed English voice. Run in a fresh PowerShell from the checkout.

```powershell
./scripts/publish.ps1 -WithVoice
dotnet build desktop-tests/Live.csproj -c Release
$env:GROUNDPILOT_VOICE = (Resolve-Path dist/GroundPilot-0.6.0-preview.1/voice).Path
$trial = (Resolve-Path desktop-tests/bin/Release/net8.0-windows/GroundPilot.exe).Path
& $trial --voice
& $trial --spoken Notepad
& $trial --spoken Calculator
```

The last two commands grant permissions and press approvals programmatically. They affect a real disposable document and calculator. Activate only the new target when prompted. Watch partial and final text, the replacement plan, verification and spoken cancellation. A focus refusal should stop the run. For the desktop fixture set `$env:GP_TEST_STOP_ONLY='1'` before `--demo` to skip the long keyboard/pointer sequence and isolate takeover and emergency simulation. Unset it for full coverage.

Separately, only with consent, `& $trial --mic-once` opens the visible default-input level meter for ten seconds. Stop early via the button. It does not transcribe. For human acceptance, explicitly opt in again in the product, check the device, speak in both modes and compare transcripts. Mute, speak again and verify no new levels, goals or transcripts. Check device loss, recovery, acoustic echo, partial rejection, hotkey, physical takeover, sustained load and all monitor combinations. Record device, environment and failures. See [measurements](acceptance-v0.5.md).

## Generalized dynamic interaction (v0.7)

Run the core suite (`dotnet run --project tests/GroundPilot.Tests.csproj -c Release`) to verify all 191 checks, including generic profiles, semantic UIA patterns, objective completion tracking, dynamic planning, verification, and voice dynamic goal parsing.

For automated live desktop testing against the disposable multi-layout fixture, Character Map, and Calculator focus checks:

```powershell
dotnet build apps/test-fixture/GroundPilot.TestFixture.csproj -c Release
dotnet build desktop-tests/Live.csproj -c Release
.\desktop-tests\bin\Release\net8.0-windows\GroundPilot.exe --dynamic
```

For interactive multi-layout testing on an unlocked desktop:

1. Build and launch `apps/test-fixture/GroundPilot.TestFixture.csproj` with `--layout A`, `--layout B`, and `--layout C`.
2. Select the fixture window in GroundPilot, click **Authorize selected…**, review the executable path, and enable bounded control interaction.
3. Run deterministic or Ollama-planned objectives across text fields, checkboxes, sliders, lists, tabs, menus, and buttons.
4. Verify that clicking `Delete All Data` is rejected by `PermissionBroker.CheckSemantic`, that physical mouse/keyboard input during execution interrupts the task, and that spoken dynamic commands require visible panel approval. See [v0.7 acceptance report](acceptance-v0.7.md).

## Adaptive preview

After the voice setup above, run `& $trial --compare` for paired first and repeated CLI and native decodes. The same synthetic clip is used in both modes. Check the fallback flag. Set `$env:GP_TEST_EDITS='1'` and run `& $trial --apps Notepad` for six paired observations and a real disposable multi-edit with programmatic approval. With offline qwen3-vl:4b-instruct running, add `$env:GP_TEST_MODEL='1'` to test a follow-up generated edit. Close the disposable tabs afterward.

Run `./scripts/vision-benchmark.ps1` with local offline Ollama and the installed model. Use a fresh server for a cold load. The script draws its own fixture. Repeated images can hit the cache. Record each result and load time separately. See the [v0.6 report](acceptance-v0.6.md).

## Multimodal adaptive trials (v0.8)

Core checks: `dotnet run --project tests/GroundPilot.Tests.csproj -c Release` must pass 314 checks (includes the original 191 plus unified perception, routing, tracker, visual grounding, visual-click routing, frame-hash area, tolerant parsing, model-message and clause-progression checks).

Live dynamic trials need an idle, unlocked desktop and the built fixture. Build with `dotnet build apps/test-fixture/GroundPilot.TestFixture.csproj -c Release`, `dotnet build desktop-tests/Live.csproj -c Release`, then run from the checkout:

```powershell
.\desktop-tests\bin\Release\net8.0-windows\GroundPilot.exe --dynamic
```

Optional `GP_TEST_ONLY=layouts|charmap|calculator|ocr|visual|model` runs one group. The `visual` and `model` groups need local Ollama started with `$env:OLLAMA_NO_CLOUD="1"`, `OLLAMA_HOST=127.0.0.1:11434` and the installed `qwen3-vl:4b-instruct` model. The trials launch the fixture themselves, grant temporary test sessions and approve programmatically. Stay idle while they run. Expect: Calculator focus 3/3 (the harness runs this check first, because the real app launches Calculator from its own foreground window); Layouts A/B/C 4/4 verified each; Character Map toggles Advanced view off then on (20 -> 33 controls); Layout D OCR reads painted `Canvas code 7391` that UIA does not see; visual grounding locates, approves, clicks and verifies the painted `Canvas Preview Button` (`Canvas state: Clicked 1`); model reasoning plans four verified actions from a natural-language objective and ends with the independent label `Applied: Alice | Sync=On | Vol=65`, then proves a missing model fails cleanly. See [v0.8 acceptance](acceptance-v0.8.md) for measured values.

Sustained trial: `--soak 15` (minutes; 1-120) runs the animated Layout A fixture with production Windows Graphics Capture at a 10 fps cap, UIA inspection every 5 s, OCR every 20 s, a verified four-step dynamic task every 60 s, and a local model warm-up every 240 s. It ends with one `SOAK PASSED|FAILED key=value ...` summary line (capture FPS, readback, UIA/OCR/task/dispatch/verify latency, model warm-up, cancellation latency, host CPU and working set). Use 30/60 minutes for longer runs; record the machine, model and Ollama state.

Synthetic voice regression (no microphone): after `install-voice.ps1` or with a prepared voice folder, set `$env:GROUNDPILOT_VOICE` to the absolute folder that contains `Release\whisper-cli.exe`, `whisper.dll` and the models, then run `--voice`, `--compare`, `--spoken Notepad` and `--spoken Calculator` from `desktop-tests\bin\Release\net8.0-windows`. The spoken trials use SAPI synthetic speech, grant temporary permissions and press panel buttons programmatically. Real human speech and human approval through the floating panel still require a person: launch GroundPilot, open **Calculator**, grant capture, set **Planning provider** to **Ollama (local)** (the model box lists installed models and selects the only one; choose it if it is blank), hold **Hold to talk**, say `Calculate twelve plus seven`, check **Final** and the proposal, then click **Approve** on the panel and confirm `Verified 19`. To also check an in-app visual click, start the fixture with `--layout D`, set **Planning provider** to **Ollama (local)**, check **Send selected frame to local Ollama for description**, type `visually click the blue button labeled Canvas Preview Button` in the **Instruction** box, click **Refresh windows**, select the fixture, click **Authorize selected…**, check **Allow bounded control interaction**, set **Seconds per task** to 90, and click **Grant and capture**. Click **Run** on the panel within about 20 s, wait for the orange outline and the `Visual target · NN% confidence` prompt (about 17-25 s), then click **Approve**. Check that the canvas label changes to `Canvas state: Clicked N` and the panel shows a line starting with `Visual grounding (verified):`. Record the device, transcript and result.
