# Architecture

The foundation uses C#/.NET 8. WinForms was chosen for the first compact host because the installed Windows Desktop SDK supports it without external packages; evaluate WPF/Avalonia as the overlay and accessibility requirements expand. OS APIs remain in the Windows host.

```mermaid
flowchart LR
  U[User] --> P[Planner]
  C[Selected foreground window] --> O[Frame, change detector and optional OCR]
  O --> V0[Perception observation]
  A[UI Automation] --> V0
  V0 --> P
  V0 --> R[Optional local vision report and preview region]
  P --> B[Permission broker]
  U --> B
  B --> E[Native execution]
  E --> V[Re-observe and verify]
  V --> U
  S[Stop and human input checks] --> E
```

- `core/Protocol.cs`: typed observation, proposal, result, planner contract and fail-closed permission checks (no OS references).
- `core/OllamaPlanner.cs`: loopback text planning, model capability checks, and read-only visual descriptions with validated preview regions.
- `apps/desktop-windows/Desktop.cs`: window enumeration, UIA traversal, last-input checks, semantic actions, SendInput click fallback, observed verification.
- `apps/desktop-windows/WindowCapture.cs`: capture provider interface and selected-window Windows Graphics Capture. The worker uses one native session while the target is foreground, a two-slot frame pool, pool recreation on resize, and D3D11 readback.
- `apps/desktop-windows/VisualPipeline.cs`: one replaceable pending frame and a reduced tile signature for changed-region detection and adaptive sampling.
- `core/Perception.cs`: frame and session IDs, geometry, DPI, timestamped OCR and vision observations, and rectangle transforms. Window-relative frame coordinates are physical pixels. Screen coordinates use measured native bounds when the dimensions match and can have negative origins.
- `apps/desktop-windows/LocalOcr.cs`: modular local OCR. Tesseract receives a resized in-memory PNG through stdin and returns word boxes and confidence through TSV on stdout.
- `apps/desktop-windows/PilotForm.cs`: consent, selection, operating mode, pending action approval and in-memory history.
- `apps/desktop-windows/Highlight.cs`: nonactivating click-through overlay.
- `tests/`: dependency-free regression checks.

A proposal only contains a type, observed runtime ID and optional text. Runtime identities are scoped to a specific process/window and observation. The broker rejects expired or changed targets, disallowed modes, missing approval, unsupported actions and password fields. The Windows executor re-reads state and checks the foreground and last-input timestamp immediately before action. UIA can block and a dispatched OS action cannot be revoked, so stop is best effort for in-flight calls; it cancels future proposals. A production version needs an isolated UIA worker, stronger input interception, and deterministic verification strategies.

Click verification distinguishes semantic changes from true completion. Text entry is restricted to controls exposing ValuePattern. No model-controlled shell, network, file or arbitrary command primitive is present.

The UI keeps a single current preview, runs UI Automation and OCR off the UI thread, and annotates OCR only if its visual revision still matches. A foreground change pauses capture, and stop cancels the session, clears the preview, and discards late results. UI Automation supplies progress and text cues. Win32 menu state and same-process ownership distinguish open Windows menus and foreground dialogs. Separate top-level windows have their own capture scope.
