using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed partial class PilotForm
{
    private readonly IAudioCaptureProvider? voiceInput;
    private int turn;
    private bool assigning;
    private long lastAnnouncement;
    internal PilotForm(IAudioCaptureProvider input):this()=>voiceInput=input;

    private void InstructionChanged()
    {
        if(assigning) return;
        turn++;
        indicator?.Voice.Discard();
        Correct();
    }
    private void ConnectVoice(CaptureIndicator panel)
    {
        var audio=panel.Voice;
        audio.Revoked+=()=>turn++;
        audio.HeardSpeech+=()=>{
            turn++;
            Correct(); // preparation only, never dispatch a partial hypothesis
        };
        audio.Partial+=text=>{
            nextInspection=default;
            // A hint about the existing scope only. No planning or permission changes.
            AppKind? expected=text.TrimStart().ToLowerInvariant() switch {
                string t when t.StartsWith("calculate ")=>AppKind.Calculator,
                string t when t.StartsWith("find ")=>AppKind.Explorer,
                string t when t.StartsWith("write ") || t.StartsWith("type ")=>AppKind.Notepad,
                _=>null };
            if(expected!=null) panel.Feedback(grant?.App==expected
                ? $"Listening for a {expected} request…"
                : $"{expected} is outside the current scope.");
        };
        audio.Final+=transcript=>HandleSpeech(panel,transcript);
        audio.Cleared+=()=>{
            task.Clear();
            panel.Objective("");
            events.Clear(); history.Clear();
            panel.Feedback("Voice text cleared.");
        };
    }
    private async void HandleSpeech(CaptureIndicator panel,Transcript transcript)
    {
        if(!consent || panel!=indicator || !transcript.Final) return;
        var command=VoiceCommands.Parse(transcript);
        if(command.Intent==VoiceIntent.Stop) { Stop(); return; }
        if(command.Intent==VoiceIntent.Mute) { panel.Voice.Mute(); return; }
        if (IsMultiWindow && transcript.Confidence is not < 0.65 && transcript.Text.Length <= 240 &&
            !transcript.Text.Any(char.IsControl) &&
            (DesktopObjective.Parse(transcript.Text) != null || CalculationTransfer.Parse(transcript.Text) != null))
        {
            var generation = turn;
            var lifetime = session.Token;
            try
            {
                while (busy && generation == turn) await Task.Delay(20, lifetime);
                if (generation == turn && !lifetime.IsCancellationRequested)
                    await TryDesktopObjectiveAsync(transcript.Text);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            return;
        }
        if (Selected is not { } window) return;
        // Questions and "what do you see" are answered read-only from the current perception;
        // they are not permission to act and do not cancel a running task.
        if(command.Intent is VoiceIntent.Explain or VoiceIntent.Inspect)
        {
            UpdateUnified();
            string answer = unifiedState is { } state ? UnifiedPerception.Describe(state)
                : observation is { } obs ? $"I see {obs.Targets.Length} controls in {obs.Title}." : "No fresh observation yet.";
            Log("Report: " + answer);
            return;
        }
        Correct();
        int current=++turn;
        var token=session.Token;
        try
        {
            while(busy && current==turn) await Task.Delay(20,token);
            if(current!=turn || token.IsCancellationRequested || indicator!=panel) return;
            if(command.Intent==VoiceIntent.Pause)
            {
                phase=OperatorState.Paused;
                panel.Feedback("Paused. Replan requires a new approval.");
                panel.Voice.Say("Paused.");
                return;
            }
            string goal=command.Intent switch {
                VoiceIntent.Reset=>"",
                VoiceIntent.Resume=>task.Text,
                _=>command.Text };
            assigning=true;
            try { task.Text=goal; panel.Objective(goal); }
            finally { assigning=false; }
            bool allowFreeformDynamic = command.Intent == VoiceIntent.Review && goal.Length > 0 &&
                SelectedMode == Mode.Supervised && dynamicSession != null && provider.SelectedIndex == 1;
            if ((command.Intent is VoiceIntent.Review or VoiceIntent.Reset || goal.Length == 0) && !allowFreeformDynamic)
            {
                panel.Feedback("Review or correct the transcript. No action taken.");
                panel.Voice.Say("Please review the instruction.");
                return;
            }
            if(command.Intent==VoiceIntent.Goal && (SelectedMode!=Mode.Supervised ||
                (dynamicSession==null && grant?.App!=(goal.StartsWith("Write ",StringComparison.Ordinal) ? AppKind.Notepad :
                    goal.StartsWith("Find ",StringComparison.Ordinal) ? AppKind.Explorer : AppKind.Calculator))))
                throw new UnauthorizedAccessException("Choose the matching application and grant access in Main.");
            if(command.Intent==VoiceIntent.DynamicGoal && (SelectedMode!=Mode.Supervised || dynamicSession==null))
                throw new UnauthorizedAccessException("Authorize a window profile in Supervised mode for dynamic voice tasks.");
            if(command.Intent==VoiceIntent.Guide && SelectedMode is not (Mode.Guide or Mode.Copilot))
                throw new UnauthorizedAccessException("Switch to Guide for visual directions.");
            if(Desktop.Foreground==Handle.ToInt64() || Desktop.Foreground==panel.Handle.ToInt64()) Desktop.RestoreFocus(window);
            if(!Desktop.IsCurrent(window)) throw new InvalidOperationException("Return to the selected application.");
            phase=OperatorState.Observing;
            var fresh=await Desktop.ObserveAsync(window,token);
            if(token.IsCancellationRequested || turn!=current || busy || panel!=indicator) return;
            observation=fresh;
            await PlanAsync(true);
        }
        catch(OperationCanceledException) { }
        catch(Exception ex)
        {
            if(current==turn && !token.IsCancellationRequested) { phase=OperatorState.Failed; Log("Stopped: "+ex.Message); }
        }
    }

    private void VoiceFeedback(string message)
    {
        if(indicator is not { } panel || !consent) return;
        string? response=message switch
        {
            "Guidance displayed."=>"Look for the blue outline.",
            "Declined."=>"Declined.",
            _ when message.StartsWith("Report: ")=>message[8..],
            _ when message.StartsWith("Visible text: ")=>message[14..],
            _ when message.StartsWith("No current OCR")=>"Enable local OCR and return to the target.",
            _ when message.StartsWith("Stopped: ")=>"Stopped. "+message[9..],
            _ when message.StartsWith("Verified ")=>"Completed. "+message.Split('·')[0],
            _ when message.StartsWith("Completed:")=>"Completed. "+message[10..].Split('(')[0].Trim(),
            _ when message.StartsWith("Incomplete:")=>"Incomplete. "+message[11..],
            _ when message.StartsWith("Visual grounding (verified)")=>"Visual target verified.",
            _ when message.StartsWith("Visual grounding (")=>"Visual target was not verified.",
            _ when message.Contains("User took control")=>"Paused for you.",
            _ when message.Contains("verified · dispatch") && Environment.TickCount64-lastAnnouncement>6000 =>
                "Step verified.",
            _=>null
        };
        if(response!=null) { lastAnnouncement=Environment.TickCount64; panel.Voice.Say(response); }
    }
}
