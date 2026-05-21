using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace DellBiosTool.Controls;

public sealed class HexViewControl : Control
{
    // ── Colors ─────────────────────────────────────────────────────────────
    private static readonly Color ColBg = Color.FromArgb(30, 30, 30);
    private static readonly Color ColBgAlt = Color.FromArgb(25, 25, 25);
    private static readonly Color ColOffset = Color.FromArgb(86, 156, 214);
    private static readonly Color ColHex = Color.FromArgb(212, 212, 212);
    private static readonly Color ColHexSep = Color.FromArgb(100, 100, 100);
    private static readonly Color ColAscii = Color.FromArgb(78, 201, 176);
    private static readonly Color ColHighBg = Color.FromArgb(0, 80, 180);
    private static readonly Color ColHighFg = Color.White;
    private static readonly Color ColHeader = Color.FromArgb(50, 50, 50);
    private static readonly Color ColHeaderFg = Color.FromArgb(150, 150, 150);

    private const int BytesPerLine = 16;
    private const int HeaderHeight = 18;

    private byte[]? _data;
    private long _dataOffset;   // offset within the full BIOS where _data starts (for display)
    private long _highlightStart = -1;
    private long _highlightLength;
    private int _firstLine;
    private Font _font = new("Courier New", 9f, FontStyle.Regular, GraphicsUnit.Point);
    private int _lineHeight;
    private int _charWidth;
    private VScrollBar _vscroll;

    // Layout columns (in chars from left margin)
    private int _offsetCol;  // px start of offset area
    private int _hexCol;     // px start of hex area
    private int _asciiCol;   // px start of ascii area
    private int _leftMargin = 4;

    public HexViewControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = ColBg;
        ForeColor = ColHex;

        _vscroll = new VScrollBar
        {
            Dock = DockStyle.Right,
            SmallChange = 1,
            LargeChange = 16
        };
        _vscroll.Scroll += (s, e) =>
        {
            _firstLine = _vscroll.Value;
            Invalidate();
        };
        Controls.Add(_vscroll);

        MeasureFont();
        MouseWheel += OnMouseWheel;
        SizeChanged += (s, e) => UpdateScrollBar();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public byte[]? Data
    {
        get => _data;
        set
        {
            _data = value;
            _firstLine = 0;
            _highlightStart = -1;
            UpdateScrollBar();
            Invalidate();
        }
    }

    /// <summary>The BIOS offset where this data starts (for offset column display).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public long DataOffset
    {
        get => _dataOffset;
        set { _dataOffset = value; Invalidate(); }
    }

    public void Highlight(long start, long length)
    {
        _highlightStart = start;
        _highlightLength = length;

        // Scroll so the highlighted region is visible
        if (_data != null && start >= 0 && _lineHeight > 0)
        {
            int targetLine = (int)(start / BytesPerLine);
            int visibleLines = VisibleLines;
            if (targetLine < _firstLine || targetLine >= _firstLine + visibleLines)
            {
                _firstLine = Math.Max(0, targetLine - visibleLines / 2);
                _vscroll.Value = Math.Min(_firstLine, Math.Max(0, _vscroll.Maximum - _vscroll.LargeChange));
            }
        }
        Invalidate();
    }

    public void ScrollToOffset(long byteOffset)
    {
        if (_lineHeight <= 0) return;
        int line = (int)(byteOffset / BytesPerLine);
        _firstLine = Math.Max(0, line - VisibleLines / 4);
        _vscroll.Value = Math.Min(_firstLine, Math.Max(0, _vscroll.Maximum - _vscroll.LargeChange + 1));
        Invalidate();
    }

    private int TotalLines => _data == null ? 0 : (int)((_data.Length + BytesPerLine - 1) / BytesPerLine);
    private int VisibleLines => _lineHeight > 0 ? (Height - HeaderHeight) / _lineHeight : 0;

    private void MeasureFont()
    {
        using var g = CreateGraphics();
        var size = g.MeasureString("W", _font);
        _charWidth = (int)Math.Ceiling(size.Width);
        _lineHeight = (int)Math.Ceiling(size.Height) + 1;
    }

    private void UpdateScrollBar()
    {
        int total = TotalLines;
        int visible = VisibleLines;
        if (total <= visible)
        {
            _vscroll.Enabled = false;
            _vscroll.Value = 0;
            _firstLine = 0;
        }
        else
        {
            _vscroll.Enabled = true;
            _vscroll.Minimum = 0;
            _vscroll.Maximum = total - 1;
            _vscroll.LargeChange = Math.Max(1, visible);
            _vscroll.SmallChange = 1;
            _vscroll.Value = Math.Min(_firstLine, total - 1);
        }
    }

