using System.Drawing;
using System.Windows.Forms;
using DellBiosTool.Controls;
using DellBiosTool.Core;

namespace DellBiosTool.Forms;

public sealed class MainForm : Form
{
    // ── State ────────────────────────────────────────────────────────────
    private byte[]? _biosData;
    private string _currentFilePath = string.Empty;
    private bool _isDirty;
    private List<BiosRegion> _regions = new();

    // ── UI Controls ──────────────────────────────────────────────────────
    private MenuStrip _menuStrip = null!;
    private ToolStrip _toolStrip = null!;
    private StatusStrip _statusStrip = null!;
    private ToolStripStatusLabel _statusLabel = null!;
    private ToolStripStatusLabel _statusSize = null!;
    private ToolStripStatusLabel _statusOffset = null!;

    private SplitContainer _mainSplit = null!;
    private SplitContainer _rightSplit = null!;
    private TreeView _treeView = null!;
    private HexViewControl _hexView = null!;
    private RichTextBox _logBox = null!;

    // ── Toolbar buttons ──────────────────────────────────────────────────
    private ToolStripButton _btnOpenBin = null!;
    private ToolStripButton _btnExtractExe = null!;
    private ToolStripButton _btnSave = null!;
    private ToolStripButton _btnSaveAs = null!;
    private ToolStripButton _btnEditTag = null!;
    private ToolStripButton _btnEditWinKey = null!;
    private ToolStripButton _btnMergeFlash = null!;

    public MainForm()
    {
        InitializeComponent();
        ApplyDarkTheme();
        Log("Dell BIOS Tool ready. Open a .BIN file or extract from a Dell BIOS .EXE.");
    }

    // ─────────────────────────────────────────────────────────────────────
    // UI Construction
    // ─────────────────────────────────────────────────────────────────────

    private void InitializeComponent()
    {
        Text = "Dell BIOS Tool";
        Size = new Size(1280, 800);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;

        BuildMenu();
        BuildToolStrip();
        BuildMainLayout();
        BuildStatusStrip();

        MainMenuStrip = _menuStrip;
        Load += OnFormLoad;
    }

    private void OnFormLoad(object? sender, EventArgs e)
    {
        _mainSplit.Panel1MinSize = 180;
        _mainSplit.Panel2MinSize = 200;
        _mainSplit.SplitterDistance = 280;
        _rightSplit.Panel1MinSize = 150;
        _rightSplit.Panel2MinSize = 80;
        _rightSplit.SplitterDistance = Math.Max(150, _rightSplit.Height - 150);
    }

