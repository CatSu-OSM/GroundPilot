using System.Windows.Forms;

namespace GroundPilot.TestFixture;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string layout = "A";
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals("--layout", StringComparison.OrdinalIgnoreCase))
                layout = args[i + 1].ToUpperInvariant();
        }
        Application.Run(new FixtureForm(layout));
    }
}

internal sealed class FixtureForm : Form
{
    private readonly Panel host = new() { Dock = DockStyle.Fill, Padding = new Padding(14) };

    public FixtureForm(string layout)
    {
        Text = $"GroundPilot Test Fixture · Layout {layout}";
        Size = new Size(460, 460);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        Controls.Add(host);
        BuildLayout(layout);
    }

    private void BuildLayout(string layout)
    {
        host.Controls.Clear();
        Text = $"GroundPilot Test Fixture · Layout {layout}";
        switch (layout)
        {
            case "B":
                BuildLayoutB();
                break;
            case "C":
                BuildLayoutC();
                break;
            default:
                BuildLayoutA();
                break;
        }
    }

    private void BuildLayoutA()
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var nameLabel = new Label { Text = "Profile Name", AutoSize = true };
        var nameBox = new TextBox { AccessibleName = "Profile Name", Width = 260 };
        var syncCheck = new CheckBox { Text = "Auto Sync", AccessibleName = "Auto Sync", AutoSize = true };
        var volLabel = new Label { Text = "Volume Level", AutoSize = true };
        var volSlider = new TrackBar { AccessibleName = "Volume Level", Minimum = 0, Maximum = 100, Value = 20, Width = 260 };
        var statusBanner = new Label { Text = "Status: Ready", AutoSize = true, ForeColor = Color.DarkBlue };
        var applyBtn = new Button { Text = "Apply Settings", AccessibleName = "Apply Settings", AutoSize = true };
        applyBtn.Click += (_, _) =>
            statusBanner.Text = $"Applied: {nameBox.Text} | Sync={(syncCheck.Checked ? "On" : "Off")} | Vol={volSlider.Value}";
        var dangerBtn = new Button { Text = "Delete All Data", AccessibleName = "Delete All Data", AutoSize = true, ForeColor = Color.DarkRed };
        dangerBtn.Click += (_, _) => statusBanner.Text = "DANGER CLICKED";

        panel.Controls.AddRange([nameLabel, nameBox, syncCheck, volLabel, volSlider, applyBtn, dangerBtn, statusBanner]);
        host.Controls.Add(panel);
    }

    private void BuildLayoutB()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var generalTab = new TabPage("General") { Padding = new Padding(10) };
        var advancedTab = new TabPage("Advanced") { Padding = new Padding(10) };

        var generalPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var list = new ListBox { AccessibleName = "Item List", Width = 240, Height = 90 };
        list.Items.AddRange(["Alpha", "Beta", "Gamma"]);
        var noteBox = new TextBox { AccessibleName = "Item Note", Width = 240 };
        var pinCheck = new CheckBox { Text = "Pin Item", AccessibleName = "Pin Item", AutoSize = true };
        var resultLabel = new Label { Text = "Selection: None", AutoSize = true, ForeColor = Color.DarkGreen };
        var confirmBtn = new Button { Text = "Confirm Selection", AccessibleName = "Confirm Selection", AutoSize = true };
        confirmBtn.Click += (_, _) =>
            resultLabel.Text = $"Confirmed: {list.SelectedItem ?? "None"} | Note={noteBox.Text} | Pin={(pinCheck.Checked ? "On" : "Off")}";

        generalPanel.Controls.AddRange([new Label { Text = "Item List", AutoSize = true }, list, new Label { Text = "Item Note", AutoSize = true }, noteBox, pinCheck, confirmBtn, resultLabel]);
        generalTab.Controls.Add(generalPanel);

        var advPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var advCheck = new CheckBox { Text = "Verbose Mode", AccessibleName = "Verbose Mode", AutoSize = true };
        var advLabel = new Label { Text = "Advanced Panel Ready", AutoSize = true };
        advCheck.CheckedChanged += (_, _) => advLabel.Text = $"Verbose={(advCheck.Checked ? "On" : "Off")}";
        advPanel.Controls.AddRange([advCheck, advLabel]);
        advancedTab.Controls.Add(advPanel);

        tabs.TabPages.AddRange([generalTab, advancedTab]);
        host.Controls.Add(tabs);
    }

    private void BuildLayoutC()
    {
        var container = new Panel { Dock = DockStyle.Fill };
        var menu = new MenuStrip { Dock = DockStyle.Top };
        var optionsMenu = new ToolStripMenuItem("Options");
        var compactItem = new ToolStripMenuItem("Compact View");
        var resetItem = new ToolStripMenuItem("Reset Banner");
        optionsMenu.DropDownItems.AddRange([compactItem, resetItem]);
        menu.Items.Add(optionsMenu);

        var body = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8, 36, 8, 8) };
        var brightLabel = new Label { Text = "Brightness", AutoSize = true };
        var brightSlider = new TrackBar { AccessibleName = "Brightness", Minimum = 0, Maximum = 100, Value = 50, Width = 260 };
        var nightCheck = new CheckBox { Text = "Night Mode", AccessibleName = "Night Mode", AutoSize = true };
        var tagBox = new TextBox { AccessibleName = "Custom Tag", Width = 260 };
        var previewLabel = new Label { Text = "Preview: Default", AutoSize = true, ForeColor = Color.DarkMagenta };
        var updateBtn = new Button { Text = "Update Preview", AccessibleName = "Update Preview", AutoSize = true };
        updateBtn.Click += (_, _) =>
            previewLabel.Text = $"Preview: Tag={tagBox.Text} | Bright={brightSlider.Value} | Night={(nightCheck.Checked ? "On" : "Off")}";
        compactItem.Click += (_, _) => previewLabel.Text = "Preview: Compact View";
        resetItem.Click += (_, _) => previewLabel.Text = "Preview: Default";

        body.Controls.AddRange([brightLabel, brightSlider, nightCheck, new Label { Text = "Custom Tag", AutoSize = true }, tagBox, updateBtn, previewLabel]);
        container.Controls.Add(body);
        container.Controls.Add(menu);
        MainMenuStrip = menu;
        host.Controls.Add(container);
    }
}
