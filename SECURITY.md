# Security

Use GroundPilot with ordinary Windows user privileges. Observation and interaction have separate grants. The Rust preview validates typed proposals against granted applications, a bounded operation list, and the latest native process and control identities. Actions that save or overwrite files, send messages, run arbitrary commands, or change system settings are outside this preview's action protocol.

Desktop metadata and model output are untrusted. The model cannot grant access. Before dispatch, GroundPilot checks the current application identity, target state, foreground window, and recent human input. For a Notepad write, the observed editor must be a writable blank unsaved document. A fresh observation must satisfy the postcondition before the agent can continue.

Ctrl+Shift+F12 and Stop and revoke cancel pending dispatch and revoke consent. A Windows UI Automation call already accepted by the operating system may finish. The preview relies on the integrity of the local Windows installation and the configured loopback Ollama server.

Report vulnerabilities privately to the repository owner with the affected commit and a minimal safe description. Keep credentials and private desktop content out of reports.

For earlier releases, see the [legacy security documentation](https://github.com/CatSu-OSM/GroundPilot/blob/legacy-csharp/SECURITY.md).
