using System.Drawing;
using System.Windows.Forms;
using DellBiosTool.Core;

namespace DellBiosTool.Forms;

public sealed class ServiceTagEditorForm : Form
{
    private readonly byte[] _data;
    private List<ServiceTagHit> _hits = new();

    // Controls
    private Label _lblCurrentTag = null!;
    private TextBox _txtCurrentTag = null!;
    private Label _lblCurrentExpress = null!;
    private TextBox _txtCurrentExpress = null!;
    private Label _lblNewTag = null!;
    private TextBox _txtNewTag = null!;
    private Label _lblNewExpress = null!;
    private TextBox _txtNewExpress = null!;
    private Button _btnSearch = null!;
    private ListView _listView = null!;
    private CheckBox _chkSelectAll = null!;
    private Button _btnPatch = null!;
    private Button _btnCancel = null!;
    private Label _lblStatus = null!;

    public bool WasPatched { get; private set; }

    public ServiceTagEditorForm(byte[] data, string? knownServiceTag = null)
    {
        _data = data;
        InitializeComponent();
        ApplyDarkTheme();

        if (!string.IsNullOrEmpty(knownServiceTag))
        {
            _txtCurrentTag.Text = knownServiceTag.ToUpperInvariant();
            _txtCurrentExpress.Text = ServiceTagManager.ServiceTagToExpressCode(knownServiceTag);
        }
    }

