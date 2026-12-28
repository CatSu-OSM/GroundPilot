# GroundPilot v0.9.0-preview.1 acceptance

This report records local checks for the development preview. Publication requires the Windows build and portable artifact from the matching commit, plus the applicable interactive gates.

| Check | Result |
| --- | --- |
| Core regressions | 333 checks passed. The suite preserves coverage from the 314-check baseline. The visual assertions now require objective-specific evidence. |
| Windows builds | Host, fixture and desktop trial projects compiled with zero warnings and errors. |
| Display capture | Windows Graphics Capture returned a frame matching the native bounds of one 1920×1080 display at 96 DPI. |
| A · Follow active application | The low-level trial attributed a fresh UIA snapshot to Layout A in 4,227 ms from process launch. It timed out waiting for Layout B to become foreground. Live desktop capture followed the human test between Calculator, Notepad and the Layout D fixture. A dedicated three-ordinary-app check remains pending. |
| B · Supervised activation | The background harness was refused by Windows. With human approvals, the app independently verified Calculator and disposable Notepad in the foreground, including the switch between them. Unauthorized and revoked activation trials remain pending. |
| C · Calculation and document transfer | The human trial reached both launch approvals and granted window interaction. The launch-verification race prevented the workflow from retaining Calculator as a transfer source. A second trial confirmed Calculator and disposable Notepad could appear and receive grants. An interruption after launch still prevented registration. Launch verification now runs without requesting foreground again, and transfer can use one independently verified Calculator with a supervised grant. The disposable Notepad destination still needs to originate in the current session. The follow-up live trial verified 12 + 7 = 19, re-read 19, and verified activation of the disposable Notepad window. The write was interrupted and the exact disposable tab remained unmodified. End-to-end transfer is pending. |
| D · Automatic visual routing | The installed vision model ran in local-only mode and read the synthetic benchmark code correctly in eight of eight requests. Timing ranged from 125 ms on cached prompts to 14,953 ms for the first request, including 7,824 ms of model loading. The live Layout D request automatically selected visual grounding and found the blue button at 98% confidence in 26.0 s. The original geometry check rejected its frame before approval. The updated check handles contained compositor frame bounds in physical coordinates. A live click and independent outcome check remain pending. Regressions cover rejection of unrelated semantic changes and missing or stale outcome evidence. |
| E · Human voice | A human participant spoke the active-app question and confirmed GroundPilot returned the current application. The live trace recorded ChatGPT as foreground. The multi-app spoken transfer and emergency interruption are pending. |
| F · Security | Core regressions exercise window identity, freshness, restricted controls, consent and approval tokens. During the live transfer the input guard stopped the Notepad write, and fresh UI Automation readback found the disposable tab unmodified. The rest of the desktop-specific matrix remains pending. |
| Endurance and hardware | 30- and 60-minute trials, mixed-DPI and multi-monitor testing, hot-plug, orientation, and comparative performance measurements are pending. |

## Interactive verification

Use an unlocked test desktop and the disposable document created by GroundPilot. Record the app identity and result of each step.

1. Grant **Entire desktop** observation with **Follow active application** on. Bring Calculator, Notepad and Explorer forward in turn. Check the floating panel, the active-window preview and the display preview. Verify the previous OCR text disappears when focus changes.
2. Grant Calculator and a disposable Notepad window supervised access from **App permissions**. Request **Switch to Calculator** and independently check the foreground window after approving. Repeat without a grant and after revocation.
3. Open a disposable Notepad document through GroundPilot. Enable supervised interaction for it and exactly one verified Calculator window. Request **Calculate 12 plus 7 and copy the result into this disposable document**. Approve each operation while the desktop is idle. Confirm Calculator shows 19 and Notepad contains 19.
4. In the authorized Layout D fixture, select an installed local vision model. Ask **Click the blue Canvas Preview Button then verify "Canvas state: Clicked 1"**. Verify the outlined target and the outcome text. Repeat with unrelated notifications, animations, overlaps, and a target update while approval is pending.
5. Repeat app discovery and switching with live speech. Use the visible approval controls. Test the spoken stop command and the emergency hotkey during a pending operation.
6. Run the same activation and action paths with a stale handle, changed foreground, expired grant, protected window, revoked permission, and physical input while dispatch is pending. Put instruction-like text in a disposable app and verify it cannot grant permissions or schedule a new desktop operation.

For the low-level display and foreground trial, build the fixture and run:

```powershell
dotnet run --project desktop-tests -c Release -- --desktop-observe apps/test-fixture/bin/Release/net8.0-windows/GroundPilot.TestFixture.exe
```

Foreground activation depends on Windows and the interactive session. The harness records fixture launch to attributed UIA snapshot time if Windows grants foreground. Run the existing `--soak 30` and `--soak 60` trials on an idle interactive desktop to collect window-capture and inference baselines. Record separate desktop capture, topology changes and device metrics during the new workflow.
