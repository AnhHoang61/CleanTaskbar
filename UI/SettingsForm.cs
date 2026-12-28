using System.Drawing;
using CleanTaskbar.Models;
using CleanTaskbar.Services;

namespace CleanTaskbar.UI;

internal sealed class SettingsForm : Form
{
    private readonly CheckBox _chkEnabled;
    private readonly CheckBox _chkStartup;
    private readonly CheckBox _chkMaxEnabled;
    private readonly NumericUpDown _numRefresh;

    private readonly RuleControls _defaultRuleControls;
    private readonly RuleControls _maxRuleControls;

    private readonly Action<AppConfig, bool> _onApply;

    public SettingsForm(AppConfig currentConfig, bool startupEnabled, Action<AppConfig, bool> onApply)
    {
        _onApply = onApply;

        Text = "CleanTaskbar - Cài đặt";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(460, 470);
        Font = new Font("Segoe UI", 9.5f);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 1,
            RowCount = 5
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // General options
        var grpGeneral = new GroupBox
        {
            Text = "Chung",
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10)
        };
        var generalLayout = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true
        };
        _chkEnabled = new CheckBox
        {
            Text = "Bật CleanTaskbar",
            Checked = currentConfig.Enabled,
            AutoSize = true
        };
        _chkStartup = new CheckBox
        {
            Text = "Khởi động cùng Windows",
            Checked = startupEnabled,
            AutoSize = true
        };

        var refreshRow = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            AutoSize = true,
            Margin = new Padding(0, 4, 0, 0)
        };
        refreshRow.Controls.Add(new Label
        {
            Text = "Chu kỳ giữ hiệu ứng (ms):",
            AutoSize = true,
            Margin = new Padding(0, 5, 6, 0)
        });
        _numRefresh = new NumericUpDown
        {
            Minimum = 100,
            Maximum = 5000,
            Increment = 50,
            Value = Math.Clamp(currentConfig.RefreshIntervalMs, 100, 5000),
            Width = 80
        };
        refreshRow.Controls.Add(_numRefresh);

        generalLayout.Controls.Add(_chkEnabled);
        generalLayout.Controls.Add(_chkStartup);
        generalLayout.Controls.Add(refreshRow);
        grpGeneral.Controls.Add(generalLayout);

        // Default Desktop rule
        _defaultRuleControls = CreateRuleGroup("Mặc định (Desktop)", currentConfig.Default, out var grpDefault, toggleCheckBox: null);

        // Maximized rule
        _chkMaxEnabled = new CheckBox
        {
            Text = "Đổi kiểu Taskbar khi có cửa sổ phóng to (Maximize)",
            Checked = currentConfig.MaximizedWindow.Enabled,
            AutoSize = true
        };
        _maxRuleControls = CreateRuleGroup("Khi cửa sổ Maximize", currentConfig.MaximizedWindow.Rule, out var grpMax, _chkMaxEnabled);
        _chkMaxEnabled.CheckedChanged += (_, _) => _maxRuleControls.SetInputsEnabled(_chkMaxEnabled.Checked);
        _maxRuleControls.SetInputsEnabled(_chkMaxEnabled.Checked);

        // Buttons
        var btnRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(0, 8, 0, 0)
        };
        var btnClose = new Button { Text = "Đóng", Width = 88, Height = 30 };
        var btnSave = new Button { Text = "Lưu && Áp dụng", Width = 120, Height = 30 };
        btnClose.Click += (_, _) => Close();
        btnSave.Click += (_, _) => ApplyChanges();

        btnRow.Controls.Add(btnClose);
        btnRow.Controls.Add(btnSave);

        root.Controls.Add(grpGeneral);
        root.Controls.Add(grpDefault);
        root.Controls.Add(grpMax);
        root.Controls.Add(btnRow);

        Controls.Add(root);
    }

    private void ApplyChanges()
    {
        var cfg = new AppConfig
        {
            Enabled = _chkEnabled.Checked,
            RefreshIntervalMs = (int)_numRefresh.Value,
            Default = _defaultRuleControls.BuildRule(),
            MaximizedWindow = new DynamicRule
            {
                Enabled = _chkMaxEnabled.Checked,
                Rule = _maxRuleControls.BuildRule()
            }
        };

        _onApply(cfg, _chkStartup.Checked);
    }

    private RuleControls CreateRuleGroup(string title, TaskbarRule initialRule, out GroupBox group, CheckBox? toggleCheckBox)
    {
        group = new GroupBox
        {
            Text = title,
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10),
            Margin = new Padding(0, 8, 0, 0)
        };

        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            AutoSize = true
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));

        int row = 0;
        if (toggleCheckBox is not null)
        {
            panel.Controls.Add(toggleCheckBox, 0, row);
            panel.SetColumnSpan(toggleCheckBox, 3);
            row++;
        }

        panel.Controls.Add(new Label { Text = "Kiểu hiển thị:", AutoSize = true, Margin = new Padding(0, 6, 0, 0) }, 0, row);
        var cmbStyle = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill
        };
        cmbStyle.Items.AddRange(new object[]
        {
            new StyleItem(TaskbarStyle.Clear, "Trong suốt (Clear)"),
            new StyleItem(TaskbarStyle.Acrylic, "Mờ kính (Acrylic)"),
            new StyleItem(TaskbarStyle.Blur, "Mờ cổ điển (Blur)"),
            new StyleItem(TaskbarStyle.Opaque, "Màu đặc (Opaque)"),
            new StyleItem(TaskbarStyle.Normal, "Mặc định Windows")
        });
        for (int i = 0; i < cmbStyle.Items.Count; i++)
        {
            if (((StyleItem)cmbStyle.Items[i]!).Style == initialRule.Style)
            {
                cmbStyle.SelectedIndex = i;
                break;
            }
        }
        panel.Controls.Add(cmbStyle, 1, row);
        panel.SetColumnSpan(cmbStyle, 2);
        row++;

        var initialColor = initialRule.GetColor();
        var selectedRgb = Color.FromArgb(255, initialColor.R, initialColor.G, initialColor.B);

        panel.Controls.Add(new Label { Text = "Màu nền:", AutoSize = true, Margin = new Padding(0, 8, 0, 0) }, 0, row);
        var colorPreview = new Panel
        {
            Width = 80,
            Height = 24,
            BackColor = selectedRgb,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(3, 5, 3, 3)
        };
        var btnPickColor = new Button { Text = "Chọn màu...", Dock = DockStyle.Fill, Height = 26 };
        panel.Controls.Add(colorPreview, 1, row);
        panel.Controls.Add(btnPickColor, 2, row);
        row++;

        panel.Controls.Add(new Label { Text = "Độ đục (Alpha):", AutoSize = true, Margin = new Padding(0, 8, 0, 0) }, 0, row);
        var trkAlpha = new TrackBar
        {
            Minimum = 0,
            Maximum = 255,
            TickFrequency = 32,
            Value = initialColor.A,
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 32
        };
        var lblAlpha = new Label
        {
            Text = FormatAlpha(initialColor.A),
            AutoSize = true,
            Margin = new Padding(4, 8, 0, 0)
        };
        trkAlpha.ValueChanged += (_, _) => lblAlpha.Text = FormatAlpha(trkAlpha.Value);
        panel.Controls.Add(trkAlpha, 1, row);
        panel.Controls.Add(lblAlpha, 2, row);

        var controls = new RuleControls(cmbStyle, colorPreview, btnPickColor, trkAlpha, selectedRgb);
        btnPickColor.Click += (_, _) =>
        {
            using var dlg = new ColorDialog
            {
                FullOpen = true,
                Color = controls.SelectedRgb
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                controls.SelectedRgb = Color.FromArgb(255, dlg.Color.R, dlg.Color.G, dlg.Color.B);
                colorPreview.BackColor = controls.SelectedRgb;
            }
        };

        group.Controls.Add(panel);
        return controls;
    }

    private static string FormatAlpha(int alpha) => $"{alpha} ({Math.Round(alpha / 255.0 * 100)}%)";

    private sealed record StyleItem(TaskbarStyle Style, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed class RuleControls
    {
        private readonly ComboBox _cmbStyle;
        private readonly Panel _colorPreview;
        private readonly Button _btnPickColor;
        private readonly TrackBar _trkAlpha;

        public Color SelectedRgb { get; set; }

        public RuleControls(ComboBox cmbStyle, Panel colorPreview, Button btnPickColor, TrackBar trkAlpha, Color selectedRgb)
        {
            _cmbStyle = cmbStyle;
            _colorPreview = colorPreview;
            _btnPickColor = btnPickColor;
            _trkAlpha = trkAlpha;
            SelectedRgb = selectedRgb;
        }

        public void SetInputsEnabled(bool enabled)
        {
            _cmbStyle.Enabled = enabled;
            _colorPreview.Enabled = enabled;
            _btnPickColor.Enabled = enabled;
            _trkAlpha.Enabled = enabled;
        }

        public TaskbarRule BuildRule()
        {
            var style = (_cmbStyle.SelectedItem as StyleItem)?.Style ?? TaskbarStyle.Clear;
            var rule = new TaskbarRule { Style = style };
            rule.SetColor(Color.FromArgb(_trkAlpha.Value, SelectedRgb.R, SelectedRgb.G, SelectedRgb.B));
            return rule;
        }
    }
}