    private void BuildMenu()
    {
        _menuStrip = new MenuStrip();

        // File menu
        var fileMenu = new ToolStripMenuItem("File");
        fileMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            MakeMenuItem("Open BIOS .BIN...", Keys.Control | Keys.O, OnOpenBin),
            MakeMenuItem("Extract BIOS from Dell .EXE...", Keys.Control | Keys.E, OnExtractExe),
            new ToolStripSeparator(),
            MakeMenuItem("Save", Keys.Control | Keys.S, OnSave),
            MakeMenuItem("Save As...", Keys.Control | Keys.Shift | Keys.S, OnSaveAs),
            new ToolStripSeparator(),
            MakeMenuItem("Exit", Keys.Alt | Keys.F4, (s, e) => Close())
        });

        // Tools menu
        var toolsMenu = new ToolStripMenuItem("Tools");
        toolsMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            MakeMenuItem("Service Tag Editor...", Keys.Control | Keys.T, OnEditServiceTag),
            MakeMenuItem("Windows Key Editor...", Keys.Control | Keys.W, OnEditWindowsKey),
            MakeMenuItem("Merge Flash Regions...", Keys.Control | Keys.M, OnMergeFlash),
            new ToolStripSeparator(),
            MakeMenuItem("Show BIN Info", Keys.None, OnShowBinInfo),
        });

        // Help menu
        var helpMenu = new ToolStripMenuItem("Help");
        helpMenu.DropDownItems.Add(MakeMenuItem("About", Keys.None, OnAbout));

        _menuStrip.Items.AddRange(new[] { fileMenu, toolsMenu, helpMenu });
        Controls.Add(_menuStrip);
    }

    private void BuildToolStrip()
    {
        _toolStrip = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden };

        _btnOpenBin = MakeToolBtn("Open BIN", "Open a raw BIOS .BIN file", OnOpenBin);
        _btnExtractExe = MakeToolBtn("Extract EXE→BIN", "Extract BIOS image from Dell update EXE", OnExtractExe);
        _btnSave = MakeToolBtn("Save", "Save modified BIOS to file", OnSave);
        _btnSaveAs = MakeToolBtn("Save As…", "Save modified BIOS as a new file", OnSaveAs);
        _btnEditTag = MakeToolBtn("Service Tag…", "Open the Service Tag Editor", OnEditServiceTag);

        _toolStrip.Items.Add(_btnOpenBin);
        _toolStrip.Items.Add(_btnExtractExe);
        _toolStrip.Items.Add(new ToolStripSeparator());
        _toolStrip.Items.Add(_btnSave);
        _toolStrip.Items.Add(_btnSaveAs);
        _toolStrip.Items.Add(new ToolStripSeparator());
        _toolStrip.Items.Add(_btnEditTag);
        _btnEditWinKey = MakeToolBtn("Win Key…", "Edit the embedded Windows product key (MSDM)", OnEditWindowsKey);
        _toolStrip.Items.Add(_btnEditWinKey);
        _btnMergeFlash = MakeToolBtn("Merge Regions…", "Merge flash regions from a second SPI image", OnMergeFlash);
        _toolStrip.Items.Add(_btnMergeFlash);

        Controls.Add(_toolStrip);

        // Default state
        _btnSave.Enabled = false;
        _btnSaveAs.Enabled = false;
        _btnEditTag.Enabled = false;
        _btnEditWinKey.Enabled = false;
        _btnMergeFlash.Enabled = false;
    }

    private void BuildMainLayout()
    {
        _mainSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None
        };

        // Left panel: TreeView
        _treeView = new TreeView
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9f),
            ShowRootLines = true,
            ShowLines = true,
            ShowPlusMinus = true,
            HideSelection = false,
            FullRowSelect = true
        };
        _treeView.AfterSelect += TreeView_AfterSelect;
        var treeLabel = new Label
        {
            Text = "BIOS Structure",
            Dock = DockStyle.Top,
            Height = 22,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Padding = new Padding(4, 3, 0, 0),
            TextAlign = ContentAlignment.MiddleLeft
        };
        _mainSplit.Panel1.Controls.Add(treeLabel);
        _mainSplit.Panel1.Controls.Add(_treeView);

        // Right panel: split hex view + log
        _rightSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BorderStyle = BorderStyle.None
        };

        _hexView = new HexViewControl { Dock = DockStyle.Fill };
        var hexLabel = new Label
        {
            Text = "Hex View",
            Dock = DockStyle.Top,
            Height = 22,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Padding = new Padding(4, 3, 0, 0)
        };
        _rightSplit.Panel1.Controls.Add(hexLabel);
        _rightSplit.Panel1.Controls.Add(_hexView);

        _logBox = new RichTextBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Courier New", 8.5f),
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = RichTextBoxScrollBars.Both
        };
        var logLabel = new Label
        {
            Text = "Log / Information",
            Dock = DockStyle.Top,
            Height = 22,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Padding = new Padding(4, 3, 0, 0)
        };
        _rightSplit.Panel2.Controls.Add(logLabel);
        _rightSplit.Panel2.Controls.Add(_logBox);

        _mainSplit.Panel2.Controls.Add(_rightSplit);
        Controls.Add(_mainSplit);
    }

    private void BuildStatusStrip()
    {
        _statusStrip = new StatusStrip();
        _statusLabel = new ToolStripStatusLabel("Ready") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        _statusSize = new ToolStripStatusLabel("") { BorderSides = ToolStripStatusLabelBorderSides.Left };
        _statusOffset = new ToolStripStatusLabel("") { BorderSides = ToolStripStatusLabelBorderSides.Left, AutoSize = true };
        _statusStrip.Items.AddRange(new ToolStripItem[] { _statusLabel, _statusSize, _statusOffset });
        Controls.Add(_statusStrip);
    }

    // ─────────────────────────────────────────────────────────────────────
    // File Operations
    // ─────────────────────────────────────────────────────────────────────

    private void OnOpenBin(object? sender, EventArgs e)
    {
        if (!CheckUnsavedChanges()) return;

        using var dlg = new OpenFileDialog
        {
            Title = "Open BIOS BIN File",
            Filter = "BIOS Binary Files (*.bin;*.rom;*.fd)|*.bin;*.rom;*.fd|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        LoadBin(dlg.FileName);
    }

    private void LoadBin(string path)
    {
        try
        {
            Log($"Loading: {path}");
            byte[] data = File.ReadAllBytes(path);
            Log($"Size: {data.Length:N0} bytes ({data.Length / (1024.0 * 1024.0):F2} MB)");
            LoadBiosData(data, path);
        }
        catch (Exception ex)
        {
            LogError($"Failed to load file: {ex.Message}");
            MessageBox.Show($"Failed to load file:\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void OnExtractExe(object? sender, EventArgs e)
    {
        if (!CheckUnsavedChanges()) return;

        using var dlg = new OpenFileDialog
        {
            Title = "Select Dell BIOS Update EXE",
            Filter = "Executable Files (*.exe)|*.exe|All Files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        Log($"Extracting BIOS from: {Path.GetFileName(dlg.FileName)}");
        Cursor = Cursors.WaitCursor;
        StatusMessage("Extracting BIOS from EXE...");

        string exePath = dlg.FileName;
        byte[]? extracted = null;
        try
        {
            extracted = await Task.Run(() => DellExeExtractor.ExtractBios(exePath, Log));
        }
        catch (Exception ex)
        {
            LogError($"Extraction error: {ex.Message}");
        }
        finally
        {
            Cursor = Cursors.Default;
        }

        if (extracted == null)
        {
            LogError("Failed to extract BIOS image from EXE.");
            MessageBox.Show(
                "Could not extract a BIOS image from this EXE.\n\n" +
                "This tool looks for a zlib-compressed BIOS payload in the PE overlay.\n" +
                "Check the log panel for details.",
                "Extraction Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            StatusMessage("Extraction failed. See log.");
            return;
        }

        Log($"Extraction successful! BIOS image: {extracted.Length:N0} bytes ({extracted.Length / (1024.0 * 1024.0):F2} MB)");

        // Prompt to save immediately
        using var saveDlg = new SaveFileDialog
        {
            Title = "Save Extracted BIOS Image",
            Filter = "BIOS Binary (*.bin)|*.bin|All Files (*.*)|*.*",
            FileName = Path.GetFileNameWithoutExtension(dlg.FileName) + "_extracted.bin",
            InitialDirectory = Path.GetDirectoryName(dlg.FileName)
        };
        if (saveDlg.ShowDialog() == DialogResult.OK)
        {
            File.WriteAllBytes(saveDlg.FileName, extracted);
            Log($"Saved to: {saveDlg.FileName}");
            LoadBiosData(extracted, saveDlg.FileName);
        }
        else
        {
            // Load without saving
            LoadBiosData(extracted, string.Empty);
        }
    }

    private void OnSave(object? sender, EventArgs e)
    {
        if (_biosData == null) return;
        if (string.IsNullOrEmpty(_currentFilePath))
        {
            OnSaveAs(sender, e);
            return;
        }
        SaveToFile(_currentFilePath);
    }

    private void OnSaveAs(object? sender, EventArgs e)
    {
        if (_biosData == null) return;

        using var dlg = new SaveFileDialog
        {
            Title = "Save BIOS Image",
            Filter = "BIOS Binary (*.bin)|*.bin|All Files (*.*)|*.*",
            FileName = Path.GetFileName(_currentFilePath),
            InitialDirectory = string.IsNullOrEmpty(_currentFilePath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                : Path.GetDirectoryName(_currentFilePath)
        };
        if (dlg.ShowDialog() == DialogResult.OK)
            SaveToFile(dlg.FileName);
    }

    private void SaveToFile(string path)
    {
        try
        {
            File.WriteAllBytes(path, _biosData!);
            _currentFilePath = path;
            _isDirty = false;
            UpdateTitle();
            Log($"Saved: {path}");
            StatusMessage($"Saved: {Path.GetFileName(path)}");
        }
        catch (Exception ex)
        {
            LogError($"Save failed: {ex.Message}");
            MessageBox.Show($"Failed to save file:\n{ex.Message}", "Save Error",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // BIOS Data & Parsing
    // ─────────────────────────────────────────────────────────────────────

    private void LoadBiosData(byte[] data, string filePath)
    {
        _biosData = data;
        _currentFilePath = filePath;
        _isDirty = false;

        UpdateTitle();
        StatusMessage($"Loaded {data.Length / (1024.0 * 1024.0):F2} MB — parsing structure...");
        Application.DoEvents();

        // Parse structure
        _regions = BiosParser.Parse(data);

        // Populate tree
        PopulateTree();

        // Show full image in hex view initially
        _hexView.Data = data;
        _hexView.DataOffset = 0;

        // Enable UI
        _btnSave.Enabled = true;
        _btnSaveAs.Enabled = true;
        _btnEditTag.Enabled = true;
        _btnEditWinKey.Enabled = true;
        _btnMergeFlash.Enabled = true;

        StatusMessage($"Loaded: {Path.GetFileName(filePath)}  |  {data.Length:N0} bytes");
        _statusSize.Text = $"{data.Length / (1024.0 * 1024.0):F2} MB";
        Log($"Parsed {_regions.Count} top-level region(s).");

        // Auto-hint service tag
        AutoDetectServiceTag();
    }

    private void PopulateTree()
    {
        _treeView.BeginUpdate();
        _treeView.Nodes.Clear();

        string rootName = string.IsNullOrEmpty(_currentFilePath)
            ? "BIOS Image"
            : Path.GetFileName(_currentFilePath);

        var root = new TreeNode($"📁 {rootName}")
        {
            Tag = null,
            NodeFont = new Font("Segoe UI", 9f, FontStyle.Bold)
        };

        foreach (var region in _regions)
            root.Nodes.Add(MakeTreeNode(region));

        _treeView.Nodes.Add(root);
        root.Expand();

        // Expand first level of children
        foreach (TreeNode n in root.Nodes)
            if (n.Nodes.Count > 0) n.Expand();

        _treeView.EndUpdate();
    }

    private static TreeNode MakeTreeNode(BiosRegion region)
    {
        string icon = region.Type switch
        {
            RegionType.FlashDescriptor => "🔑",
            RegionType.MeRegion => "⚙",
            RegionType.BiosRegion => "💾",
            RegionType.GbeRegion => "🌐",
            RegionType.FirmwareVolume => "📦",
            RegionType.NvramStore => "🗄",
            RegionType.Raw => "📄",
            _ => "📄"
        };

        var node = new TreeNode($"{icon} {region.Name}")
        {
            Tag = region,
            ToolTipText = $"Offset: {region.OffsetHex}  Size: {region.SizeStr}\n{region.Info}"
        };

        foreach (var child in region.Children)
            node.Nodes.Add(MakeTreeNode(child));

        return node;
    }

    private void AutoDetectServiceTag()
    {
        if (_biosData == null) return;

        // Quick scan for any 5-10 char uppercase alphanumeric string that looks like a service tag
        // Heuristic: look for ASCII uppercase alphanumeric 7-char strings in NVRAM area
        // We scan a limited range around expected NVRAM offsets
        const int scanStart = 0xC0000;
        const int scanEnd = 0x200000;
        if (_biosData.Length < scanStart) return;

        int end = Math.Min(scanEnd, _biosData.Length);
        // Look for sequences of 7 uppercase alphanumeric chars
        for (int i = scanStart; i < end - 7; i++)
        {
            bool valid = true;
            for (int j = 0; j < 7; j++)
            {
                byte b = _biosData[i + j];
                bool isAlphaNum = (b >= '0' && b <= '9') || (b >= 'A' && b <= 'Z');
                if (!isAlphaNum) { valid = false; break; }
            }
            if (!valid) continue;

            // Next byte should be null, space, or non-alphanumeric (end of tag)
            if (i + 7 < _biosData.Length)
            {
                byte next = _biosData[i + 7];
                if ((next >= '0' && next <= '9') || (next >= 'A' && next <= 'Z'))
                    continue; // longer string, skip
            }

            // Previous byte should be non-alphanumeric
            if (i > 0)
            {
                byte prev = _biosData[i - 1];
                if ((prev >= '0' && prev <= '9') || (prev >= 'A' && prev <= 'Z'))
                    continue;
            }

            string candidate = System.Text.Encoding.ASCII.GetString(_biosData, i, 7);
            string express = ServiceTagManager.ServiceTagToExpressCode(candidate);
            if (express.Length >= 8) // Valid base-36 → large decimal
            {
                Log($"Auto-detected service tag candidate: {candidate} (Express: {express}) at 0x{i:X}");
                break;
            }
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // Tree & Hex View
    // ─────────────────────────────────────────────────────────────────────

    private void TreeView_AfterSelect(object? sender, TreeViewEventArgs e)
    {
        if (e.Node?.Tag is not BiosRegion region)
        {
            // Root node - show full image
            if (_biosData != null)
            {
                _hexView.Data = _biosData;
                _hexView.DataOffset = 0;
                _statusOffset.Text = "Full Image";
            }
            return;
        }

        if (_biosData == null) return;

        long offset = region.Offset;
        long size = region.Size;

        if (offset < 0 || offset >= _biosData.Length) return;
        if (offset + size > _biosData.Length) size = _biosData.Length - offset;
        if (size <= 0) return;

        // Extract region data
        byte[] slice = new byte[size];
        Array.Copy(_biosData, offset, slice, 0, size);

        _hexView.Data = slice;
        _hexView.DataOffset = offset;

        _statusOffset.Text = $"Offset: {region.OffsetHex}  Size: {region.SizeStr}";
        Log($"Selected: {region.Name}  |  {region.OffsetHex}  |  {region.SizeStr}  {region.Info}");
    }

    // ─────────────────────────────────────────────────────────────────────
    // Service Tag Editor
    // ─────────────────────────────────────────────────────────────────────

    private void OnEditServiceTag(object? sender, EventArgs e)
    {
        if (_biosData == null)
        {
            MessageBox.Show("No BIOS image loaded.", "No Data", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var form = new ServiceTagEditorForm(_biosData);
        form.ShowDialog(this);

        if (form.WasPatched)
        {
            _isDirty = true;
            UpdateTitle();
            Log("Service tag patched. Don't forget to save the file!");
            // Refresh hex view
            _hexView.Data = _biosData;
            _hexView.Invalidate();
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // Windows Key Editor
    // ─────────────────────────────────────────────────────────────────────

    private void OnEditWindowsKey(object? sender, EventArgs e)
    {
        if (_biosData == null)
        {
            MessageBox.Show("No BIOS image loaded.", "No Data", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var form = new WindowsKeyEditorForm(_biosData);
        form.ShowDialog(this);

        if (form.WasPatched)
        {
            _isDirty = true;
            UpdateTitle();
            Log("Windows embedded key patched. Don't forget to save the file!");
            _hexView.Data = _biosData;
            _hexView.Invalidate();
        }
    }

    private void OnMergeFlash(object? sender, EventArgs e)
    {
        if (_biosData == null)
        {
            MessageBox.Show("No BIOS image loaded.", "No Data", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var form = new FlashMergeForm(_biosData, _currentFilePath ?? "(unsaved)");
        if (form.ShowDialog(this) != DialogResult.OK || form.MergedResult == null) return;

        _biosData = form.MergedResult;
        _isDirty = true;
        UpdateTitle();
        Log($"Flash regions merged — new image size: {_biosData.Length:N0} bytes.");
        Log("Review the image carefully, then save to write to disk.");
        PopulateTree();
        _hexView.Data = _biosData;
        _hexView.DataOffset = 0;
        _hexView.Invalidate();
    }

    // ─────────────────────────────────────────────────────────────────────
    // Other Handlers
    // ─────────────────────────────────────────────────────────────────────

    private void OnShowBinInfo(object? sender, EventArgs e)
    {
        if (_biosData == null) { Log("No BIOS loaded."); return; }

        Log("─── BIOS Image Info ───────────────────────────────────────");
        Log($"  File:    {_currentFilePath}");
        Log($"  Size:    {_biosData.Length:N0} bytes ({_biosData.Length / (1024.0 * 1024.0):F2} MB)");
        Log($"  SHA-256: {ComputeSha256(_biosData)}");

        bool hasFD = _biosData.Length >= 0x14 &&
            _biosData[0x10] == 0x5A && _biosData[0x11] == 0xA5 &&
            _biosData[0x12] == 0xF0 && _biosData[0x13] == 0x0F;
        Log($"  Intel Flash Descriptor: {(hasFD ? "YES" : "not detected")}");
        Log($"  Top-level regions: {_regions.Count}");

        int fvCount = CountRegionsOfType(_regions, RegionType.FirmwareVolume) +
                      CountRegionsOfType(_regions, RegionType.NvramStore);
        Log($"  Firmware Volumes: {fvCount}");
        Log("───────────────────────────────────────────────────────────");
    }

    private static int CountRegionsOfType(List<BiosRegion> regions, RegionType type)
    {
        int count = 0;
        foreach (var r in regions)
        {
            if (r.Type == type) count++;
            count += CountRegionsOfType(r.Children, type);
        }
        return count;
    }

    private static string ComputeSha256(byte[] data)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(data)).ToLowerInvariant();
    }

    private void OnAbout(object? sender, EventArgs e)
    {
        MessageBox.Show(
            "Dell BIOS Tool\n\n" +
            "A UEFITool-inspired utility for Dell BIOS images.\n\n" +
            "Features:\n" +
            "  • Extract BIOS .BIN from Dell update .EXE\n" +
            "  • Parse UEFI firmware volume structure\n" +
            "  • Hex viewer with region navigation\n" +
            "  • Service Tag editor (find & patch all occurrences)\n" +
            "  • Express Service Code auto-calculation\n\n" +
            "Use with care — always backup before modifying!",
            "About Dell BIOS Tool",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    // ─────────────────────────────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────────────────────────────

    private bool CheckUnsavedChanges()
    {
        if (!_isDirty) return true;
        var r = MessageBox.Show(
            "You have unsaved changes. Continue and discard them?",
            "Unsaved Changes", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        return r == DialogResult.Yes;
    }

    private void UpdateTitle()
    {
        string name = string.IsNullOrEmpty(_currentFilePath)
            ? "(unsaved)"
            : Path.GetFileName(_currentFilePath);
        Text = $"Dell BIOS Tool — {name}{(_isDirty ? " *" : "")}";
    }

    private void StatusMessage(string msg) => _statusLabel.Text = msg;

    private void Log(string msg)
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
        _logBox.AppendText(line + "\n");
        _logBox.ScrollToCaret();
    }

    private void LogError(string msg)
    {
        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.SelectionLength = 0;
        _logBox.SelectionColor = Color.OrangeRed;
        _logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] ERROR: {msg}\n");
        _logBox.SelectionColor = _logBox.ForeColor;
        _logBox.ScrollToCaret();
    }

    // ─────────────────────────────────────────────────────────────────────
    // Dark Theme
    // ─────────────────────────────────────────────────────────────────────

    private void ApplyDarkTheme()
    {
        var bg = Color.FromArgb(30, 30, 30);
        var fg = Color.FromArgb(212, 212, 212);
        var ctrl = Color.FromArgb(45, 45, 48);
        var panel = Color.FromArgb(37, 37, 38);
        var accent = Color.FromArgb(0, 120, 212);

        BackColor = bg;
        ForeColor = fg;

        // Menu strip
        _menuStrip.BackColor = Color.FromArgb(43, 43, 43);
        _menuStrip.ForeColor = fg;
        _menuStrip.Renderer = new DarkMenuRenderer();
        foreach (ToolStripMenuItem item in _menuStrip.Items)
            StyleMenu(item, fg, Color.FromArgb(43, 43, 43));

        // Toolbar
        _toolStrip.BackColor = Color.FromArgb(37, 37, 38);
        _toolStrip.ForeColor = fg;
        _toolStrip.Renderer = new ToolStripProfessionalRenderer(new DarkColorTable());

        // Status strip
        _statusStrip.BackColor = Color.FromArgb(0, 122, 204);
        _statusStrip.ForeColor = Color.White;

        // Splitters
        _mainSplit.BackColor = Color.FromArgb(60, 60, 60);
        _rightSplit.BackColor = Color.FromArgb(60, 60, 60);

        // Panel backgrounds
        _mainSplit.Panel1.BackColor = panel;
        _mainSplit.Panel2.BackColor = panel;
        _rightSplit.Panel1.BackColor = panel;
        _rightSplit.Panel2.BackColor = panel;

        // Tree view
        _treeView.BackColor = ctrl;
        _treeView.ForeColor = fg;
        _treeView.LineColor = Color.FromArgb(100, 100, 100);

        // Label headers
        foreach (Control c in _mainSplit.Panel1.Controls.OfType<Label>())
        {
            c.BackColor = Color.FromArgb(50, 50, 50);
            c.ForeColor = Color.FromArgb(160, 160, 160);
        }
        foreach (Control c in _rightSplit.Panel1.Controls.OfType<Label>())
        {
            c.BackColor = Color.FromArgb(50, 50, 50);
            c.ForeColor = Color.FromArgb(160, 160, 160);
        }
        foreach (Control c in _rightSplit.Panel2.Controls.OfType<Label>())
        {
            c.BackColor = Color.FromArgb(50, 50, 50);
            c.ForeColor = Color.FromArgb(160, 160, 160);
        }

        // Log box
        _logBox.BackColor = Color.FromArgb(20, 20, 20);
        _logBox.ForeColor = Color.FromArgb(180, 180, 180);
    }

    private static void StyleMenu(ToolStripMenuItem item, Color fg, Color bg)
    {
        item.ForeColor = fg;
        item.BackColor = bg;
        foreach (ToolStripItem sub in item.DropDownItems)
        {
            sub.ForeColor = fg;
            sub.BackColor = Color.FromArgb(37, 37, 38);
            if (sub is ToolStripMenuItem mi)
                StyleMenu(mi, fg, Color.FromArgb(37, 37, 38));
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // Factory Helpers
    // ─────────────────────────────────────────────────────────────────────

    private static ToolStripMenuItem MakeMenuItem(string text, Keys shortcut, EventHandler handler)
    {
        var item = new ToolStripMenuItem(text, null, handler);
        if (shortcut != Keys.None) item.ShortcutKeys = shortcut;
        return item;
    }

    private static ToolStripButton MakeToolBtn(string text, string tooltip, EventHandler handler)
    {
        return new ToolStripButton(text)
        {
            ToolTipText = tooltip,
            DisplayStyle = ToolStripItemDisplayStyle.Text,
            AutoSize = true
        }.Also(b => b.Click += handler);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_isDirty && e.CloseReason == CloseReason.UserClosing)
        {
            var r = MessageBox.Show("You have unsaved changes. Exit anyway?",
                "Unsaved Changes", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) e.Cancel = true;
        }
        base.OnFormClosing(e);
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// Dark theme helpers
// ─────────────────────────────────────────────────────────────────────────────

internal sealed class DarkColorTable : ProfessionalColorTable
{
    private static readonly Color _bg = Color.FromArgb(37, 37, 38);
    private static readonly Color _hover = Color.FromArgb(62, 62, 64);
    private static readonly Color _border = Color.FromArgb(63, 63, 70);
    private static readonly Color _sep = Color.FromArgb(63, 63, 70);

    public override Color ToolStripBorder => _border;
    public override Color ButtonSelectedHighlight => _hover;
    public override Color ButtonSelectedHighlightBorder => _border;
    public override Color ButtonPressedHighlight => _hover;
    public override Color ButtonPressedHighlightBorder => _border;
    public override Color ButtonCheckedHighlight => _hover;
    public override Color ButtonCheckedHighlightBorder => _border;
    public override Color ButtonSelectedBorder => _border;
    public override Color ButtonSelectedGradientBegin => _hover;
    public override Color ButtonSelectedGradientMiddle => _hover;
    public override Color ButtonSelectedGradientEnd => _hover;
    public override Color ButtonPressedBorder => _border;
    public override Color ButtonPressedGradientBegin => _hover;
    public override Color ButtonPressedGradientMiddle => _hover;
    public override Color ButtonPressedGradientEnd => _hover;
    public override Color SeparatorDark => _sep;
    public override Color SeparatorLight => _sep;
    public override Color OverflowButtonGradientBegin => _bg;
    public override Color OverflowButtonGradientMiddle => _bg;
    public override Color OverflowButtonGradientEnd => _bg;
    public override Color GripLight => _bg;
    public override Color GripDark => _bg;
    public override Color MenuItemSelected => _hover;
    public override Color MenuItemSelectedGradientBegin => _hover;
    public override Color MenuItemSelectedGradientEnd => _hover;
    public override Color MenuItemBorder => _border;
    public override Color MenuItemPressedGradientBegin => _hover;
    public override Color MenuItemPressedGradientMiddle => _hover;
    public override Color MenuItemPressedGradientEnd => _hover;
    public override Color MenuStripGradientBegin => _bg;
    public override Color MenuStripGradientEnd => _bg;
    public override Color MenuBorder => _border;
    public override Color ToolStripDropDownBackground => Color.FromArgb(37, 37, 38);
    public override Color ImageMarginGradientBegin => Color.FromArgb(37, 37, 38);
    public override Color ImageMarginGradientMiddle => Color.FromArgb(37, 37, 38);
    public override Color ImageMarginGradientEnd => Color.FromArgb(37, 37, 38);
}

internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable()) { }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var item = e.Item;
        var g = e.Graphics;
        if (item.Selected || item.Pressed)
        {
            using var b = new SolidBrush(Color.FromArgb(62, 62, 64));
            g.FillRectangle(b, new Rectangle(Point.Empty, item.Size));
        }
        else
        {
            using var b = new SolidBrush(Color.FromArgb(37, 37, 38));
            g.FillRectangle(b, new Rectangle(Point.Empty, item.Size));
        }
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = Color.FromArgb(212, 212, 212);
        base.OnRenderItemText(e);
    }
}

// Simple extension helper
internal static class Extensions
{
    public static T Also<T>(this T obj, Action<T> action) { action(obj); return obj; }
}
