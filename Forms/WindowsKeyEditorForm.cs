using System.Drawing;
using System.Windows.Forms;
using DellBiosTool.Core;

namespace DellBiosTool.Forms;

public sealed class WindowsKeyEditorForm : Form
{
    private readonly byte[] _data;
    private MsdmKeyHit? _hit;

    // Controls
    private TextBox _txtCurrentKey = null!;
    private TextBox _txtNewKey = null!;
    private Label _lblInfo = null!;
    private Label _lblStatus = null!;
    private Button _btnScan = null!;
    private Button _btnPatch = null!;
    private Button _btnClose = null!;

    public bool WasPatched { get; private set; }

    public WindowsKeyEditorForm(byte[] data)
    {
        _data = data;
        InitializeComponent();
        ApplyDarkTheme();
        ScanForKey();
    }

    private void InitializeComponent()
    {
        Text = "Windows Embedded Key Editor (MSDM)";
        Size = new Size(560, 340);
        MinimumSize = new Size(480, 320);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;

        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            RowCount = 7,
            ColumnCount = 2,
            AutoSize = false
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // row 0: info
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // row 1: current key label + box
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // row 2: new key label + box
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // row 3: hint
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // row 4: spacer
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // row 5: buttons
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));  // row 6: status

        // Row 0: info banner
        _lblInfo = new Label
        {
            Text = "Reads the OEM Windows product key embedded in the BIOS (MSDM ACPI table).",
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 28,
            ForeColor = Color.FromArgb(150, 150, 150),
            Margin = new Padding(0, 0, 0, 8)
        };
        panel.Controls.Add(_lblInfo, 0, 0);
        panel.SetColumnSpan(_lblInfo, 2);

        // Row 1: current key
        var lblCurrent = MakeLabel("Current Key:");
        _txtCurrentKey = MakeKeyBox(true);
        panel.Controls.Add(lblCurrent, 0, 1);
        panel.Controls.Add(_txtCurrentKey, 1, 1);

        // Row 2: new key
        var lblNew = MakeLabel("New Key:");
        _txtNewKey = MakeKeyBox(false);
        _txtNewKey.MaxLength = 29;
        _txtNewKey.CharacterCasing = CharacterCasing.Upper;
        _txtNewKey.TextChanged += TxtNewKey_TextChanged;
        panel.Controls.Add(lblNew, 0, 2);
        panel.Controls.Add(_txtNewKey, 1, 2);

        // Row 3: format hint
        var lblHint = new Label
        {
            Text = "Format: XXXXX-XXXXX-XXXXX-XXXXX-XXXXX  (29 characters)",
            AutoSize = true,
            ForeColor = Color.FromArgb(130, 130, 130),
            Margin = new Padding(0, 2, 0, 0)
        };
        panel.Controls.Add(lblHint, 1, 3);

        // Row 4: spacer (empty)
        panel.Controls.Add(new Label(), 0, 4);

        // Row 5: buttons
        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Margin = new Padding(0, 6, 0, 4)
        };

        _btnClose = new Button
        {
            Text = "Close",
            AutoSize = true,
            Height = 30,
            Padding = new Padding(12, 0, 12, 0),
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(4, 0, 0, 0)
        };

        _btnPatch = new Button
        {
            Text = "✏  Write New Key",
            AutoSize = true,
            Height = 30,
            Padding = new Padding(12, 0, 12, 0),
            Enabled = false,
            BackColor = Color.FromArgb(0, 120, 212),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(4, 0, 0, 0)
        };
        _btnPatch.FlatAppearance.BorderColor = Color.FromArgb(0, 100, 180);
        _btnPatch.Click += BtnPatch_Click;

        _btnScan = new Button
        {
            Text = "🔍  Scan Again",
            AutoSize = true,
            Height = 30,
            Padding = new Padding(12, 0, 12, 0),
            Margin = new Padding(4, 0, 0, 0)
        };
        _btnScan.Click += (s, e) => ScanForKey();

        btnPanel.Controls.Add(_btnClose);
        btnPanel.Controls.Add(_btnPatch);
        btnPanel.Controls.Add(_btnScan);

        panel.Controls.Add(btnPanel, 0, 5);
        panel.SetColumnSpan(btnPanel, 2);

        // Row 6: status
        _lblStatus = new Label
        {
            Text = "Scanning...",
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 20,
            ForeColor = Color.FromArgb(150, 150, 150),
            Margin = new Padding(0, 4, 0, 0)
        };
        panel.Controls.Add(_lblStatus, 0, 6);
        panel.SetColumnSpan(_lblStatus, 2);

        Controls.Add(panel);
        CancelButton = _btnClose;
    }

    private void ScanForKey()
    {
        Cursor = Cursors.WaitCursor;
        Application.DoEvents();
        try
        {
            _hit = WindowsKeyManager.FindKey(_data);

            if (_hit != null)
            {
                _txtCurrentKey.Text = _hit.Key;
                string headerInfo = _hit.HasMsdmHeader
                    ? $"MSDM table at 0x{_hit.MsdmTableOffset:X} (checksum will be updated)"
                    : $"Licensing structure at 0x{_hit.KeyOffset - 20:X} (no ACPI header visible)";
                _lblStatus.Text = $"Key found at offset 0x{_hit.KeyOffset:X}  —  {headerInfo}";
                _lblStatus.ForeColor = Color.FromArgb(87, 166, 74);
                _btnPatch.Enabled = false; // require user to type new key first
            }
            else
            {
                _txtCurrentKey.Text = "(not found)";
                _lblStatus.Text = "No embedded Windows product key (MSDM) found in this BIOS image.";
                _lblStatus.ForeColor = Color.FromArgb(200, 100, 50);
                _btnPatch.Enabled = false;
            }
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void TxtNewKey_TextChanged(object? sender, EventArgs e)
    {
        string key = _txtNewKey.Text.Trim();
        bool valid = WindowsKeyManager.IsValidKeyFormat(key);

        _btnPatch.Enabled = valid && _hit != null;

        _txtNewKey.ForeColor = key.Length == 0
            ? Color.FromArgb(212, 212, 212)
            : valid ? Color.FromArgb(87, 166, 74) : Color.FromArgb(220, 80, 80);
    }

    private void BtnPatch_Click(object? sender, EventArgs e)
    {
        if (_hit == null) return;

        string newKey = _txtNewKey.Text.Trim().ToUpperInvariant();
        if (!WindowsKeyManager.IsValidKeyFormat(newKey))
        {
            MessageBox.Show("The key entered is not in a valid format (XXXXX-XXXXX-XXXXX-XXXXX-XXXXX).",
                "Invalid Key", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string currentKey = _hit.Key;
        string headerNote = _hit.HasMsdmHeader
            ? "The ACPI table checksum will be recalculated automatically."
            : "Note: No MSDM ACPI header was detected — the key bytes will be updated directly.";

        var result = MessageBox.Show(
            $"Replace embedded Windows key?\n\n" +
            $"Current:  {currentKey}\n" +
            $"New:         {newKey}\n\n" +
            $"{headerNote}\n\n" +
            "This modifies the in-memory BIOS data. Save the file afterward to write to disk.\n\n" +
            "Proceed?",
            "Confirm Key Patch",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (result != DialogResult.Yes) return;

        bool ok = WindowsKeyManager.PatchKey(_data, _hit, newKey);
        if (ok)
        {
            WasPatched = true;
            _hit.Key = newKey;
            _txtCurrentKey.Text = newKey;
            _txtNewKey.Clear();
            _lblStatus.Text = $"Key written successfully. Save the BIOS file to persist the change.";
            _lblStatus.ForeColor = Color.FromArgb(87, 166, 74);
            _btnPatch.Enabled = false;
        }
        else
        {
            MessageBox.Show("Patch failed — key format validation error.",
                "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ── Theme helpers ─────────────────────────────────────────────────

    private void ApplyDarkTheme()
    {
        var bg        = Color.FromArgb(30, 30, 30);
        var fg        = Color.FromArgb(212, 212, 212);
        var ctrlBg    = Color.FromArgb(45, 45, 48);
        var btnBg     = Color.FromArgb(55, 55, 58);
        var btnBorder = Color.FromArgb(85, 85, 85);

        BackColor = bg;
        ForeColor = fg;
        ApplyThemeRecursive(this, bg, fg, ctrlBg);

        // Style buttons explicitly (system renderer ignores BackColor without FlatStyle.Flat)
        foreach (var btn in new[] { _btnClose, _btnScan })
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.BackColor = btnBg;
            btn.ForeColor = fg;
            btn.FlatAppearance.BorderColor = btnBorder;
        }
        _btnPatch.FlatStyle = FlatStyle.Flat;
        _btnPatch.BackColor = Color.FromArgb(0, 120, 212);
        _btnPatch.ForeColor = Color.White;
        _btnPatch.FlatAppearance.BorderColor = Color.FromArgb(0, 100, 180);
    }

    private static void ApplyThemeRecursive(Control ctrl, Color bg, Color fg, Color ctrlBg)
    {
        foreach (Control c in ctrl.Controls)
        {
            if (c is Button) { /* styled explicitly */ }
            else
            {
                c.BackColor = c is TextBox ? ctrlBg : bg;
                c.ForeColor = fg;
            }
            if (c is TextBox tb) tb.BorderStyle = BorderStyle.FixedSingle;
            if (c.Controls.Count > 0)
                ApplyThemeRecursive(c, bg, fg, ctrlBg);
        }
    }

    private static Label MakeLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left | AnchorStyles.Top,
        Margin = new Padding(0, 10, 8, 0)
    };

    private static TextBox MakeKeyBox(bool readOnly) => new()
    {
        ReadOnly = readOnly,
        Dock = DockStyle.Fill,
        Font = new Font("Courier New", 10.5f),
        Margin = new Padding(0, 6, 0, 4)
    };
}
