# Interactive acceptance — 2026-12-25

Baseline: commit 02f04a52d341d3a13f531dbc5617be75ea847257, Windows 11 desktop, portable x64 0.1.0. The test used only GroundPilot's own test workspace and its built-in offline planner. The application was driven via normal UI controls; actual results were inspected separately in the target window. No pre-existing documents or external applications were modified.

| Scenario | Outcome | Evidence |
|---|---|---|
| Launch and choose test workspace | Pass | Real window opened and selected. |
| Consented GDI capture / foreground pause | Pass | Preview showed workspace; 10 UIA controls observed; capture paused when main window took foreground. |
| Observe inspect | Pass | Report listed workspace, edit field, toggle and other controls. |
| Observe click denial | Pass | Activity: "Mode does not permit this action." |
| Guide highlight | Partial | Activity: "Guidance displayed"; status remained Waiting. Transient outline was not independently visually captured. |
| Copilot decline | Pass | Exact window/control dialog shown; No produced "Declined"; target remained Waiting. |
| Copilot approved toggle | Action pass, verification gap | Target visibly changed from Waiting to Changed. Activity correctly returned unverified because the label's fixed accessible name hid the changed text. |
| Copilot approved text | Pass | Target field contained exactly "GroundPilot acceptance 2026"; activity: "type_text: verified". |
| Global emergency stop before target activation | Pass | Approved replacement "CANCELLED TEST", pressed Ctrl+Shift+F8 before switching. Activity: "Emergency stop: session cancelled", "Cancelled". Capture off, next-step button disabled; original field value remained intact. |
| Explicit stale geometry / mid-action focus or human takeover | Not run | Core tests exercise target mismatch; dedicated live cases remain. |
| No persistent capture or network activity | Not independently audited | Built-in planner used; file/network monitoring not performed. |
| Notepad, Explorer, Settings, multiple monitors, elevated/protected windows | Not run | Separate acceptance matrix required. |

Finding: the original demo's label exposed the static accessible name "Result" instead of its visible state. This prevents semantic change detection even though the action works. The follow-up removes that fixed name and adds dedicated verification tests. Clicks continue to report *changed*, not *verified*, unless an explicit intended postcondition can be established.

Do not interpret these initial results as comprehensive desktop safety certification. Repeat the acceptance procedure after capture and input backend changes.
