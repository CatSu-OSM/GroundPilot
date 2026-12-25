# Security

GroundPilot runs with ordinary user privileges. Never run it elevated. Select only a window you intend to share and inspect every confirmation. The action broker only permits modeled actions with a matching fresh observed target. Copilot requires per-action confirmation; Observe forbids guidance and actions; Guide permits highlighting only. The global stop cancels capture and pending work. In-flight OS calls may finish, and input detection has a non-atomic race; do not use this preview for consequential actions or protected interfaces.

The broker cannot reliably infer external side effects of a button such as Send, Purchase or Delete. Do not approve such actions in this preview. A future release must classify these independently and block or require specialized permissions. No developer-controlled remote service or shell execution exists.

OCR and model vision enrich observations. Only the semantic proposal path can enter the permission broker for an action. Vision responses can describe pixels and annotate an in-frame preview region, and their schema rejects action fields. All visible text and model output are untrusted. Ollama uses a fixed loopback endpoint, with redirects and proxies disabled, and must report cloud disabled and the selected model installed locally before processing. A vision request also checks reported vision capability. GroundPilot relies on Windows for protected capture and input restrictions.

Report vulnerabilities privately to the repository owner rather than posting exploitable details publicly. Include affected version and minimal safe reproduction. Do not include credentials or screenshots of sensitive data.
