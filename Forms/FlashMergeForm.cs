using System.Drawing;
using System.Windows.Forms;
using DellBiosTool.Core;

namespace DellBiosTool.Forms;

public sealed class FlashMergeForm : Form
{
    private readonly byte[] _baseData;
    private readonly string _baseFilePath;
    private byte[]? _sourceData;

    // Region tables: indexed same as IFD
    private List<FlashRegionInfo> _baseRegions  = new();
    private List<FlashRegionInfo> _sourceRegions = new();

    // Controls
    private TextBox _txtSourcePath = null!;
    private Button  _btnBrowse     = null!;
    private Label   _lblBaseInfo   = null!;
    private Label   _lblSourceInfo = null!;
    private ListView _listView     = null!;
    private Label   _lblHint       = null!;
    private RichTextBox _logBox    = null!;
    private Button  _btnMerge      = null!;
    private Button  _btnClose      = null!;

    /// <summary>The merged image result, or null if the user cancelled / merge not yet run.</summary>
    public byte[]? MergedResult { get; private set; }

    public FlashMergeForm(byte[] baseData, string baseFilePath)
    {
        _baseData     = baseData;
        _baseFilePath = baseFilePath;

        InitializeComponent();
        ApplyDarkTheme();
        LoadBaseRegions();
    }

    // ── UI Construction ────────────────────────────────────────────────

