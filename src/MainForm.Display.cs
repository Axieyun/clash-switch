using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClashSwitch
{
    public partial class MainForm
    {
        // Keep a 96-DPI original. Repeated moves between monitors must not accumulate rounding.
        readonly Dictionary<Control, Rectangle> _logicalBounds = new Dictionary<Control, Rectangle>();
        readonly Dictionary<Control, Font> _logicalFonts = new Dictionary<Control, Font>();
        readonly Dictionary<Tuple<int,Font>, Font> _displayFonts = new Dictionary<Tuple<int,Font>, Font>();
        int _displayDpi = 96;
        bool _changingDpi;

        int Px(int value) { return (int)Math.Round(value * _displayDpi / 96.0, MidpointRounding.AwayFromZero); }

        void InitializeDisplay()
        {
            foreach (var panel in new[] { _secStatus, _secAction, _secLog }) {
                foreach (Control child in panel.Controls) {
                    _logicalBounds.Add(child, child.Bounds);
                    _logicalFonts.Add(child, child is Badge ? Fonts.Small : child.Font);
                }
            }
            int dpi = Native.WindowDpi(this);
            var area = Screen.FromHandle(Handle).WorkingArea;
            var size = Metrics.FitToScreen(area, dpi);
            ApplyDisplay(dpi, new Rectangle(area.X + (area.Width - size.Width) / 2,
                                            area.Y + (area.Height - size.Height) / 2, size.Width, size.Height), area);
        }

        Font DisplayFont(Font original)
        {
            Font f;
            var key = Tuple.Create(_displayDpi, original);
            if (!_displayFonts.TryGetValue(key, out f)) {
                f = new Font(original.FontFamily, original.SizeInPoints * _displayDpi / 72f,
                             original.Style, GraphicsUnit.Pixel);
                _displayFonts.Add(key, f);
            }
            return f;
        }

        void ApplyDisplay(int dpi, Rectangle bounds, Rectangle work)
        {
            if (_changingDpi || dpi <= 0) return;
            _changingDpi = true;
            SuspendLayout();
            try {
                _displayDpi = dpi;
                _upper.AutoScrollPosition = Point.Empty;
                MinimumSize = new Size(Math.Min(Px(Metrics.MinW), work.Width), Math.Min(Px(Metrics.MinH), work.Height));
                if (WindowState == FormWindowState.Normal) {
                    bounds.Width = Math.Max(MinimumSize.Width, Math.Min(work.Width, bounds.Width));
                    bounds.Height = Math.Max(MinimumSize.Height, Math.Min(work.Height, bounds.Height));
                    bounds.X = Math.Max(work.Left, Math.Min(work.Right - bounds.Width, bounds.X));
                    bounds.Y = Math.Max(work.Top, Math.Min(work.Bottom - bounds.Height, bounds.Y));
                    Bounds = bounds;
                }
                Font = DisplayFont(Fonts.Body);
                _statusBar.Font = _statusLabel.Font = Font;
                _statusBar.AutoSize = false;
                _statusBar.Height = Px(24);
                foreach (var panel in new[] { _secStatus, _secAction, _secLog }) panel.Font = DisplayFont(Fonts.Small);
                foreach (var item in _logicalBounds) {
                    var c = item.Key;
                    var r = item.Value;
                    c.Font = DisplayFont(_logicalFonts[c]);
                    c.SetBounds(Px(r.X), Px(r.Y), Px(r.Width), Px(r.Height));
                }
            } finally {
                _changingDpi = false;
                ResumeLayout(true);
            }
            Relayout();
            Invalidate(true);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SuggestedRect { public int Left, Top, Right, Bottom; }

        protected override void WndProc(ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0;
            if (m.Msg == WM_DPICHANGED && m.LParam != IntPtr.Zero && _logicalBounds != null && _logicalBounds.Count > 0) {
                var r = (SuggestedRect)Marshal.PtrToStructure(m.LParam, typeof(SuggestedRect));
                var proposed = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                ApplyDisplay((int)(m.WParam.ToInt64() & 0xffff), proposed, Screen.FromRectangle(proposed).WorkingArea);
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && _displayFonts != null) {
                foreach (var font in _displayFonts.Values) font.Dispose();
                _displayFonts.Clear();
            }
        }
    }
}
