# GroundPilot 0.4.0-preview.1 acceptance

Windows trials on 2026-12-25, based on v0.3 commit 7deb791. Development preview only. See [procedure](TESTING.md). The portable x64 build requires .NET Desktop Runtime 8. The app launched in Observe with capture off. The published worker returned 21 controls. Previous portable folders were kept separate.

## Real applications

All three desktop workflows used the installed Windows applications, disposable inputs and the built-in planner. The opt-in fixture granted permissions and supplied approvals programmatically. Some launches needed manual foreground activation. Initial attempts with missing focus, interrupted input or an obscured or disabled control stopped. These are individual successful observations, not averages or reliability estimates.

| Workflow | Plan ms | First dispatch complete ms | Total ms | Approvals | Dispatched / planned | Read retries |
|---|---:|---:|---:|---:|---:|---:|
| Notepad, correction, undo, menu and export | 9.8 | 1047 | 14839 | 2 | 8 / 8 | 0 |
| Explorer, List view, sort by size and select | 11.7 | 2129 | 10490 | 1 | 4 / 4 | 0 |
| Calculator, 12 + 7 | 8.4 | 1409 | 7042 | 1 | 5 / 6 | 0 |

Task times start at the execution loop and include approval callbacks, observation, validation, worker startup and verification. Launch, initial session consent and planning are separate. A skipped plan step sends no input. No duplicate dispatch was observed in these successful traces. Semantic necessity beyond the approved recipe was not independently scored.

| Step | Dispatch ms including fresh validation | Verification ms |
|---|---|---|
| Notepad draft, select all, correction | 446, 540, 439 | 625, 546, 520 |
| Test edit, undo, open and close Edit menu | 594, 423, 442, 573 | 660, 596, 1098, 1096 |
| Export new file | 832 | 966 |
| Explorer navigate, view, sort, select | 1065, 810, 760, 1076 | 861, 992, 823, 847 |
| Calculator 1, 2, plus, 7, equals | 419, 420, 403, 402, 402 | 495, 504, 490, 493, 490 |

- Notepad opened the generated file as a new tab. An early simulated typing attempt dropped characters. Verification stopped that task. The final adapter uses ValuePattern to replace text, verifies selection and content via TextPattern, and uses bounded shortcuts for the undo and menu exercise. A separately approved create-only Result.txt export was reopened and independently read as “Hello from GroundPilot.” This is an editor snapshot, not the native Save As workflow. The original empty fixture is not overwritten.
- Explorer navigated to Examples, changed to List view, applied the size sort and verified selection of Sample.txt (19 bytes). An early direction-sensitive sort check rejected a result. The corrected check compares the primary field independently of direction. A separate run found Details and name sorting already satisfied and omitted both, completing in 6671 ms. Host CPU time in the List trial was 625 ms and peak working set 79 MiB. This excludes worker processes and Explorer. GPU and aggregate memory were not measured.
- Calculator verified its initial zero and skipped clearing. It observed the pending operator and the final display of 19. Other operators have planner tests only. The local Windows frame host and Calculator child were both identified.
- The separate Explorer panel trial opened the permissions dialog, paused a pending approval, replanned, then verified navigation and selection in 5922 ms. Stop cleared the grant and capture. An untagged simulated mouse event after the first verified Explorer step interrupted another trial in 1.7 ms. No later step ran.

## Regression and safety evidence

- 97 core checks passed. Coverage includes old modes, unprofiled input rejection, wrong app and operation, mismatched process, expired and altered approvals, stale observation, limits, cancelled runs, bounded rereads and incorrect completion evidence. The profile tests use synthetic grants. No attempts were made to interact with an account or elevated interface.
- The desktop fixture rejected a capture-excluded test window, detected a deliberately crashed worker and successfully observed the next snapshot. A 450 ms deadline on a fixture thread stalled for 650 ms was observed at 653 ms. Recovery took 425 ms. Mid-drag simulated takeover returned in 4 ms, with no held buttons or modifiers on follow-up. A simulated emergency message during a second drag stopped the session in 89 ms. Physical devices were not used for these measurements.
- Live capture and local OCR read 4827. The Guide path reported guidance displayed with target focus preserved after a focus regression was corrected. The outline was not independently pixel-scored. Editing the pending instruction cancelled approval, and a newly approved practice sequence completed. Workspace keyboard, slider, click variants, scrolling and drag passed the interactive assertions.
- Local Ollama qwen3-vl:4b-instruct, cloud disabled, translated “add twelve and seven” to “calculate 12 + 7” in 9848.1 ms. Cancelling a prior request pending after 1500 ms returned in 2.8 ms. The server logged a disconnected client. This measures client cancellation during a pending model request, not GPU shutdown or proof of token generation. The model did not execute the arithmetic task.
- The same model described the live 476 × 463 demo frame in 29702 ms and read 4827. It misidentified a neighboring control. No retained region was confirmed in that run. Vision remains advisory.

## Open gates

Physical keyboard and mouse takeover, hard termination during a key chord or drag, elevated apps, mixed DPI, multiple displays and cross-monitor moves remain unverified. No endurance, GPU, localization or independent app-wide permission audit was performed. Focus timing varies and unrecognized application states can require manual assistance. Recovery is limited to fresh observations, skipping satisfied steps and explicit replanning. There is no general-purpose autonomous planner. The secondary editor, native save dialogs and arbitrary folders remain outside the profiles. Temporary test files can persist after closing the applications.