    private void InitializeComponent()
    {
        Text = "Service Tag Editor";
        Size = new Size(820, 560);
        MinimumSize = new Size(700, 480);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;

        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            RowCount = 7,
            ColumnCount = 4
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        // Row 0: header labels
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // row 0: current
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // row 1: new + search
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // row 2: instructions
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // row 3: listview
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // row 4: select all + patch
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // row 5: status

        // Current tag row
        _lblCurrentTag = MakeLabel("Current Service Tag:");
        _txtCurrentTag = MakeTextBox(false, 7);
        _txtCurrentTag.CharacterCasing = CharacterCasing.Upper;
        _txtCurrentTag.MaxLength = 10;
        _lblCurrentExpress = MakeLabel("Current Express Code:");
        _txtCurrentExpress = MakeTextBox(true, 13);

        panel.Controls.Add(_lblCurrentTag, 0, 0);
        panel.Controls.Add(_txtCurrentTag, 1, 0);
        panel.Controls.Add(_lblCurrentExpress, 2, 0);
        panel.Controls.Add(_txtCurrentExpress, 3, 0);

        // New tag row
        _lblNewTag = MakeLabel("New Service Tag:");
        _txtNewTag = MakeTextBox(false, 7);
        _txtNewTag.CharacterCasing = CharacterCasing.Upper;
        _txtNewTag.MaxLength = 10;
        _lblNewExpress = MakeLabel("New Express Code:");
        _txtNewExpress = MakeTextBox(true, 13);

        // Wire up live express code computation
        _txtCurrentTag.TextChanged += (s, e) =>
            _txtCurrentExpress.Text = ServiceTagManager.ServiceTagToExpressCode(_txtCurrentTag.Text);
        _txtNewTag.TextChanged += (s, e) =>
            _txtNewExpress.Text = ServiceTagManager.ServiceTagToExpressCode(_txtNewTag.Text);

        panel.Controls.Add(_lblNewTag, 0, 1);
        panel.Controls.Add(_txtNewTag, 1, 1);
        panel.Controls.Add(_lblNewExpress, 2, 1);
        panel.Controls.Add(_txtNewExpress, 3, 1);

        // Search button row
        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 4) };
        _btnSearch = new Button
        {
            Text = "🔍  Find in BIOS",
            Height = 28,
            AutoSize = true,
            Padding = new Padding(8, 0, 8, 0)
        };
        _btnSearch.Click += BtnSearch_Click;
        var infoLabel = new Label
        {
            Text = "Enter the service tag to search for, then click Find.",
            AutoSize = true,
            ForeColor = Color.FromArgb(150, 150, 150),
            Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Margin = new Padding(10, 6, 0, 0)
        };
        btnPanel.Controls.Add(_btnSearch);
        btnPanel.Controls.Add(infoLabel);
        panel.Controls.Add(btnPanel, 0, 2);
        panel.SetColumnSpan(btnPanel, 4);

        // ListView
        _listView = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            CheckBoxes = true,
            Dock = DockStyle.Fill,
            Font = new Font("Courier New", 9f)
        };
        _listView.Columns.Add("#", 40);
        _listView.Columns.Add("Offset", 100);
        _listView.Columns.Add("Service Tag", 100);
        _listView.Columns.Add("Context (surrounding bytes / ASCII)", 460);
        _listView.ItemChecked += (s, e) => UpdatePatchButton();

        panel.Controls.Add(_listView, 0, 3);
        panel.SetColumnSpan(_listView, 4);

        // Select all + patch row
        var bottomPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 6, 0, 0)
        };
        bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottomPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _chkSelectAll = new CheckBox { Text = "Select All", Checked = true, AutoSize = true, Anchor = AnchorStyles.Left };
        _chkSelectAll.CheckedChanged += (s, e) =>
        {
            foreach (ListViewItem item in _listView.Items)
                item.Checked = _chkSelectAll.Checked;
        };

        _btnPatch = new Button
        {
            Text = "✏  Patch Selected Occurrences",
            AutoSize = true,
            Height = 30,
            Padding = new Padding(10, 0, 10, 0),
            Enabled = false,
            BackColor = Color.FromArgb(0, 120, 212),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        _btnPatch.FlatAppearance.BorderColor = Color.FromArgb(0, 100, 180);
        _btnPatch.Click += BtnPatch_Click;

        _btnCancel = new Button
        {
            Text = "Close",
            AutoSize = true,
            Height = 30,
            Padding = new Padding(10, 0, 10, 0),
            DialogResult = DialogResult.Cancel
        };

        bottomPanel.Controls.Add(_chkSelectAll, 0, 0);
        bottomPanel.Controls.Add(new Label(), 1, 0); // spacer
        bottomPanel.Controls.Add(_btnPatch, 2, 0);
        bottomPanel.Controls.Add(_btnCancel, 3, 0);

        panel.Controls.Add(bottomPanel, 0, 4);
        panel.SetColumnSpan(bottomPanel, 4);

        // Status row
        _lblStatus = new Label
        {
            Text = "Enter a service tag and click Find.",
            Dock = DockStyle.Fill,
            AutoSize = false,
            ForeColor = Color.FromArgb(150, 150, 150)
        };
        panel.Controls.Add(_lblStatus, 0, 5);
        panel.SetColumnSpan(_lblStatus, 4);

        Controls.Add(panel);
        CancelButton = _btnCancel;
    }

    private void BtnSearch_Click(object? sender, EventArgs e)
    {
        string tag = _txtCurrentTag.Text.Trim();
        if (tag.Length == 0)
        {
            MessageBox.Show("Please enter a service tag to search for.", "Input Required",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _listView.Items.Clear();
        _lblStatus.Text = "Searching...";
        Cursor = Cursors.WaitCursor;
        Application.DoEvents();

        try
        {
            _hits = ServiceTagManager.FindAll(_data, tag);

            int i = 1;
            foreach (var hit in _hits)
            {
                var item = new ListViewItem(i.ToString()) { Checked = true };
                item.SubItems.Add($"0x{hit.Offset:X8}");
                item.SubItems.Add(tag);
                item.SubItems.Add(hit.Context);
                item.Tag = hit;
                _listView.Items.Add(item);
                i++;
            }

            _lblStatus.Text = _hits.Count == 0
                ? $"No occurrences of '{tag}' found in BIOS image."
                : $"Found {_hits.Count} occurrence(s) of '{tag}'.";
            UpdatePatchButton();
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void BtnPatch_Click(object? sender, EventArgs e)
    {
        string oldTag = _txtCurrentTag.Text.Trim();
        string newTag = _txtNewTag.Text.Trim();

        if (oldTag.Length == 0 || newTag.Length == 0)
        {
            MessageBox.Show("Both 'Current Service Tag' and 'New Service Tag' must be filled.",
                "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (newTag.Length > oldTag.Length)
        {
            MessageBox.Show(
                $"New service tag ('{newTag}') is longer than the original ('{oldTag}').\n" +
                "This could corrupt the BIOS. Please use a tag of the same length or shorter.",
                "Length Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Sync selection back to hits
        foreach (ListViewItem item in _listView.Items)
        {
            if (item.Tag is ServiceTagHit hit)
                hit.Selected = item.Checked;
        }

        int selectedCount = _hits.Count(h => h.Selected);
        if (selectedCount == 0)
        {
            MessageBox.Show("No occurrences selected.", "Nothing to Patch",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var result = MessageBox.Show(
            $"This will patch {selectedCount} occurrence(s) of '{oldTag}' → '{newTag}' in the BIOS image.\n\n" +
            $"New Express Service Code: {ServiceTagManager.ServiceTagToExpressCode(newTag)}\n\n" +
            "This modifies the in-memory BIOS data. Save the file afterward to write to disk.\n\n" +
            "Proceed?",
            "Confirm Patch",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (result != DialogResult.Yes) return;

        int patched = ServiceTagManager.PatchAll(_data, oldTag, newTag, _hits);

        WasPatched = patched > 0;
        _lblStatus.ForeColor = patched > 0 ? Color.FromArgb(78, 201, 176) : Color.OrangeRed;
        _lblStatus.Text = patched > 0
            ? $"✔ Patched {patched} occurrence(s). Remember to save the BIOS file!"
            : "No occurrences were patched (offset mismatch?).";

        // Refresh search with new tag
        if (patched > 0)
        {
            _txtCurrentTag.Text = newTag;
            _txtNewTag.Clear();
            BtnSearch_Click(null, EventArgs.Empty);
        }
    }

    private void UpdatePatchButton()
    {
        bool hasSelection = _listView.CheckedItems.Count > 0;
        _btnPatch.Enabled = hasSelection && _listView.Items.Count > 0;
    }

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
        _btnCancel.FlatStyle = FlatStyle.Flat;
        _btnCancel.BackColor = btnBg;
        _btnCancel.ForeColor = fg;
        _btnCancel.FlatAppearance.BorderColor = btnBorder;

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
                c.BackColor = c is TextBox or ListBox or ListView ? ctrlBg : bg;
                c.ForeColor = fg;
            }
            if (c is TextBox tb) tb.BorderStyle = BorderStyle.FixedSingle;
            if (c is ListView lv)
            {
                lv.BackColor = ctrlBg;
                lv.ForeColor = fg;
            }
            if (c.Controls.Count > 0)
                ApplyThemeRecursive(c, bg, fg, ctrlBg);
        }
    }

    private static Label MakeLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left | AnchorStyles.Top,
        Margin = new Padding(0, 8, 8, 0)
    };

    private static TextBox MakeTextBox(bool readOnly, int minWidth) => new()
    {
        ReadOnly = readOnly,
        Dock = DockStyle.Fill,
        MinimumSize = new Size(minWidth * 8, 0),
        Margin = new Padding(0, 4, 12, 4),
        Font = new Font("Courier New", 9f)
    };
}
