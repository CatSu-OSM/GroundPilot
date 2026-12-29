# GroundPilot usability preview

The Assistant tab has one objective field, a run button, session status, a short progress and outcome message, and access to voice, approvals and application permissions. Capture tuning, developer fixtures, model settings, previews and diagnostic history are in Advanced.

Setup discovers already installed Ollama models and offers built-in offline controls. It remembers the preferred model, observation scope, Observe or Supervised default, and emergency shortcut. It also offers local vision explicitly and enables local OCR when Tesseract is available. These choices do not create application grants or start the microphone. Desktop capture needs a fresh user action each time. Hold to talk in the floating assistant enables voice for one turn.

## Task-level authorization

For a calculation with a known expected integer, GroundPilot can show one review after the source and destination have been identified. The review names the original objective, the two separately granted windows, the permitted activation, arithmetic, readback and blank-document write, the integer to transfer, and the action and time limits. The approval expires after at most 60 seconds. It cannot launch another app, switch to a third window, save or export files, write to an occupied document, or reuse a dispatched operation. Each action still passes the supervised permission broker and UI Automation preconditions. A changed scope, lost identity, revocation, interruption, occupied destination or unverifiable result stops the task. If activating the verified Notepad window shows a different tab, GroundPilot names the approved disposable tab and waits for the user to select it within the original deadline. It re-observes the title before writing and retains the verified calculation. Resolve the issue and explicitly review a fresh task. An uncertain write is never retried automatically.

Keep **Advanced → Review the calculation transfer as one task** checked for the bounded workflow. Clear it to compare against existing reviews. A request to put the answer in “my document,” or a request matching multiple eligible windows, opens a destination question before task approval. Choosing a document keeps the original calculation and asks no new app permission. The selected document must already be authorized. Answers never extend the authorized apps or operations.

## Live evidence

- The first bounded run independently verified Calculator and Notepad under one task approval. The report recorded one review click, zero destination questions and manual window selections, 3.731 s to first dispatch and 13.565 s total.
- The first clarification run asked one question and resumed under one approval. It stopped on the accessible Calculator expression `20 Minus (`. Operation verification now recognizes the spoken label and the symbol while checking the expected operand and display.
- The next clarification run passed the arithmetic and stopped on `Untitled - Notepad` before writing. The corrected build waits for the approved tab and re-observes its identity. The subsequent live run asked one destination question, retained the objective, and independently verified Notepad under the original single task approval.

## Usability acceptance

1. Use Setup and select Supervised. Grant observation, authorize one Standard Calculator and a disposable Notepad document. Leave **Review standard Calculator steps together** off to compare against per-operation supervision. Enable it only for the separate grouped comparison. Scope changes or revocation still end the relevant authority.
2. With the Calculator and disposable tab available, type or say **Calculate twelve plus seven and put the answer into Notepad.** For the bounded run, review the single task prompt. Confirm that Calculator independently reports 19 and that GroundPilot independently reads 19 from the disposable Notepad editor.
3. Use a fresh disposable tab and run **Calculate twenty minus three, then put the answer into my document.** Choose the intended authorized disposable document in the clarification. Verify that the same calculation continues and the selected document contains 17. Try cancelling the clarification and confirm that nothing is written.
4. Repeat against v0.9.0-preview.1 and against this build with task review off. Use the same initial foreground window and the same Calculator and Notepad state. Record setup seconds, user clicks (including all approvals and manual selections), approvals, manual window selections, clarification questions, command-to-first-dispatch time, total time and independently verified outcome. Exclude interrupted or failed runs from the success numerator and report all attempts. The Advanced activity stream includes approval prompts, destination questions, measured review-control mouse presses, manual window picker changes during the objective, time to first dispatch, total time and verification status. The click counter excludes setup, speech, keyboard input and Windows actions outside these GroundPilot controls. Set `GROUNDPILOT_USABILITY_REPORT` to a local absolute log path before starting a test build to record those aggregates without document contents or window titles.

| Live workflow | Approval prompts | Destination questions | Measured review clicks | Manual window selections during the task | First dispatch | Elapsed | Independent outcome |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| Bounded 12 + 7 | 1 | 0 | 1 | 0 | 3.731 s | 13.565 s | Verified Calculator and Notepad result 19 |
| Bounded 20 − 3, ambiguous destination | 1 | 1 | 3 | 0 | 4.996 s | 16.089 s | Verified Calculator and Notepad result 17 after selecting the destination |
| Individual review 12 + 7, first attempt | 1 | 0 | 1 | 0 | 2.147 s | 2.815 s | Stopped during Calculator activation |
| Individual review 12 + 7, retry | 8 | 1 | 8 | 0 | 2.105 s | 44.957 s | Calculator verified 19. Notepad opened on Untitled. The approved tab did not become active, and no write was verified. |

The participant ended testing after the second individual-review attempt. Its elapsed time is time to stop. A completed baseline and comparative speedup remain unmeasured. All click and window-selection counts refer to the instrumented in-app controls after the objective was submitted. Initial setup and grants are excluded.

The bounded route and the existing grouped route keep canonical broker and UI Automation validation for each operation. The destination clarification makes no new grant. Balanced and Autonomous execution, authorization of new apps during an objective, and broader automatic recovery remain outside this work.
