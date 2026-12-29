using System.Text.Json;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed partial class PilotForm
{
    private sealed record Preferences(bool UseLocalModel, string Model, ObservationScope Scope, bool Follow, bool PreferF9,
        bool SupervisedDefault, bool LocalVision = false);
    private static readonly string PreferencesFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GroundPilot", "preferences.json");
    private readonly Label primaryFeedback = new()
    {
        AutoSize = true, MaximumSize = new(790, 0), UseMnemonic = false, Text = "Start observation to work with your desktop."
    };
    private bool preferF9;

    private void RegisterEmergencyStop()
    {
        if (hotkey) UnregisterHotKey(Handle, 7);
        Keys preferred = preferF9 ? Keys.F9 : Keys.F8;
        Keys fallback = preferF9 ? Keys.F8 : Keys.F9;
        hotkey = RegisterHotKey(Handle, 7, 0x4000 | 2 | 4, (uint)preferred);
        var actual = preferred;
        if (!hotkey)
        {
            hotkey = RegisterHotKey(Handle, 7, 0x4000 | 2 | 4, (uint)fallback);
            actual = fallback;
        }
        stopKey = hotkey ? $"Ctrl+Shift+{actual}" : "shortcut unavailable";
        emergencyButton.Text = "Stop capture and task  ·  " + stopKey;
        if (!hotkey) Log("Emergency shortcut unavailable. Supervised actions are disabled.");
    }

    private void InitializeSetup()
    {
        var preferences = ReadPreferences();
        if (preferences is null) { ShowSetup(); return; }
        ApplyPreferences(preferences);
    }

    private Preferences? ReadPreferences()
    {
        try
        {
            if (!File.Exists(PreferencesFile)) return null;
            var settings = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PreferencesFile));
            return settings is { Model.Length: <= 200 } && Enum.IsDefined(settings.Scope) ? settings : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log("Saved preferences could not be opened.");
            return null;
        }
    }

    private void ApplyPreferences(Preferences settings)
    {
        scopePicker.SelectedIndex = (int)settings.Scope;
        followActive.Checked = settings.Follow;
        provider.SelectedIndex = settings.UseLocalModel ? 1 : 0;
        if (settings.UseLocalModel) model.Text = settings.Model;
        visionEnabled.Checked = settings.UseLocalModel && settings.LocalVision;
        ocrEnabled.Checked = TesseractOcr.FindExecutable() != null;
        mode.SelectedIndex = settings.SupervisedDefault ? (int)Mode.Supervised : (int)Mode.Observe;
        preferF9 = settings.PreferF9;
        RegisterEmergencyStop();
    }

    private void ShowSetup()
    {
        if (busy || consent) { Log("Stop the current session before changing setup."); return; }
        using var dialog = new Form { Text = "Set up GroundPilot", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(540, 503), MinimizeBox = false, MaximizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog };
        var contents = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), WrapContents = false,
            FlowDirection = FlowDirection.TopDown, AutoScroll = true };
        Label LabelFor(string value) => new() { AutoSize = true, MaximumSize = new(485, 0), Text = value };
        ComboBox Picker(params string[] choices)
        {
            var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 460 };
            picker.Items.AddRange(choices);
            picker.SelectedIndex = 0;
            return picker;
        }
        var local = Picker("Built-in offline controls");
        var observationScope = Picker("Entire desktop", "Selected window");
        observationScope.SelectedIndex = scopePicker.SelectedIndex == (int)ObservationScope.SelectedWindow &&
            File.Exists(PreferencesFile) ? 1 : 0;
        var authority = Picker("Observe · describe and suggest", "Supervised · ask before acting");
        authority.SelectedIndex = SelectedMode == Mode.Supervised ? 1 : 0;
        var emergency = Picker("Ctrl+Shift+F8", "Ctrl+Shift+F9");
        emergency.SelectedIndex = preferF9 ? 1 : 0;
        var modelStatus = LabelFor("Looking for installed local Ollama models…");
        var useVision = new CheckBox { Text = "Allow the selected local model to interpret active-window images",
            AutoSize = true, Enabled = false };
        local.SelectedIndexChanged += (_, _) =>
        {
            useVision.Enabled = local.SelectedIndex > 0;
            if (!useVision.Enabled) useVision.Checked = false;
        };
        var save = new Button { Text = "Save preferences", AutoSize = true, DialogResult = DialogResult.OK };
        var start = new Button { Text = "Save and grant desktop observation", AutoSize = true, DialogResult = DialogResult.Yes };
        observationScope.SelectedIndexChanged += (_, _) => start.Enabled = observationScope.SelectedIndex == 0;
        start.Enabled = observationScope.SelectedIndex == 0;
        var buttons = new FlowLayoutPanel { AutoSize = true, Width = 495 };
        buttons.Controls.AddRange([save, start]);
        contents.Controls.AddRange([
            LabelFor("Choose how GroundPilot should start."),
            LabelFor("Planning"), local, modelStatus, useVision,
            LabelFor("Default observation scope"), observationScope,
            LabelFor("Default authority"), authority,
            LabelFor("Emergency stop"), emergency,
            LabelFor("Voice is optional. Hold to talk on the floating assistant opens the microphone for that turn."),
            LabelFor("GroundPilot remembers these preferences. Capture, microphone use and application grants start fresh each session."),
            buttons
        ]);
        dialog.Controls.Add(contents);
        using var probe = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        dialog.Shown += async (_, _) =>
        {
            try
            {
                var names = await OllamaPlanner.InstalledModelsAsync(probe.Token);
                if (dialog.IsDisposed || probe.IsCancellationRequested) return;
                local.Items.AddRange(names);
                if (local.Items.Contains(model.Text)) local.SelectedItem = model.Text;
                useVision.Checked = useVision.Enabled && visionEnabled.Checked;
                modelStatus.Text = names.Length == 0 ? "No installed models found. Built-in controls are available."
                    : "Choose an installed model for optional local reasoning.";
            }
            catch (Exception) when (!dialog.IsDisposed)
            {
                modelStatus.Text = "The local Ollama service is unavailable. Built-in controls are available.";
            }
            catch (Exception) when (dialog.IsDisposed) { }
        };

        var answer = dialog.ShowDialog(this);
        probe.Cancel();
        if (answer is not (DialogResult.OK or DialogResult.Yes)) return;
        var preferences = new Preferences(local.SelectedIndex > 0, local.SelectedIndex > 0 ? (string)local.SelectedItem! : "",
            observationScope.SelectedIndex == 0 ? ObservationScope.EntireDesktop : ObservationScope.SelectedWindow,
            Follow: true, PreferF9: emergency.SelectedIndex == 1, SupervisedDefault: authority.SelectedIndex == 1,
            LocalVision: useVision.Enabled && useVision.Checked);
        ApplyPreferences(preferences);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PreferencesFile)!);
            string staging = PreferencesFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(staging, JsonSerializer.Serialize(preferences));
                File.Move(staging, PreferencesFile, overwrite: true);
            }
            finally { if (File.Exists(staging)) File.Delete(staging); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log("Preferences could not be saved. Choices still apply for this session.");
        }
        if (answer == DialogResult.Yes) StartCapture();
    }
}
