# Architecture

The foundation uses C#/.NET 8. WinForms was chosen for the first compact host because the installed Windows Desktop SDK supports it without external packages; evaluate WPF/Avalonia as the overlay and accessibility requirements expand. OS APIs remain in the Windows host.

```mermaid
flowchart LR
  U[User] --> P[Planner]
  O[Foreground capture and UI Automation] --> P
  P --> B[Permission broker]
  U --> B
  B --> E[Native execution]
  E --> V[Re-observe and verify]
  V --> U
  S[Stop and human input checks] --> E
```

- `core/Protocol.cs`: typed observation, proposal, result, planner contract and fail-closed permission checks (no OS references).
- `core/OllamaPlanner.cs`: optional local text inference. The provider cannot execute operations.
- `apps/desktop-windows/Desktop.cs`: window enumeration, GDI preview, UIA traversal, last-input checks, semantic actions, SendInput click fallback, observed verification.
- `apps/desktop-windows/PilotForm.cs`: consent, selection, operating mode, pending action approval and in-memory history.
- `apps/desktop-windows/Highlight.cs`: nonactivating click-through overlay.
- `tests/`: dependency-free regression checks.

A proposal only contains a type, observed runtime ID and optional text. Runtime identities are scoped to a specific process/window and observation. The broker rejects expired or changed targets, disallowed modes, missing approval, unsupported actions and password fields. The Windows executor re-reads state and checks the foreground and last-input timestamp immediately before action. UIA can block and a dispatched OS action cannot be revoked, so stop is best effort for in-flight calls; it cancels future proposals. A production version needs an isolated UIA worker, stronger input interception, window capture APIs, and deterministic verification strategies.

Click verification distinguishes semantic changes from true completion. Text entry is restricted to controls exposing ValuePattern. No model-controlled shell, network, file or arbitrary command primitive is present.
