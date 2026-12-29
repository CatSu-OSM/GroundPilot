# Privacy

Observation and interaction each require consent in the GroundPilot window. The Rust preview reads accessibility metadata from selected Calculator and Notepad windows. It filters password controls, omits existing Notepad document contents and titles, and only shares a blank editor value or text it just wrote for the same task. It requests no microphone access and captures no screen images.

GroundPilot sends the user's objective, clarifications, scoped accessibility observations, and recent task progress to Ollama at `127.0.0.1:11434`. It checks that Ollama reports cloud disabled and that the chosen model is installed locally before sending task context. Ollama has its own process settings and may keep the model resident after a task.

The preview holds conversation history and grants in process memory. Stop revokes observation and interaction and cancels pending model work. Closing GroundPilot discards its in-memory history. Unsaved text entered in Notepad remains subject to Notepad's own session and recovery behavior.

For previous releases, see the [C# privacy documentation](https://github.com/CatSu-OSM/GroundPilot/blob/legacy-csharp/PRIVACY.md).
