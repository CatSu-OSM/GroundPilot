# Privacy

Capture is opt-in and uses Windows Graphics Capture for the selected window while it is foreground. Visible content can contain private information, including fields whose pixels remain visible even when UI Automation excludes their controls. GroundPilot holds frames and OCR results in memory. If enabled, local Tesseract receives images through a process pipe and returns text through stdout.

The built-in planner and OCR work offline. Optional Ollama text planning sends instructions, UI metadata and recent activity to the local loopback server after checking that it reports cloud disabled. Enabling the separate vision option sends the current image and its visual and semantic observations on a description request. Ollama is a separate process with its own data handling. Stop clears preview and observations. Clear history or close GroundPilot to discard the in-memory activity log, including any OCR or vision reports displayed there.
