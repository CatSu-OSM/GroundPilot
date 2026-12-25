# GroundPilot 0.3.0-preview.1 acceptance

Windows, 2026-12-25. Development branch `groundpilot-v0.3-desktop-interaction`, based on v0.2 commit `f554551`. This is a supervised preview. See [test procedure](TESTING.md) and [previous evidence](acceptance-v0.2.md).

## Results

- Release core suite passed 56 checks, up from 33. Built the Windows app, desktop fixture and framework-dependent win-x64 folder. The previous portable app held its DLLs open, so the tested folder was published separately to dist/GroundPilot-v0.3.
- Launched the portable UI, captured its disposable workspace and observed 21 controls. The published worker also returned 21 controls over pipes. The static portable session yielded four frames in 10.9 s, mean readback 12.0 ms and mean UIA request 326.3 ms. This was not an animation benchmark. The 21.4 FPS sample belongs to v0.2.
- The interactive fixture used real UIA, capture and Windows input on its own topmost test workspace. It activated the floating panel and exercised Run and Approve programmatically. The two approvals produced exact text and a checked checkbox in about two seconds including fixture polling. Panel layout and physical click usability across scales remain manual checks.
- Ctrl+A selected all three characters and Backspace cleared them. The fixture checked selection directly. The engine appropriately reported selection as unverified and Backspace as changed. Tab moved focus. Alt+P opened the Practice menu. The status button, slider value 45, move, single, double and right click, vertical and horizontal scroll and drag all produced the expected results. The two scroll readings were (0, -1) and (1, -1).
- Changed edit contents and lost foreground blocked dispatch. A separate launch failed to acquire foreground and another run halted on competing input. A subsequent full run passed. A test window with WDA_EXCLUDEFROMCAPTURE was refused by the preflight check. No actual elevated or secure desktop test.
- Initial raw-input monitoring cancelled GroundPilot's own SendInput events here. The final temporary low-level hooks exclude tagged injected input. An untagged simulated mouse move during drag triggered interruption in 1 ms. A second drag received the emergency message directly and returned cancelled in 60 ms. No mouse button was held 80 ms later and the modifier check passed. These are synthetic interruption tests. Separately, sending the registered Ctrl+Shift+F9 fallback chord during portable capture cleared the session in 68.1 ms as measured inside the handler. F8 was occupied.
- Cancelling a UIA request after 65 ms returned in under 1 ms at stopwatch resolution. A deliberately stalled target with a 450 ms worker deadline produced a timeout observed at 653 ms. The fixture blocked its own UI thread for 650 ms, so the exact worker termination time was not measured. The next observation returned 22 controls in 385 ms. Production deadline is 3 seconds. Independent process crash injection remains open.

## Timing samples

Individual readings from a successful fixture run, milliseconds. Validation includes worker startup and fresh UIA traversal up to dispatch. Execution measures the API call or physical routine. Verification includes a 90 ms settle delay and a separate worker. Approval adds a 160 ms quiet interval plus focus return and UI scheduling. For the panel text step the measured components total approximately 502 ms from approval to dispatch before scheduling overhead. No latency percentile or improvement over v0.2 is claimed.

| Action | Validation | Execution | Verification |
|---|---:|---:|---:|
| Panel text replacement | 342 | 1.4 | 422 |
| Panel checkbox | 323 | 8.0 | 434 |
| Single click | 370 | 8.8 | 497 |
| Double-click | 368 | 16.6 | 458 |
| Horizontal scroll | 359 | 1.1 | 489 |
| Drag | 366 | 516.1 | 491 |
| Open Practice menu | 374 | 1.7 | 452 |

## Perception and local processing

- Tesseract recognized the painted code 4827 on live capture. In a separate test with one running OCR child, cancellation raised OperationCanceledException and the child exited within 40 ms. The blue synthetic button yielded no useful OCR text.
- With capture paused on the panel to keep the source revision fixed, local qwen3-vl:4b-instruct identified the live code and returned a preview region (14, 144, 258, 29) on a 476 × 463 frame in 27,093 ms. The preview repaint was requested. Alignment was not independently scored. A nearby checkbox was described incorrectly. On a synthetic blue rectangle (200, 180, 400, 110), the model predicted (198, 180, 540, 50). Never use these regions to authorize clicks.
- Ollama reported cloud disabled and TCP snapshots before and after showed a listener on 127.0.0.1:11434. Code inspection found in-memory images and pipes for OCR and UIA. This was not continuous packet capture or a filesystem trace of third-party processes.

## Release gates

Only one 1920 × 1080 display was available. Negative-origin transforms passed automated checks. Mixed DPI, physical negative origins, cross-monitor moves, real elevated targets, physical device interruption, hard process termination during held input, external-app wheel routing and long-duration performance remain unverified. Check Shift+Tab, Delete, additional selection keys, pause/resume, dialog races and obscured paths manually before extending the allowlist. No autonomous execution or consequential authorization is enabled.
