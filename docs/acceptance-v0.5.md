# Voice collaboration acceptance · 0.5.0-preview.1

**Preview, partial acceptance.** Windows x64, one 1920×1080 screen, nine enumerated input devices, two Microsoft desktop voices. Baseline ddd8205 built and passed 97 checks. The preview passed 126 local core checks. See [reproduction steps](TESTING.md). Measurements below are individual observations on this desktop, with separate trials for integration, speech and safety. They are neither averages nor production bounds.

## Input and speech

The only real microphone test was a consented, visible ten-second level test with the Windows default selected. First frame arrived 58.4 ms after requesting capture. 498 blocks of 20 ms arrived, peak absolute PCM value 19209. The test closed at 10024 ms. No recording was saved or decoded. This measures startup, not sound propagation. Human command recognition remains untested.

All recognition tests used locally synthesized English speech. SAPI rendered mono PCM in memory. The streaming fixture paced it in 20 ms frames into the same segmentation and recognizer as the panel. The long sentence produced three partials at 1653, 2699 and 3885 ms. The final at 5606 ms was “Please help me understand what is visible on this computer screen right now.”

The Windows provider submitted an asynchronous plain-text response in 99.0 ms. Cancellation after 600 ms returned from purge and cleanup in 122.2 ms. This tests software playback only. Audible onset, acoustic stop, intelligibility and human hearing were not measured. The controller test injected a phrase during playback and saw zero decodes. Simulated mute rejected further frames and a late recognition result. Live speaker echo and physical device removal still require testing. Interrupt replies using Hold to talk. The 300 ms guard can hide a spoken stop. An early fixture clipped Stop to “up” before the guard finished. The panel now waits before starting a new hold.

## Supervised application trials

The harness launched installed Windows applications, granted the test permissions and clicked the visible approval button programmatically. Spoken input never supplied an approval. Times are milliseconds relative to the beginning of the relevant synthetic utterance. End of speech is approximated by the last input block with peak above 300. Plan time includes re-observation. The first dispatch column is relative to entry into the execution loop, including the approval callback. Adding the two gives approximately 4.7 s and 5.3 s from speech start to first dispatch.

| Objective | VAD | First partial | Final | End to final | Plan shown | First dispatch | Verified from speech start |
|---|---:|---:|---:|---:|---:|---:|---:|
| Write hello in Notepad | 165 | 1506 | 2941 | 1521 | 3509 | 1165 | 5204 |
| Calculate 12 + 7 | 218 | 1518 | 3348 | 1608 | 3802 | 1490 | 11275 |

- The Notepad partial began with “Right”. Final decoding corrected it to “Write”. The disposable editor value was independently verified as hello. No save was requested.
- In Calculator the initial 4 + 5 approval was cancelled on new speech. The replacement plan took 0.1 ms to construct. One new bounded-task approval covered the six steps. Clear was already satisfied. Five button dispatches produced verified 19. A previous launch timed out safely until the new target was brought to the foreground on retry.
- “What can you see?” produced read-only reports of 60 controls in Notepad and 53 in Calculator. Each session then switched to a pending typed objective. Spoken Stop revoked the grant at about 2091 and 2070 ms from audio start respectively, about 1489 ms after the last loud frame. Speech onset had already requested a pause. Use the independent stop for urgent intervention.
- Tests rejected partial and low-confidence goals, yes, approve and unsupported instructions. Existing synthetic scope, expiry, changed approval and verification tests still pass. No elevated or personal account interaction was attempted. Spoken file search was classified, with no new end-to-end Explorer voice trial.

## Provider choice and load

Compared Tiny English with Small English q5_1 in the same local whisper.cpp CPU CLI. Tiny took about 219–807 ms per complete clip but misread Write and duplicated file-search words. Small took about 865–1031 ms and classified all eight short clips correctly. Tiny therefore supplies provisional text only. The bundled Small rerun with sampling took 949–1139 ms per clip. Parsing took 8.465 ms cold and 0.059–0.599 ms warm. The CLI path has no calibrated confidence. Repeated snapshots incur startup overhead. These results say little about accents, noise or general word error rate.

The instrumented eight-clip run sampled the fixture and matching CLI processes roughly every 30 ms. Combined peak sampled working set was 394 MiB. Over 8.69 s the host used 3.72 CPU seconds and eight children accumulated at least 34.64 CPU seconds from last available samples. Host time includes rendering and sampling. CPU inference was forced with six threads. GPU utilization, system audio services, UIA and whole-system load were not profiled. Ordinary spoken commands did not call the vision model.

The Windows CLI offers a pinned MIT distribution, local pipes and per-process cancellation. Vosk was considered for continuous decoding and faster-whisper for a resident worker. Neither alternative was benchmarked. The chosen route avoids an additional managed binding or Python worker. SAPI provides selectable local installed voices and purge without redistributing voice weights. Piper would require a separate engine and voice license review. See [notices](../THIRD_PARTY_NOTICES.md).

## Desktop regression and open gates

Capture exclusion was rejected on a practice window. The portable worker returned 21 controls. OCR and separate local Qwen vision both read 4827. Vision took 53432 ms and mischaracterized a nearby control, so its report remains advisory. Guidance, pending edit cancellation and a newly approved text/check sequence passed. One run stopped at Ctrl+A on a changed input, focus or hit test. Another verified the keyboard and pointer sequence including drag, then stopped before the takeover test. An isolated retry also encountered a guard refusal. The subsequent isolated test passed without relaxing guards.

Simulated takeover during drag returned in 5 ms with no buttons or modifiers held. The simulated emergency hotkey message stopped the second drag in 88 ms with no button held and cleared capture. Lost focus and stale edit were rejected. Worker crash, cancellation, forced timeout at 654 ms and recovery in 493 ms were exercised. These are message and injected-input tests. No physical key or mouse takeover was measured.

The detector processed 100000 silent frames (2000 seconds of audio accelerated in memory) and rejected an overlong segment. Full-session soak, mixed DPI, multiple displays, elevated targets, forced process death with held input, live conversational correction, physical mute and disconnect recovery, multilingual accuracy and acoustic feedback remain open. No guarantee is made that an already dispatched action can be recalled.
