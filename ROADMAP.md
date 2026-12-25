# Roadmap

The blueprint remains the source of truth for the full MVP. The current development build is 0.3.0-preview.1.

| Milestone | Status |
|---|---|
| Native Windows host and provider interface | Implemented |
| Consented foreground-window preview / active-window identity / UIA | Initial implementation |
| Independent schema, broker, approvals and per-step verification | Initial implementation |
| Observe, Guide, Copilot, overlay and session activity | Initial implementation |
| Hotkey and human input checks | Tagged input and cancellation tested in the demo. Physical interruption still needs trials |
| Portable framework-dependent folder | Build script |
| Windows Graphics Capture | Continuous selected-window capture, adaptive sampling, resize handling and timing instrumentation |
| OCR and frame-change detection | Tesseract text regions, confidence, preview annotations and change-gated OCR |
| Local visual understanding | Opt-in Ollama vision with read-only reports and bounded preview annotations |
| Isolated UIA worker, focus return, keyboard, pointer and panel | Supervised workspace preview |
| Application-specific permissions and multi-display acceptance | Open release gates |
| Reliable automatic task execution with stronger outcome evidence | Next |
| Streaming voice interaction | After reliable task execution |

[v0.3 acceptance](docs/acceptance-v0.3.md) tracks observed results and release gates for mixed DPI, protected windows, focus and interruption, and sustained capture performance. [v0.2 acceptance and benchmarks](docs/acceptance-v0.2.md)