    private void OnMouseWheel(object? sender, MouseEventArgs e)
    {
        int delta = -(e.Delta / 120) * 3;
        int newVal = Math.Max(0, Math.Min(_firstLine + delta, Math.Max(0, TotalLines - VisibleLines)));
        _firstLine = newVal;
        _vscroll.Value = Math.Min(_firstLine, Math.Max(0, _vscroll.Maximum - _vscroll.LargeChange + 1));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        int w = ClientRectangle.Width - _vscroll.Width;
        int h = ClientRectangle.Height;

        // Background
        using var bgBrush = new SolidBrush(ColBg);
        g.FillRectangle(bgBrush, 0, 0, w, h);

        if (_data == null || _data.Length == 0)
        {
            using var emptyBrush = new SolidBrush(Color.FromArgb(100, 100, 100));
            g.DrawString("No data loaded", _font, emptyBrush, _leftMargin, HeaderHeight + 4);
            DrawHeader(g, w);
            return;
        }

        // Calculate column positions
        // Offset: 8 hex chars  "XXXXXXXX  "
        // Hex:    "xx xx xx xx xx xx xx xx  xx xx xx xx xx xx xx xx  "
        // ASCII:  "aaaaaaaaaaaaaaaa"
        int offsetChars = 8;
        _offsetCol = _leftMargin;
        _hexCol = _offsetCol + (offsetChars + 2) * _charWidth;
        _asciiCol = _hexCol + (BytesPerLine * 3 + 2) * _charWidth;

        DrawHeader(g, w);

        using var offBrush = new SolidBrush(ColOffset);
        using var hexBrush = new SolidBrush(ColHex);
        using var asciiBrush = new SolidBrush(ColAscii);
        using var hlBgBrush = new SolidBrush(ColHighBg);
        using var hlFgBrush = new SolidBrush(ColHighFg);
        using var altBgBrush = new SolidBrush(ColBgAlt);
        using var sepBrush = new SolidBrush(ColHexSep);

        int visible = VisibleLines;

        for (int line = 0; line < visible; line++)
        {
            int lineIdx = _firstLine + line;
            long byteOffset = (long)lineIdx * BytesPerLine;
            if (byteOffset >= _data.Length) break;

            int y = HeaderHeight + line * _lineHeight;

            // Alternating row background
            if (line % 2 != 0)
                g.FillRectangle(altBgBrush, 0, y, w, _lineHeight);

            // Display offset (BIOS offset = dataOffset + byteOffset)
            long displayOff = _dataOffset + byteOffset;
            g.DrawString($"{displayOff:X8}", _font, offBrush, _offsetCol, y);

            // Hex bytes
            int bytesInLine = (int)Math.Min(BytesPerLine, _data.Length - byteOffset);
            for (int b = 0; b < bytesInLine; b++)
            {
                long absByte = byteOffset + b;
                bool highlighted = _highlightStart >= 0 &&
                                   absByte >= _highlightStart &&
                                   absByte < _highlightStart + _highlightLength;

                int hx = _hexCol + b * 3 * _charWidth;
                if (b == 8) hx += _charWidth; // extra space in middle

                int ax = _asciiCol + b * _charWidth;

                byte val = _data[absByte];
                string hexStr = val.ToString("X2");
                char asciiChar = val >= 0x20 && val <= 0x7E ? (char)val : '.';

                if (highlighted)
                {
                    g.FillRectangle(hlBgBrush, hx - 1, y, _charWidth * 2 + 1, _lineHeight);
                    g.DrawString(hexStr, _font, hlFgBrush, hx, y);
                    g.FillRectangle(hlBgBrush, ax, y, _charWidth, _lineHeight);
                    g.DrawString(asciiChar.ToString(), _font, hlFgBrush, ax, y);
                }
                else
                {
                    g.DrawString(hexStr, _font, hexBrush, hx, y);
                    g.DrawString(asciiChar.ToString(), _font, asciiBrush, ax, y);
                }
            }
        }
    }

    private void DrawHeader(Graphics g, int w)
    {
        using var headerBrush = new SolidBrush(ColHeader);
        g.FillRectangle(headerBrush, 0, 0, w, HeaderHeight);
        using var headerFgBrush = new SolidBrush(ColHeaderFg);
        g.DrawString("Offset  ", _font, headerFgBrush, _offsetCol, 1);

        if (_hexCol > 0)
        {
            for (int b = 0; b < BytesPerLine; b++)
            {
                int hx = _hexCol + b * 3 * _charWidth;
                if (b == 8) hx += _charWidth;
                g.DrawString(b.ToString("X2"), _font, headerFgBrush, hx, 1);
            }
            if (_asciiCol > 0)
                g.DrawString("0123456789ABCDEF", _font, headerFgBrush, _asciiCol, 1);
        }

        // Separator line
        using var linePen = new Pen(Color.FromArgb(60, 60, 60));
        g.DrawLine(linePen, 0, HeaderHeight - 1, w, HeaderHeight - 1);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        MeasureFont();
        UpdateScrollBar();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _font.Dispose();
        base.Dispose(disposing);
    }
}
