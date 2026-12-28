# Roadmap

The blueprint remains the source of truth for the full MVP. The current development build is 0.9.0-preview.1.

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
| Desktop observation, window discovery, follow active and approved app switching | Preview implementation. Multi-display, mixed-DPI and interactive acceptance pending |
| Cross-application calculation transfer | Scoped Calculator and disposable Notepad workflow. Broader multi-app planning and general supervised clipboard transfer remain open |
| Hardware interruption, localization and longer task trials | Open release gates |
| Real-time voice with supervised task execution | [Voice preview](docs/acceptance-v0.5.md) with synthetic replay and level-only microphone testing |

Next validate human speech, feedback and hardware interruption, measure sustained load and shorten inference startup. Broader application understanding and planning depend on retaining explicit grants, bounded tasks and independent verification.

[v0.4 acceptance](docs/acceptance-v0.4.md) tracks observed results and release gates for mixed DPI, protected windows, focus and interruption, and sustained capture performance. [v0.2 acceptance and benchmarks](docs/acceptance-v0.2.md)

## 0.7 preview

Generalized application profiles, universal semantic UIA operations, dynamic planning and verification, multi-layout disposable test fixture, and voice-driven dynamic tasks. See [v0.7 acceptance report](docs/acceptance-v0.7.md).

## 0.8 preview

Unified multimodal perception, adaptive routing with route metrics, local Ollama dynamic planning with warm-up and fresh re-observation, safe supervised visual grounding for controls missing from UI Automation, and a sustained soak harness. Live gates closed in this preview: local model reasoning on a natural-language objective, OCR-assisted reading of painted canvas text, supervised visual grounding with verified state change, Character Map starting from Advanced view off, and a 15-minute sustained trial. Still open: real human speech and human approval through the floating panel, 30/60-minute endurance trials, GPU/VRAM telemetry, multi-monitor/mixed-DPI and protected-window matrices. See [v0.8 acceptance report](docs/acceptance-v0.8.md).
