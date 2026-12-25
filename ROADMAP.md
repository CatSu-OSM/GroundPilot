# Roadmap

The blueprint remains the source of truth. Version 0.1.0 is a foundation preview, not a declaration that its entire MVP checklist is fulfilled.

| Milestone | Status |
|---|---|
| Native Windows host and provider interface | Implemented |
| Consented foreground-window preview / active-window identity / UIA | Initial implementation |
| Independent schema, broker, approvals and per-step verification | Initial implementation |
| Observe, Guide, Copilot, overlay and session activity | Initial implementation |
| Hotkey and human input checks | Pending-action emergency stop live-tested; in-flight arbitration still needs testing |
| Portable framework-dependent folder | Build script |
| Windows.Graphics.Capture, OCR, frame-change detection | Next, after interactive baseline |
| Stronger identity, isolated UIA worker, input arbitration, keyboard/window control | Next |
| Vision and model capability discovery, reliable multistep planning | Next |
| Voice, streaming, persistent workflows, plugins, cross-platform | Later |

Release gates: complete manual test-window scenario; test Notepad, Explorer, Settings and multi-monitor/high-DPI scenarios; test protected/elevated windows, user interruption and timeouts; add reproducible capture/inference latency benchmarks. Only mark features complete once tests demonstrate their outcomes.
