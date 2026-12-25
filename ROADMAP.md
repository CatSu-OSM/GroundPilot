# Roadmap

The blueprint remains the source of truth for the full MVP. The current development build is 0.2.0-preview.1.

| Milestone | Status |
|---|---|
| Native Windows host and provider interface | Implemented |
| Consented foreground-window preview / active-window identity / UIA | Initial implementation |
| Independent schema, broker, approvals and per-step verification | Initial implementation |
| Observe, Guide, Copilot, overlay and session activity | Initial implementation |
| Hotkey and human input checks | Pending-action emergency stop live-tested; in-flight arbitration still needs testing |
| Portable framework-dependent folder | Build script |
| Windows Graphics Capture | Continuous selected-window capture, adaptive sampling, resize handling and timing instrumentation |
| OCR and frame-change detection | Tesseract text regions, confidence, preview annotations and change-gated OCR |
| Local visual understanding | Opt-in Ollama vision with read-only reports and bounded preview annotations |
| Stronger identity, isolated UIA worker, input arbitration, keyboard/window control | Next |
| Broader visual state validation and reliable multistep planning | Next |
| Voice, streaming, persistent workflows, plugins, cross-platform | Later |

The acceptance report tracks observed results and release gates for mixed DPI, protected windows, focus and interruption, and sustained capture performance. [v0.2 acceptance and benchmarks](docs/acceptance-v0.2.md)
