# Privacy

In 0.9, consenting to monitor or entire-desktop observation may show other visible applications in the in-memory display preview. Choosing **Stop** clears that preview and revokes window grants. Active-window UI Automation and optional local OCR or vision remain tied to the current authorized observation context. GroundPilot's calculation transfer uses a verified integer from UI Automation and a disposable document. It does not read or replace the system clipboard.

Capture is opt-in and uses Windows Graphics Capture for the selected window while it is foreground. Visible content can contain private information, including fields whose pixels remain visible even when UI Automation excludes their controls. GroundPilot holds frames and OCR results in memory. If enabled, local Tesseract receives images through a process pipe and returns text through stdout.

The built-in planner and OCR work offline. Optional Ollama text planning sends instructions, UI metadata and recent activity to the local loopback server after checking that it reports cloud disabled. Enabling the separate vision option sends the current image and its visual and semantic observations on a description request. Ollama is a separate process with its own data handling. Stop clears preview and observations. Clear history or close GroundPilot to discard the in-memory activity log, including any OCR or vision reports displayed there.

During dispatch and verification only, low-level mouse and keyboard callbacks check injection flags and an event marker. They do not read or store typed key codes, event coordinates or device IDs. GroundPilot checks current modifier/button state and cursor location for safe dispatch. UI Automation snapshots and action arguments pass to short-lived local children over redirected process pipes. No screenshot or instruction is placed on the worker command line. These are ordinary same-user processes. The interactive test harness prints disposable workspace values to its console.

Application grants, goals and results are session data. The test launcher creates ordinary files under the system temporary directory in a unique GroundPilot-… folder. The files, Result.txt export, application history, recently used entries and Notepad tabs can persist after Stop. No automatic deletion is attempted. Use disposable text only. The selected window can show unrelated tab names, the path bar or other documents when switching tabs. Capture consent covers the entire window. Stop before switching contexts.

Optional goal translation sends the application category and objective to the same loopback Ollama server. A five-minute model keep-alive is requested. Cancelling stops the client waiting and discards late replies. It does not guarantee immediate server memory reclamation.

## Local speech

The microphone starts off. Holding the talk control or explicitly enabling continuous mode opens it. Conversation can pick up background audio even when the target loses focus. Mute before changing context. Stop or close the panel to end the session. While speaking, input frames are dropped. No raw audio file is created by GroundPilot. Audio travels in memory and through the local recognizer's stdin. Cancellation discards results and requests process termination. Memory is not securely erased and OS paging, crash dumps and device software are outside this guarantee.

Direct voice planning uses built-in rules. Transcripts, objectives and results may be displayed and spoken aloud through Windows. Use Quiet for private content. Clear voice clears panel text, instruction and activity, leaving application edits and other observations intact. Stop does not erase history. A manually resubmitted instruction follows the selected typed planner, including optional loopback processing. The pack installer contacts GitHub and Hugging Face for dependencies only.

## Dynamic planning

When an authorized dynamic session uses optional local Ollama planning, `DynamicPlanner.BuildRequest` sends only the objective, profile summary, compact non-password UIA element metadata (excluding coordinates and screenshots), up to five previous verified outcomes, and up to twelve OCR strings if enabled. The built-in deterministic fast-path performs no network or model calls.

## Adaptive preview

Typed adapt requests share the current short disposable note, objective, capability summary, budgets, up to twelve OCR strings and three recent verification entries with the configured local Ollama process. Use disposable data. The task reader retains process state until task cleanup. Experimental speech uses child stdin and stdout with no listening port. Model contexts may remain resident between turns until mute or session teardown. No new microphone consent is implied.

## Unified perception and visual grounding (v0.8)

Unified perception is assembled in memory from data GroundPilot already collected: UI Automation controls, local OCR regions, cached vision descriptions and verified action records. No new data leaves the computer. A visual-grounding request sends one fresh selected-window frame to the local Ollama server together with the target description (and the model prompt), only after explicit local-only checks. The frame is held in memory; the overlay shows only the proposed region. Saved logs from the `--soak` or `--dynamic` development harnesses go to the console or a file path chosen by the tester, not to GroundPilot storage. Optional `GROUNDPILOT_MODEL_RAW_LOG` records malformed model replies only when set for diagnosis; leave it unset in normal use.
