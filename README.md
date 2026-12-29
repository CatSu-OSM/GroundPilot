# GroundPilot

GroundPilot is a local-first, open-source desktop assistant. Give it an objective in conversation and grant it access to the applications it needs. GroundPilot reads the desktop, plans and performs authorized steps, and checks what changed. The project is moving toward voice collaboration and desktop-wide awareness with separate observation and interaction grants.

## Rust preview

Rust is the primary implementation on `main`. The Windows preview has a conversational task interface, local Ollama model discovery, and a scoped UI Automation loop for Calculator and blank, untitled Notepad documents. It asks for clarification when the planner cannot choose a destination, checks each proposed operation against the task grant and live application, and rereads the target to verify the result. Stop and revoke is available in the window. Ctrl+Shift+F12 cancels the current task and revokes access.

1. Start a recent local Ollama with cloud disabled and an already installed model. See the [build and run guide](docs/RUST-BUILD.md).
2. Run GroundPilot, choose the apps for the task, and enable observation. Enable routine actions separately if you want GroundPilot to operate the selected apps.
3. Enter a question or objective. The Advanced section shows the selected local model and any discovery error.

The preview operates on supported semantic controls in the English Windows Calculator and Notepad. Desktop capture, OCR, visual grounding, voice, broader app coverage, and the full acceptance demonstrations are tracked in the [roadmap](ROADMAP.md). The preview depends on the selected model's ability to propose the next action and an exact postcondition.

## Development

- [Build, verify, and package](docs/RUST-BUILD.md)
- [Architecture and research](ARCHITECTURE.md)
- [Roadmap and acceptance criteria](ROADMAP.md)
- [Original project blueprint](GroundPilot%20Project%20Blueprint.md)

The previous C# implementation, its tests, and its documentation are preserved on [legacy-csharp](https://github.com/CatSu-OSM/GroundPilot/tree/legacy-csharp). Existing tags and [published releases](https://github.com/CatSu-OSM/GroundPilot/releases) remain available. The legacy source also remains in this checkout for reference during the transition. The Rust source lives in [rust](rust).

GroundPilot is distributed under the [Apache License 2.0](LICENSE).
