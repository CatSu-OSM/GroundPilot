# GroundPilot 0.2 preview acceptance and benchmarks

Test date 2026-12-25. The GitHub default branch was checked independently and resolved to `a031e36246f7328929bcdc0d0c624302c625f77e`. The exact commit and the preview were built on the available Windows machine. Tests used GroundPilot's demo and a standalone nonactivating overlap fixture. The local vision test used Ollama 0.40.25 with cloud disabled and `qwen3-vl:4b-instruct`. The OCR test used Tesseract 5.4.0 with English language data.

## Baseline at the reviewed commit

| Case | Result |
|---|---|
| Release build and core checks | Pass. Zero warnings and errors, 23 checks. |
| Launch, demo capture, Observe inspection | Pass. The report listed 10 accessible controls. |
| Guide outline | Partial. Activity logged that guidance was displayed. The outline was not independently visible in the captured window. |
| Copilot click and exact text replacement | Pass. Click reported `changed` and exact text reported `verified`. |
| Emergency stop during capture | Pass. The hotkey cancelled the session. |
| Stale geometry, human takeover | Tested on the preview below. |

## Portable preview

| Case | Result |
|---|---|
| Release build, expanded checks and x64 portable launch | Pass. Zero build warnings and errors, 33 checks, portable executable launched. |
| Selected-window Windows Graphics Capture | Pass. Capture started after the explicit Start capture action and paused when the target lost foreground. |
| Exclude overlapping content | Pass. The independent orange window reading `OUTSIDE TARGET 9931` visibly covered part of the demo while the preview updated `Waiting` to `Changed` without including the orange window. |
| OCR, bounding boxes and paint-only text | Pass. `read screen` reported `Visual test code 4827`. Green boxes aligned with its words in the preview. The demo paints these words without a named UI Automation control. Window chrome produced some extra OCR tokens. |
| Meaningful changes and OCR gating | Pass for demo animation, a progress control, text changes, resize and idle frames. The preview reported `Pixels changed`, `Progress control visible` and `Unchanged` at the corresponding stages. The Windows system menu was reported as `Window menu open`. Opening the demo's owned dialog paused capture and reported `Owned dialog in foreground`. |
| Observe, Guide and Copilot | Pass. Observe denied a click. The final Guide retest visibly showed a cyan outline on the live Toggle status button and in the preview while the target retained focus. Copilot respected decline and executed an approved click which reported `changed`. Exact text `portable acceptance` was observed in the target and logged `verified`. |
| Stale observation and human takeover | Pass. Human input during target activation cancelled a proposed write. A manual edit after the next proposal caused the approved action to reject the changed target and preserve `manual revision`. |
| Emergency stop during capture and perception | Pass for cancellation during a vision request. The log showed `Cancelled` and no late report appeared. Active OCR cancellation and in-flight UIA calls need separate live tests. |
| Local-only operation | Loopback service and its cloud-disabled status verified. Nine Windows TCP samples during one successful inference observed 24 established loopback connection entries and zero external entries across GroundPilot, Ollama and the model runner. This was sampled TCP data. Packet-level coverage and independent filesystem tracing remain pending. |
| Resizing, minimization and scaling | Maximize and restore passed. The preview refreshed and OCR boxes realigned. Minimizing paused capture, restoring resumed it, and closing reported that the target was unavailable and stopped the session. Automated transforms cover a negative monitor origin, resized OCR input, 144-DPI metadata and absent screen mapping. Live mixed-DPI, multiple-monitor and protected-window tests remain pending. |
| Local vision | Pass for read-only description with OCR off. The model identified `4827` directly from the selected image. Earlier builds hit a 20-second timeout and rejected valid descriptions paired with invalid optional regions. The preview uses a separate vision timeout and accepts a description while dropping an invalid region. Live grounded model annotation remains pending. |

## Measured performance

The demo animation runs for ten seconds. It updates a painted shape and a visible progress control. The measurements below come from the portable preview's one-second samples and per-session counters. Compositor wait uses the frame's QPC-based timestamp when available, and readback measures native frame-to-bitmap processing. CPU is GroundPilot's share of total logical CPU capacity and excludes the Tesseract and Ollama processes.

| Metric | Measured result |
|---|---|
| Animation at 15 FPS cap | 12.6 FPS in two one-second samples. Static samples reached 0 FPS when Windows supplied no new frame. |
| Animation at 30 FPS cap | 21.3–21.4 FPS in two one-second samples with OCR disabled. |
| Compositor wait and readback | 40.3–41.1 ms mean wait and 11.0–11.1 ms mean readback in sampled animation intervals. |
| Change detection | 0.4 ms mean during animation. |
| OCR | Approximately 196–197 ms mean per completed call in animation samples. OCR is rate-limited and a result is discarded if the frame changed before completion. |
| Change gating | 14 unchanged frame skips and 49 completed OCR calls across a longer mixed session that included animation, focus changes, pauses and resizing. |
| UI Automation | Approximately 42 ms mean in animation samples. |
| Vision request | 7.304–21.380 s wall time across three successful OCR-off descriptions on an AMD Radeon RX 6600 with Ollama's Vulkan backend. |
| Resource usage | Roughly 145 MiB GroundPilot working set and 0.8–1.3% total logical CPU during the sampled animation intervals. In a separate twelve-sample Windows GPU Engine run, GroundPilot peaked at 0.3% on one 3D engine and the Ollama runner reached about 100% on one compute engine. Child-process CPU and memory remain unmeasured. |
| Emergency stop | 51.2 ms from handling the hotkey to cancelling the session and clearing the preview in the in-flight vision trial. This measures the application UI response and excludes server teardown. |

These runs cover one machine and a small synthetic target. The highest sampled result was 21.4 FPS at the 30 FPS ceiling.
