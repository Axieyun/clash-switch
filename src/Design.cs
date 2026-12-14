using System;
using System.Drawing;
using System.Windows.Forms;

namespace ClashSwitch
{
    /// <summary>
    /// 主题定义。
    ///
    /// 原来是 static readonly 的 Palette，切换主题必须重启。
    /// 改成实例 + 运行时遍历控件重刷，可以动态切换深浅色。
    /// </summary>
    internal class Theme
    {
        public string Name;

        // 背景层次（深色：越上层越亮；亮色：越上层越浅）
        public Color Bg0, Bg1, Bg2, Bg3, Bg4;

        // 文字层次
        public Color TextPrimary, TextSecondary, TextMuted;

        // 语义色
        public Color Success, SuccessDim;
        public Color Warning, WarningDim;
        public Color Danger, DangerDim;
        public Color Info, InfoDim;

        // 按钮
        public Color Primary, PrimaryHover, PrimaryPress;
        public Color Secondary, SecondaryHover, SecondaryPress;

        public int Radius;

        // -----------------------------------------------------------------
        // 深色（默认）—— VS Code Dark+ / GitHub Dark
        // -----------------------------------------------------------------
        public static Theme Dark()
        {
            return new Theme
            {
                Name = "dark",
                Bg0 = Color.FromArgb(24, 26, 31),
                Bg1 = Color.FromArgb(32, 35, 41),
                Bg2 = Color.FromArgb(42, 46, 54),
                Bg3 = Color.FromArgb(54, 59, 68),
                Bg4 = Color.FromArgb(68, 74, 85),

                TextPrimary = Color.FromArgb(232, 235, 240),
                TextSecondary = Color.FromArgb(158, 166, 178),
                TextMuted = Color.FromArgb(108, 116, 128),

                Success = Color.FromArgb(94, 200, 138),
                SuccessDim = Color.FromArgb(40, 78, 56),
                Warning = Color.FromArgb(226, 178, 84),
                WarningDim = Color.FromArgb(74, 60, 30),
                Danger = Color.FromArgb(232, 106, 96),
                DangerDim = Color.FromArgb(78, 40, 38),
                Info = Color.FromArgb(96, 165, 226),
                InfoDim = Color.FromArgb(36, 60, 84),

                Primary = Color.FromArgb(56, 142, 92),
                PrimaryHover = Color.FromArgb(68, 164, 108),
                PrimaryPress = Color.FromArgb(44, 118, 76),
                Secondary = Color.FromArgb(58, 96, 148),
                SecondaryHover = Color.FromArgb(70, 114, 172),
                SecondaryPress = Color.FromArgb(46, 78, 122),

                Radius = 6,
            };
        }

        // -----------------------------------------------------------------
        // 亮色 —— GitHub Light / Notion
        // -----------------------------------------------------------------
        public static Theme Light()
        {
            return new Theme
            {
                Name = "light",
                Bg0 = Color.FromArgb(245, 246, 248),
                Bg1 = Color.FromArgb(255, 255, 255),
                Bg2 = Color.FromArgb(240, 242, 245),
                Bg3 = Color.FromArgb(230, 233, 238),
                Bg4 = Color.FromArgb(196, 202, 212),

                TextPrimary = Color.FromArgb(28, 32, 38),
                TextSecondary = Color.FromArgb(84, 92, 104),
                TextMuted = Color.FromArgb(132, 140, 152),

                Success = Color.FromArgb(22, 128, 72),
                SuccessDim = Color.FromArgb(214, 240, 224),
                Warning = Color.FromArgb(158, 106, 12),
                WarningDim = Color.FromArgb(252, 240, 210),
                Danger = Color.FromArgb(190, 48, 42),
                DangerDim = Color.FromArgb(252, 222, 220),
                Info = Color.FromArgb(24, 96, 168),
                InfoDim = Color.FromArgb(214, 232, 250),

                Primary = Color.FromArgb(40, 128, 84),
                PrimaryHover = Color.FromArgb(52, 148, 100),
                PrimaryPress = Color.FromArgb(32, 108, 70),
                Secondary = Color.FromArgb(44, 86, 138),
                SecondaryHover = Color.FromArgb(56, 104, 162),
                SecondaryPress = Color.FromArgb(34, 70, 114),

                Radius = 6,
            };
        }

        public static Theme ByName(string name)
        {
            return string.Equals(name, "light", StringComparison.OrdinalIgnoreCase)
                ? Light() : Dark();
        }
    }

    /// <summary>当前主题（运行时可换）</summary>
    internal static class Skin
    {
        static Theme _cur = Theme.Dark();

        public static Theme Cur
        {
            get { return _cur; }
        }

        public static void Apply(Theme t)
        {
            _cur = t ?? Theme.Dark();
        }
    }

    /// <summary>尺寸与间距 —— 统一 4px 网格</summary>
    internal static class Metrics
    {
        public const int Gap = 8;
        public const int GapHalf = 4;
        public const int GapDouble = 16;
        public const int RowHeight = 26;
        public const int ButtonHeight = 28;
        public const int BigButtonHeight = 56;
        public const int Padding = 14;

        public const int MinW = 900;
        public const int MinH = 620;
        public const int StatusSectionH = 236;
        public const int ActionSectionH = 292;
        public const int LogSectionMinH = 172;

        public static Size FitToScreen(Rectangle work, int dpi = 96)
        {
            double scale = dpi / 96.0;
            return new Size(Math.Min((int)(1120 * scale), Math.Max(1, work.Width - (int)(32 * scale))),
                            Math.Min((int)(960 * scale), Math.Max(1, work.Height - (int)(40 * scale))));
        }
    }

    /// <summary>字体阶梯</summary>
    internal static class Fonts
    {
        const string Family = "Microsoft YaHei UI";
        public static readonly Font Title = new Font(Family, 15f, FontStyle.Bold);
        public static readonly Font BigButton = new Font(Family, 12f, FontStyle.Bold);
        public static readonly Font Body = new Font(Family, 9f);
        public static readonly Font Small = new Font(Family, 8f);
        public static readonly Font Mono = new Font("Consolas", 9f);
        public static readonly Font Symbol = new Font(Family, 11f, FontStyle.Bold);
    }
}
