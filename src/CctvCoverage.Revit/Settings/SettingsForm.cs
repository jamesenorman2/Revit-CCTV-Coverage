using System.Windows.Forms;
using CctvCoverage.Core.Coverage;
using CctvCoverage.Core.Optics;
using CctvCoverage.Core.Standards;

namespace CctvCoverage.Revit.Settings;

/// <summary>Plain WinForms dialog for <see cref="CoverageSettings"/>. Built in code (no designer file).</summary>
public sealed class SettingsForm : Form
{
    private readonly NumericUpDown _targetHeight = Number(0, 5, 2, 0.1m);
    private readonly NumericUpDown _maxRange = Number(1, 500, 0, 5m);
    private readonly NumericUpDown _rayStep = Number(0.1m, 5, 1, 0.1m);
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly CheckBox _doors = new() { Text = "Closed doors block view", AutoSize = true };
    private readonly CheckBox _glazing = new() { Text = "Glazing / curtain walls block view", AutoSize = true };
    private readonly Dictionary<DoriLevel, CheckBox> _levels = new();

    public CoverageSettings Result { get; private set; }

    public SettingsForm(CoverageSettings current)
    {
        Result = current;
        Text = "CCTV Coverage Settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _mode.Items.AddRange(new object[] { "Required level only (one wedge per camera)", "All DORI bands" });
        _mode.SelectedIndex = current.DrawMode == CoverageDrawMode.AllBands ? 1 : 0;
        _targetHeight.Value = (decimal)current.TargetHeight;
        _maxRange.Value = (decimal)Math.Clamp(current.MaxRange, 1, 500);
        _rayStep.Value = (decimal)Math.Clamp(Lens.RadToDeg(current.RayStepRadians), 0.1, 5);
        _doors.Checked = current.DoorsBlockView;
        _glazing.Checked = current.GlazingBlocksView;

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(12), Dock = DockStyle.Fill };
        void Row(string label, Control c)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) });
            grid.Controls.Add(c);
        }

        Row("Draw mode", _mode);
        Row("Target height (m)", _targetHeight);
        Row("Maximum range (m)", _maxRange);
        Row("Ray step (°)", _rayStep);
        Row("", _doors);
        Row("", _glazing);

        var levelsPanel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown };
        foreach (var level in DoriLevels.MostDemandingFirst)
        {
            var cb = new CheckBox
            {
                Text = $"{level} ({DoriLevels.RequiredPixelsPerMetre(level)} px/m)",
                AutoSize = true,
                Checked = current.LevelsToDraw.Contains(level),
            };
            _levels[level] = cb;
            levelsPanel.Controls.Add(cb);
        }
        Row("Bands (all-bands mode)", levelsPanel);

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        grid.Controls.Add(new Label());
        grid.Controls.Add(buttons);

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.Add(grid);

        ok.Click += (_, _) =>
        {
            var levels = _levels.Where(kv => kv.Value.Checked).Select(kv => kv.Key).ToArray();
            Result = current with
            {
                DrawMode = _mode.SelectedIndex == 1 ? CoverageDrawMode.AllBands : CoverageDrawMode.RequiredLevelOnly,
                TargetHeight = (double)_targetHeight.Value,
                MaxRange = (double)_maxRange.Value,
                RayStepRadians = Lens.DegToRad((double)_rayStep.Value),
                DoorsBlockView = _doors.Checked,
                GlazingBlocksView = _glazing.Checked,
                LevelsToDraw = levels.Length > 0 ? levels : current.LevelsToDraw,
            };
        };
    }

    private static NumericUpDown Number(decimal min, decimal max, int decimals, decimal increment) => new()
    {
        Minimum = min,
        Maximum = max,
        DecimalPlaces = decimals,
        Increment = increment,
        Width = 100,
    };
}
