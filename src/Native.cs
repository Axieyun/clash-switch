using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClashSwitch
{
    internal static class Native
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Let Windows own the whole frame, including the title bar and resize grip.
        // Earlier Windows versions ignore the unsupported corner preference.
        public static void RoundCorners(Form form)
        {
            int round = 2;
            try { DwmSetWindowAttribute(form.Handle, 33, ref round, sizeof(int)); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr window);

        internal static int WindowDpi(Control window)
        {
            try {
                int dpi = (int)GetDpiForWindow(window.Handle);
                if (dpi > 0) return dpi;
            } catch (EntryPointNotFoundException) { }
            using (var g = window.CreateGraphics()) return (int)g.DpiX;
        }

        // ---- 标题栏跟随主题 ----
        const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;   // Win10 1809
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;       // Win10 1903+

        /// <summary>让系统标题栏跟随深色/亮色主题</summary>
        public static void SetDarkTitleBar(Form form, bool dark)
        {
            if (form == null || form.Handle == IntPtr.Zero) return;
            try
            {
                int value = dark ? 1 : 0;
                int hr = DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE,
                    ref value, sizeof(int));
                if (hr != 0)
                {
                    // 老版本 Windows 10 用 19
                    DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD,
                        ref value, sizeof(int));
                }
                // 让标题栏立即重绘
                form.Invalidate();
            }
            catch { }
        }

        // ---- 窗口拖动（无边框时需要） ----
        [DllImport("user32.dll")]
        static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        const int WM_NCLBUTTONDOWN = 0xA1;
        const int HTCAPTION = 0x2;

        public static void DragWindow(IntPtr hwnd)
        {
            try
            {
                ReleaseCapture();
                SendMessage(hwnd, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            }
            catch { }
        }
    }

    /// <summary>
    /// 缓动函数 —— 动画用
    /// </summary>
    internal static class Ease
    {
        public static double OutCubic(double t)
        {
            var f = 1 - t;
            return 1 - f * f * f;
        }

        public static double InOutCubic(double t)
        {
            return t < 0.5
                ? 4 * t * t * t
                : 1 - Math.Pow(-2 * t + 2, 3) / 2;
        }

        public static double OutBack(double t)
        {
            const double c1 = 1.70158;
            const double c3 = c1 + 1;
            return 1 + c3 * Math.Pow(t - 1, 3) + c1 * Math.Pow(t - 1, 2);
        }
    }

    /// <summary>
    /// 简单补间动画。
    ///
    /// 用一个 Timer 驱动，每帧回调 progress（0..1），结束后自动停。
    /// 不用 WPF 的 Storyboard —— 这是 WinForms，引入 WPF 太重。
    /// </summary>
    internal class Tween
    {
        readonly Timer _timer;
        readonly Action<double> _step;
        readonly Action _done;
        readonly double _durationMs;
        readonly DateTime _start;

        public Tween(int durationMs, Action<double> step, Action done = null)
        {
            _durationMs = Math.Max(1, durationMs);
            _step = step;
            _done = done;
            _start = DateTime.Now;

            _timer = new Timer { Interval = 16 };   // ~60fps
            _timer.Tick += (s, e) =>
            {
                var elapsed = (DateTime.Now - _start).TotalMilliseconds;
                var t = Math.Min(1.0, elapsed / _durationMs);
                try { _step(Ease.OutCubic(t)); }
                catch { }

                if (t >= 1.0)
                {
                    _timer.Stop();
                    _timer.Dispose();
                    if (_done != null) { try { _done(); } catch { } }
                }
            };
            _timer.Start();
        }

        /// <summary>淡入控件（改 Opacity 需要分层窗口，这里用 BackColor 混合模拟）</summary>
        public static void FadeIn(Control c, int durationMs = 220)
        {
            if (c == null || c.IsDisposed) return;
            var target = c.BackColor;
            var from = Blend(target, Color.Black, 0.35);
            c.BackColor = from;

            new Tween(durationMs, p =>
            {
                if (c.IsDisposed) return;
                c.BackColor = Blend(from, target, p);
            });
        }

        public static Color Blend(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }
}