    private void InitializeComponent()
    {
        Text            = "Flash Region Merge";
        Size            = new Size(940, 620);
        MinimumSize     = new Size(760, 520);
        StartPosition   = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;

        var outer = new TableLayoutPanel
        {
            Dock        = DockStyle.Fill,
            Padding     = new Padding(12),
            RowCount    = 7,
            ColumnCount = 1
        };
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));    // 0: base info
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 34)); // 1: source browse
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));    // 2: source info
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));    // 3: hint
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 60)); // 4: listview
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 40)); // 5: log
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));    // 6: buttons

        // Row 0: base info
        _lblBaseInfo = new Label
        {
            Text      = $"Base image: {_baseFilePath}",
            AutoSize  = true,
            ForeColor = Color.FromArgb(150, 200, 150),
            Margin    = new Padding(0, 0, 0, 6)
        };
        outer.Controls.Add(_lblBaseInfo, 0, 0);

        // Row 1: source browse row
        var browseRow = new TableLayoutPanel
        {
            Dock        = DockStyle.Fill,
            ColumnCount = 3,
            RowCount    = 1,
            AutoSize    = false,
            Margin      = new Padding(0, 2, 0, 2)
        };
        browseRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        browseRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        browseRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var lblSrc = new Label { Text = "Source image:", AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(0, 6, 8, 0) };
        _txtSourcePath = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9f), Margin = new Padding(0, 2, 8, 2) };
        _btnBrowse = new Button { Text = "Browse…", AutoSize = true, Height = 28, Padding = new Padding(10, 0, 10, 0) };
        _btnBrowse.Click += BtnBrowse_Click;

        browseRow.Controls.Add(lblSrc, 0, 0);
        browseRow.Controls.Add(_txtSourcePath, 1, 0);
        browseRow.Controls.Add(_btnBrowse, 2, 0);
        outer.Controls.Add(browseRow, 0, 1);

        // Row 2: source info
        _lblSourceInfo = new Label
        {
            Text      = "No source file loaded.  Browse for a second full SPI flash image (.BIN).",
            AutoSize  = true,
            ForeColor = Color.FromArgb(150, 150, 150),
            Margin    = new Padding(0, 0, 0, 4)
        };
        outer.Controls.Add(_lblSourceInfo, 0, 2);

        // Row 3: hint
        _lblHint = new Label
        {
            Text = "Typical use: replace BIOS region from source; keep ME, GbE, PDR from base (preserves your ME firmware and GbE MAC address).",
            AutoSize  = false,
            Height    = 20,
            Dock      = DockStyle.Fill,
            ForeColor = Color.FromArgb(130, 160, 200),
            Margin    = new Padding(0, 0, 0, 6)
        };
        outer.Controls.Add(_lblHint, 0, 3);

        // Row 4: region ListView
        _listView = new ListView
        {
            View          = View.Details,
            FullRowSelect = true,
            CheckBoxes    = true,
            Dock          = DockStyle.Fill,
            Font          = new Font("Courier New", 9f),
            Margin        = new Padding(0, 0, 0, 4)
        };
        _listView.Columns.Add("Region",        130);
        _listView.Columns.Add("Base Range",    165);
        _listView.Columns.Add("Base Size",      80);
        _listView.Columns.Add("Source Range",  165);
        _listView.Columns.Add("Source Size",    80);
        _listView.Columns.Add("Status",        140);
        _listView.ItemChecked += ListView_ItemChecked;
        outer.Controls.Add(_listView, 0, 4);

        // Row 5: log
        _logBox = new RichTextBox
        {
            Dock      = DockStyle.Fill,
            ReadOnly  = true,
            Font      = new Font("Courier New", 8.5f),
            BackColor = Color.FromArgb(20, 20, 20),
            ForeColor = Color.FromArgb(180, 180, 180),
            BorderStyle = BorderStyle.FixedSingle,
            Margin    = new Padding(0, 0, 0, 6)
        };
        outer.Controls.Add(_logBox, 0, 5);

        // Row 6: buttons
        var btnRow = new FlowLayoutPanel
        {
            Dock            = DockStyle.Fill,
            FlowDirection   = FlowDirection.RightToLeft,
            AutoSize        = true,
            Margin          = new Padding(0)
        };

        _btnClose = new Button
        {
            Text          = "Close",
            AutoSize      = true,
            Height        = 30,
            Padding       = new Padding(12, 0, 12, 0),
            DialogResult  = DialogResult.Cancel,
            Margin        = new Padding(4, 0, 0, 0)
        };

        _btnMerge = new Button
        {
            Text    = "⚡  Merge Selected Regions",
            AutoSize = true,
            Height  = 30,
            Padding = new Padding(12, 0, 12, 0),
            Enabled = false,
            Margin  = new Padding(4, 0, 0, 0)
        };
        _btnMerge.Click += BtnMerge_Click;

        btnRow.Controls.Add(_btnClose);
        btnRow.Controls.Add(_btnMerge);
        outer.Controls.Add(btnRow, 0, 6);

        Controls.Add(outer);
        CancelButton = _btnClose;
    }

    // ── Logic ──────────────────────────────────────────────────────────

    private void LoadBaseRegions()
    {
        if (!IntelFlashDescriptor.IsValid(_baseData))
        {
            AppendLog("⚠  Base image does not contain a valid Intel Flash Descriptor.\n" +
                      "   Region merge requires a full SPI chip dump, not an extracted PFS/BIOS file.");
            _btnBrowse.Enabled = false;
            return;
        }

        _baseRegions = IntelFlashDescriptor.ParseRegions(_baseData);
        _lblBaseInfo.Text = $"Base image: {_baseFilePath}  ({_baseData.Length / (1024.0 * 1024):F2} MB, {_baseRegions.Count(r => r.IsEnabled)} regions)";

        AppendLog($"Base image: {_baseData.Length / (1024.0 * 1024):F2} MB");
        foreach (var r in _baseRegions)
            AppendLog($"  [{r.Index}] {r.Name,-18}  {r.RangeText}  {r.SizeText}");

        RefreshListView();
    }

    private void BtnBrowse_Click(object? sender, EventArgs e)
    {
        using var dlg = new OpenFileDialog
        {
            Title  = "Open Source SPI Flash Image",
            Filter = "Binary files (*.bin;*.rom)|*.bin;*.rom|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        string path = dlg.FileName;
        Cursor = Cursors.WaitCursor;
        try
        {
            _sourceData = File.ReadAllBytes(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to read file:\n{ex.Message}", "Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        finally { Cursor = Cursors.Default; }

        _txtSourcePath.Text = path;

        if (!IntelFlashDescriptor.IsValid(_sourceData))
        {
            _lblSourceInfo.Text  = "⚠  This file does not have a valid Intel Flash Descriptor.  A full SPI chip dump is required.";
            _lblSourceInfo.ForeColor = Color.FromArgb(220, 100, 60);
            _sourceData = null;
            RefreshListView();
            return;
        }

        _sourceRegions = IntelFlashDescriptor.ParseRegions(_sourceData);
        _lblSourceInfo.Text  = $"Source: {path}  ({_sourceData.Length / (1024.0 * 1024):F2} MB, {_sourceRegions.Count(r => r.IsEnabled)} regions)";
        _lblSourceInfo.ForeColor = Color.FromArgb(150, 200, 150);

        AppendLog($"\nSource image: {_sourceData.Length / (1024.0 * 1024):F2} MB  —  {Path.GetFileName(path)}");
        foreach (var r in _sourceRegions)
            AppendLog($"  [{r.Index}] {r.Name,-18}  {r.RangeText}  {r.SizeText}");

        RefreshListView();
    }

    private void RefreshListView()
    {
        _listView.Items.Clear();

        var srcDict = _sourceRegions.ToDictionary(r => r.Index);

        foreach (var br in _baseRegions)
        {
            var item = new ListViewItem(br.Name);
            item.SubItems.Add(br.RangeText);
            item.SubItems.Add(br.SizeText);

            bool sourceLoaded = _sourceData != null;
            srcDict.TryGetValue(br.Index, out var sr);

            if (!sourceLoaded || sr == null)
            {
                item.SubItems.Add("—");
                item.SubItems.Add("—");
                item.SubItems.Add("No source");
                item.ForeColor = Color.FromArgb(100, 100, 100);
                item.Checked = false;
            }
            else if (!br.IsEnabled)
            {
                item.SubItems.Add("—");
                item.SubItems.Add("—");
                item.SubItems.Add("Disabled in base");
                item.ForeColor = Color.FromArgb(100, 100, 100);
                item.Checked = false;
            }
            else if (!sr.IsEnabled)
            {
                item.SubItems.Add("—");
                item.SubItems.Add("—");
                item.SubItems.Add("Disabled in source");
                item.ForeColor = Color.FromArgb(140, 100, 60);
                item.Checked = false;
            }
            else if (br.Size != sr.Size)
            {
                item.SubItems.Add(sr.RangeText);
                item.SubItems.Add(sr.SizeText);
                item.SubItems.Add("⚠ Size mismatch");
                item.ForeColor = Color.FromArgb(220, 160, 60);
                item.Checked = false;
            }
            else
            {
                item.SubItems.Add(sr.RangeText);
                item.SubItems.Add(sr.SizeText);

                if (br.Index == 0) // Flash Descriptor
                {
                    item.SubItems.Add("⚠ Risky (FD)");
                    item.ForeColor = Color.FromArgb(220, 160, 60);
                    item.Checked = false;
                }
                else
                {
                    item.SubItems.Add("✓ Compatible");
                    item.ForeColor = Color.FromArgb(160, 220, 160);
                    item.Checked = br.Index == 1; // pre-select BIOS by default
                }
            }

            item.Tag = br.Index;
            _listView.Items.Add(item);
        }

        UpdateMergeButton();
    }

    private void ListView_ItemChecked(object? sender, ItemCheckedEventArgs e)
    {
        // Warn when Flash Descriptor is checked
        if (e.Item.Checked && e.Item.Tag is int idx && idx == 0)
        {
            var r = MessageBox.Show(
                "Copying the Flash Descriptor (region 0) between machines can brick the target system " +
                "if the access control rules differ.\n\nAre you sure you want to copy the Flash Descriptor?",
                "Dangerous Operation",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (r != DialogResult.Yes)
            {
                e.Item.Checked = false;
                return;
            }
        }
        UpdateMergeButton();
    }

    private void UpdateMergeButton()
    {
        _btnMerge.Enabled = _sourceData != null && _listView.CheckedItems.Count > 0;
    }

    private void BtnMerge_Click(object? sender, EventArgs e)
    {
        if (_sourceData == null) return;

        var selectedIndexes = _listView.CheckedItems
            .Cast<ListViewItem>()
            .Where(i => i.Tag is int)
            .Select(i => (int)i.Tag!)
            .ToList();

        if (selectedIndexes.Count == 0) return;

        var names = string.Join(", ", selectedIndexes.Select(idx =>
            _baseRegions.FirstOrDefault(r => r.Index == idx)?.Name ?? $"Region {idx}"));

        var confirm = MessageBox.Show(
            $"Replace the following region(s) in the base image with content from the source image:\n\n" +
            $"  {names}\n\n" +
            "All other regions are preserved from the base image.\n\n" +
            "The result will be loaded as the active image — save it to write to disk.\n\n" +
            "Proceed?",
            "Confirm Merge",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes) return;

        Cursor = Cursors.WaitCursor;
        try
        {
            var result = FlashMerger.MergeRegions(_baseData, _sourceData, selectedIndexes);
            MergedResult = result.Data;

            AppendLog($"\n── Merge complete ──────────────────────────────────");
            AppendLog(result.Log.TrimEnd());
            AppendLog($"Result: {result.RegionsCopied} region(s) copied, {result.RegionsSkipped} skipped.");
            AppendLog($"Merged image size: {result.Data.Length / (1024.0 * 1024):F2} MB");

            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            AppendLog($"\nERROR: {ex.Message}");
            MessageBox.Show($"Merge failed:\n{ex.Message}", "Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { Cursor = Cursors.Default; }
    }

    private void AppendLog(string text)
    {
        _logBox.AppendText(text + "\n");
        _logBox.ScrollToCaret();
    }

    // ── Theme ──────────────────────────────────────────────────────────

    private void ApplyDarkTheme()
    {
        var bg        = Color.FromArgb(30, 30, 30);
        var fg        = Color.FromArgb(212, 212, 212);
        var ctrlBg    = Color.FromArgb(45, 45, 48);
        var btnBg     = Color.FromArgb(55, 55, 58);
        var btnBorder = Color.FromArgb(85, 85, 85);

        BackColor = bg;
        ForeColor = fg;

        // Recursively theme panels/labels (skip buttons — handled explicitly below)
        ApplyThemeRecursive(this, bg, fg, ctrlBg);

        // Buttons: always apply after recursive pass so colours aren't overridden
        ApplyButtonStyle(_btnBrowse, btnBg,                        fg,          btnBorder);
        ApplyButtonStyle(_btnClose,  btnBg,                        fg,          btnBorder);
        ApplyButtonStyle(_btnMerge,  Color.FromArgb(0, 120, 212),  Color.White, Color.FromArgb(0, 100, 180));
    }

    private static void ApplyButtonStyle(Button btn, Color back, Color fore, Color border)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.BackColor = back;
        btn.ForeColor = fore;
        btn.FlatAppearance.BorderColor = border;
    }

    private static void ApplyThemeRecursive(Control ctrl, Color bg, Color fg, Color ctrlBg)
    {
        foreach (Control c in ctrl.Controls)
        {
            if (c is Button) { /* styled explicitly */ }
            else if (c is TextBox or RichTextBox or ListView)
            {
                c.BackColor = ctrlBg;
                c.ForeColor = fg;
            }
            else
            {
                c.BackColor = bg;
                c.ForeColor = fg;
            }
            if (c is TextBox tb) tb.BorderStyle = BorderStyle.FixedSingle;
            if (c is ListView lv) { lv.BackColor = ctrlBg; lv.ForeColor = fg; }
            if (c.Controls.Count > 0)
                ApplyThemeRecursive(c, bg, fg, ctrlBg);
        }
    }
}
