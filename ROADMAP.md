# Roadmap

The blueprint remains the source of truth for the full MVP. The current development build is 0.6.0-preview.1.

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
| Notepad, Explorer and Calculator | Scoped supervised preview |
| Multi-display, hardware interruption, localization and longer task trials | Open release gates |
| Real-time voice with supervised task execution | [Voice preview](docs/acceptance-v0.5.md) with synthetic replay and level-only microphone testing |

Next validate human speech, feedback and hardware interruption, measure sustained load and shorten inference startup. Broader application understanding and planning depend on retaining explicit grants, bounded tasks and independent verification.

[v0.4 acceptance](docs/acceptance-v0.4.md) tracks observed results and release gates for mixed DPI, protected windows, focus and interruption, and sustained capture performance. [v0.2 acceptance and benchmarks](docs/acceptance-v0.2.md)

## 0.6 preview

Validate live conversational interruption and noise handling, extend typed substitution planning to other independently verifiable profiles and test more hardware. Keep resident recognition optional until repeated trials show a benefit. See [benchmark report](docs/acceptance-v0.6.md).
