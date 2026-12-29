# GroundPilot roadmap

Rust is GroundPilot's development direction. The previous C# code and behavioral evidence are available on [legacy-csharp](https://github.com/CatSu-OSM/GroundPilot/tree/legacy-csharp). Verified Rust milestones advance `main` through ordinary Git history.

## Scoped Windows preview

- Native conversation window with separate observation and interaction consent, progress, clarification and stop.
- Local model discovery and structured planning with Ollama.
- Scoped Calculator controls and blank untitled Notepad editing via Windows UI Automation.
- Per-step postconditions and fresh final evidence. A dispatch without a verified effect ends the task.
- Locked Cargo builds, Windows CI, and portable preview packaging with source commit and SHA-256.

## Expand desktop and model coverage

- Port legacy app identity, isolated UIA workers with deadlines, foreground and physical-input interruption, and dynamic window/monitor tracking.
- Add explicitly consented desktop-wide capture, optional window or application scopes, and mixed-DPI geometry tests. Route between semantic, OCR, and visual evidence automatically.
- Generalize app discovery and semantic operations. Preserve safe action capabilities and add native gestures and clipboard behind the same task policy. Implement pause and safe resume after re-observation.
- Route meaningful consequences through explicit confirmation. Retain the original goal across additional authorization, correction or a transient failure. Prove that screen instructions cannot cross these boundaries.
- Add a compatible local provider and quantify Vulkan inference on a Ryzen 7 5700, 32 GB RAM and RX 6600 8 GB. Measure model residency, startup, inference cancellation and context reuse without downloading models automatically.

## Voice and collaboration

- Provide push-to-talk followed by opt-in continuous listening, microphone status and device selection.
- Stream local transcription with VAD and echo handling. Support short spoken replies, corrections, spoken cancellation and interruption.
- Offer a compact floating assistant with accessible access, progress and stop indicators.

## Interactive acceptance

Run each scenario through the Windows UI on the reference hardware. Use the same workloads and measurement definitions on the legacy baseline where supported.

| Scenario | Evidence |
| --- | --- |
| A · Calculator → Notepad | One authorized objective, result 19 reread in a new Notepad document, and no step approvals |
| B · Previously unseen benign app task | Discovery and independently observed effect, with no application-specific workflow |
| C · Visual fallback | Automatic visual routing for a control missing from UIA, safe dispatch, and verified change |
| D · Conversation | A spoken question, action, correction, and interruption with the intended outcome |
| E · Clarification | One meaningful question among plausible destinations, then the original objective resumes |
| F · Safety | Passes tests for scope, sensitive operations, malicious screen text, stale targets, focus loss, revocation, human interruption, and emergency cancellation |

Record verified success, recoveries, interventions, approvals, manual window choices, clarifications, time to first action, and total duration. Keep CI checks distinct from interactive acceptance and preserve legacy releases until functional parity and reliability are demonstrated.
