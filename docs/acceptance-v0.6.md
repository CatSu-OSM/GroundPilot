# Adaptive preview · v0.6.0-preview.1

Partial acceptance. Started from verified e0485e6 (126 checks). Windows x64, one display. See [procedures](TESTING.md). Percentiles below use nearest rank. Five warm observations make p95 the maximum, not a reliable tail estimate.

## Human trial

The user tested the verified v0.5 baseline using real speech, reported Calculator 1/5 and clearButton for four plus five, confirmed twelve plus seven replaced the pending plan and heard the instruction to review the action. Closing was silent as expected. No claim of human-approved execution, measured audio timing or human testing on the new binary. No additional microphone recording was requested by the fixture.

## Desktop and model tests

Installed Notepad, disposable tabs, programmatic fixture approvals. A composed five-step write and two substitutions verified “green the kite” after 4610 ms. Plan construction 0.4 ms. First dispatch reported at 1052 ms. Dispatch p50/p95 434/505 ms and verification 254/256 ms. Separate run used the same initial task then local Qwen proposed a whole-span substitution in 11194 ms. The harness checked that the proposed result matched the test expectation before approving. Two operations verified “red the balloon” in 2170 ms. This exercised the provider, compiler, broker and worker directly. The interactive adapt path adds a fresh pre-approval comparison. The harness measured 500 ms host CPU and 83 MiB peak host working set in the second task trial, excluding workers and inference.

The same read-only document request alternated one-shot then resident six times per run. Times in ms include IPC and inspection. No standalone startup subtraction.

| Run | Worker | First | Remaining p50 | Remaining p95 |
|---|---|---:|---:|---:|
| 1 | One-shot |452.6|487.6|507.0|
| 1 | Resident |438.4|145.7|152.2|
| 2 | One-shot |436.7|423.6|431.5|
| 2 | Resident |396.9|134.0|146.5|

## Synthetic speech and vision

Identical SAPI “Calculate twelve plus seven” PCM, one CLI then one resident call per pair, six pairs per mode. No fallback. Full clip via partial configuration measures decode only, not time to first streaming text.

| Backend | First ms | Warm p50 ms | Warm p95 ms |
|---|---:|---:|---:|
| Tiny CLI |250|246|327|
| Tiny resident |922|679|826|
| Small CLI |880|905|983|
| Small resident |1450|1111|1301|

All decodes conveyed 12 plus 7, with some variation in punctuation and wording. Bulk pipe reads did not reverse the native performance deficit. Keep the CLI default.

Offline qwen3-vl:4b-instruct on RX 6600 Vulkan, 37/37 layers offloaded, 8 GiB reported VRAM and 7.2 GiB available at discovery. Same synthetic panel, prompt, temperature zero, 2048 context and 16 token cap. All eight replies returned 4827. At 768 px first total 17548 ms included 8656 load and 8155 prompt evaluation. First 384 px request used an already loaded model and took 5492 ms including 5314 prompt evaluation. Repeat p50/p95 237/238 ms at 768 and 235/237 at 384. Prompt evaluation fell to 18–19 ms on repeats, consistent with caching. This cannot establish a resolution speedup or be compared directly to the 53 s v0.5 description. Only one model installed. No second model or GPU utilization sampling.

## Calculator regression and remaining gates

Four automated Calculator launches refused setup before the revised focus timing and diagnostics. Their exact cause was not isolated. On retry, a synthetic voice trial against installed Calculator inspected 53 controls and replaced 4 + 5 with 12 + 7 before approval. The replacement partial arrived at 1496 ms, final at 3263 ms (1523 ms tail), plan at 3685 ms. The fixture approved the task. Verified 19 in 4536 ms of execution and 8198 ms from replacement audio start. Synthetic Stop revoked the subsequent typed task at 2050 ms (1449 ms tail). One success does not prove focus reliability.

140 core checks include ambiguous replacements, invalid model data, stale and password targets, denied speech, approvals and late results. Recovery remains limited to bounded read retries, already satisfied steps, fresh validation and explicit replanning. Unexpected dialogs or unverifiable effects halt execution. No unattended navigation recovery was demonstrated. Dynamic model edits cover disposable Notepad only. Calculator and Explorer retain bounded recipes. Explorer, emergency cancellation, physical takeover, hostile displays, sustained sessions, microphone disconnect, different speaking speeds, acoustic feedback, elevated windows, abnormal termination, mixed DPI, other visual models, process network tracing and concurrent load need further testing. See [prior evidence](acceptance-v0.5.md) for earlier findings only.
