using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ClashSwitch
{
    public partial class MainForm : Form
    {
        // ---- 状态显示 ----
        Label _vExe, _vDir, _vTun, _vDns, _vStack, _vTz, _vLang, _vExit;
        Button _btnHideExit;
        Button _btnDnsLeak;
        Button _btnIpRisk;
        Button _btnNodeScan;
        Button _btnTutorial;
        Button _btnClaudeExit;
        Button _btnV6Off, _btnV6On, _btnV6Doc;
        Label _lblV6;
        Badge _badgeTun, _badgeDns;
        TrayIcon _tray;
        bool _reallyExit;

        /// <summary>用户上次主动切换到的模式（自动修复靠它判断意图，不受配置被改坏影响）</summary>
        SwitchMode _lastMode = SwitchMode.Proxy;

        /// <summary>
        /// 收进托盘前记住的正常窗口位置。
        /// 最小化时 Bounds 会变成 (-32000,-32000)，恢复时必须靠这个还原。
        /// </summary>
        Rectangle _restoreBounds = Rectangle.Empty;

        /// <summary>给托盘恢复逻辑读取的记忆位置</summary>
        internal Rectangle RestoreBoundsHint { get { return _restoreBounds; } }
        Button _btnTheme;
        PulseDot _pulseWatch;

        // ---- 操作 ----
        Button _btnProxy, _btnLocal, _btnRefresh, _btnOpenDir, _btnElevate;
        CheckBox _chkTz, _chkLang, _chkHttpOnly, _chkNoRestart;
        TextBox _txtCountry;

        // ---- WebRTC / 巡查 ----
        ComboBox _cmbWebRtc, _cmbInterval;
        Button _btnWebRtcTest;
        CheckBox _chkWatch, _chkAutoHeal;
        Label _lblWatch, _lblWebRtcHelp;
        System.Windows.Forms.Timer _watchTimer;
        readonly HashSet<string> _alertKeys = new HashSet<string>();

        // ---- 日志 ----
        RichTextBox _log;
        Button _btnDiagnose, _btnClearLog, _btnDnsTest;
        ToolTip _tips;

        // ---- 缓存 ----
        ExitInfo _exit;
        string _exitError;
        string _diagKey = "";

        public MainForm()
        {
            Core.LoadSettings();          // 必须在 BuildUI 之前
            Skin.Apply(Theme.ByName(Core.ThemeName));   // 主题也要在 BuildUI 之前
            BuildWindow();
            BuildStatusSection();
            BuildActionSection();
            BuildLogSection();
            BuildStatusBar();

            Load += OnLoaded;
            FormClosing += OnFormClosing;
            Resize += (s, e) =>
            {
                if (WindowState == FormWindowState.Minimized) HideToTray();
            };
        }

        // =====================================================================
        // 窗口骨架
        // =====================================================================
        void BuildWindow()
        {
            Text = "Clash 一键切换";
            // 动态算尺寸，不要超过屏幕可用区域
            Size = Metrics.FitToScreen();
            MinimumSize = new Size(Metrics.MinW, Metrics.MinH);
            StartPosition = FormStartPosition.CenterScreen;
            // 如果屏幕真的很小，至少保证不超出
            MaximizedBounds = Screen.PrimaryScreen.WorkingArea;
            Font = Fonts.Body;
            BackColor = Skin.Cur.Bg0;
            ForeColor = Skin.Cur.TextPrimary;
            DoubleBuffered = true;
        }

        void BuildStatusBar()
        {
            var bar = new StatusStrip
            {
                BackColor = Skin.Cur.Bg1,
                ForeColor = Skin.Cur.TextMuted,
                SizingGrip = true,
            };
            _statusLabel = new ToolStripStatusLabel("就绪") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            bar.Items.Add(_statusLabel);
            Controls.Add(bar);
        }
        ToolStripStatusLabel _statusLabel;

        // =====================================================================
        // 状态区
        // =====================================================================
        void BuildStatusSection()
        {
            var sec = UI.Section("当前状态", Metrics.Gap, Metrics.Gap,
                ClientSize.Width - Metrics.Gap * 3, 8 * Metrics.RowHeight + Metrics.Padding * 2);
            Controls.Add(sec);

            int y = Metrics.Padding;
            int labelX = Metrics.Padding;
            // 88 → 108：原来「浏览器语言」5 个字放不下，
            // Label 会裁掉首字符（显示成「览器语言」或首字缺笔画）。
            int valueX = Metrics.Padding + 108;
            int valueW = sec.Width - valueX - Metrics.Padding - 92;

            _vExe = Row(sec, "Clash 程序", labelX, valueX, ref y, valueW);
            _vDir = Row(sec, "配置目录", labelX, valueX, ref y, valueW);

            // TUN 行用徽章
            sec.Controls.Add(UI.Caption("TUN", labelX, y));
            _badgeTun = new Badge
            {
                Location = new Point(valueX, y + 2),
                Size = new Size(72, 20),
            };
            sec.Controls.Add(_badgeTun);
            _vTun = UI.Value(valueX + 80, y, valueW - 80);
            sec.Controls.Add(_vTun);
            y += Metrics.RowHeight;

            // DNS 行用徽章
            sec.Controls.Add(UI.Caption("DNS", labelX, y));
            _badgeDns = new Badge
            {
                Location = new Point(valueX, y + 2),
                Size = new Size(96, 20),
            };
            sec.Controls.Add(_badgeDns);
            _vDns = UI.Value(valueX + 104, y, valueW - 104);
            sec.Controls.Add(_vDns);
            y += Metrics.RowHeight;

            _vStack = Row(sec, "TUN 栈", labelX, valueX, ref y, valueW);
            _vTz = Row(sec, "系统时区", labelX, valueX, ref y, valueW);
            _vLang = Row(sec, "浏览器语言", labelX, valueX, ref y, valueW);
            _vExit = Row(sec, "出口 IP", labelX, valueX, ref y, valueW);

            _btnHideExit = UI.Button(Core.HideExitIp ? "显示" : "隐藏",
                sec.Width - 92, Metrics.Padding + 7 * Metrics.RowHeight, 78, 22);
            _btnHideExit.Click += (s, e) => ToggleExitVisibility();
            sec.Controls.Add(_btnHideExit);
        }

        Label Row(Panel parent, string caption, int labelX, int valueX, ref int y, int valueW)
        {
            parent.Controls.Add(UI.Caption(caption, labelX, y));
            var v = UI.Value(valueX, y, valueW);
            parent.Controls.Add(v);
            y += Metrics.RowHeight;
            return v;
        }

        // =====================================================================
        // 操作区
        // =====================================================================
        void BuildActionSection()
        {
            const int h = 250;
            var sec = UI.Section("操作", Metrics.Gap, 246,
                ClientSize.Width - Metrics.Gap * 3, h);
            Controls.Add(sec);

            int y = Metrics.Padding + 6;
            const int bigW = 250;

            _btnProxy = new FlatButton(Skin.Cur.Primary, Skin.Cur.PrimaryHover,
                Color.FromArgb(44, 118, 76))
            {
                Text = "全局 TUN 模式",
                Location = new Point(Metrics.Padding, y),
                Size = new Size(bigW, Metrics.BigButtonHeight),
                Font = Fonts.BigButton,
            };
            _btnProxy.Click += async (s, e) => await RunSwitchAsync(SwitchMode.Proxy);
            sec.Controls.Add(_btnProxy);

            _btnLocal = new FlatButton(Skin.Cur.Secondary, Skin.Cur.SecondaryHover,
                Color.FromArgb(46, 78, 122))
            {
                Text = "本地直连模式",
                Location = new Point(Metrics.Padding + bigW + Metrics.Gap, y),
                Size = new Size(bigW, Metrics.BigButtonHeight),
                Font = Fonts.BigButton,
            };
            _btnLocal.Click += async (s, e) => await RunSwitchAsync(SwitchMode.Local);
            sec.Controls.Add(_btnLocal);

            int rx = Metrics.Padding + (bigW + Metrics.Gap) * 2;
            _btnRefresh = UI.Button("刷新状态", rx, y, 110, Metrics.BigButtonHeight);
            _btnRefresh.Click += (s, e) => RefreshStatus();
            sec.Controls.Add(_btnRefresh);

            _btnOpenDir = UI.Button("打开配置目录", rx + 118, y, 110, Metrics.BigButtonHeight);
            _btnOpenDir.Click += (s, e) => OpenConfigDir();
            sec.Controls.Add(_btnOpenDir);

            // 模式说明
            int hintY = y + Metrics.BigButtonHeight + 2;
            sec.Controls.Add(Hint("零国内 DNS + TUN/gvisor + 时区语言对齐", Metrics.Padding, hintY, bigW));
            sec.Controls.Add(Hint("国内 DNS + 北京时区 + 浏览器中文", Metrics.Padding + bigW + Metrics.Gap, hintY, bigW));

            // 选项行
            int optY = hintY + 22;
            _chkTz = UI.Check("不改系统时区", Metrics.Padding, optY, 130);
            _chkLang = UI.Check("不改浏览器语言", Metrics.Padding + 136, optY, 150);
            _chkHttpOnly = UI.Check("界面保持中文（只改 HTTP 头）", Metrics.Padding + 292, optY, 250);
            _chkNoRestart = UI.Check("不重启 Clash", Metrics.Padding + 548, optY, 130);
            sec.Controls.AddRange(new Control[] { _chkTz, _chkLang, _chkHttpOnly, _chkNoRestart });

            // 手动国家
            int cty = optY + 30;
            sec.Controls.Add(UI.Caption("手动指定国家", Metrics.Padding, cty, 84));
            _txtCountry = UI.Text(Metrics.Padding + 88, cty, 56);
            _txtCountry.MaxLength = 2;
            _txtCountry.CharacterCasing = CharacterCasing.Upper;
            sec.Controls.Add(_txtCountry);
            sec.Controls.Add(Hint("两位代码，如 JP / KR / US，留空自动探测", Metrics.Padding + 150, cty + 3, 300));

            // WebRTC 行
            int wr = cty + 32;
            sec.Controls.Add(UI.Caption("WebRTC", Metrics.Padding, wr, 60));
            _cmbWebRtc = UI.Combo(Metrics.Padding + 64, wr, 216);
            _cmbWebRtc.Items.AddRange(new object[]
            {
                "不设策略（会泄漏）",
                "默认（对照用）",
                "只挡内网 IP",
                "全开（最宽松）",
                "★ 禁止非代理 UDP（推荐）",
            });
            _cmbWebRtc.SelectedIndex = Core.WebRtcModeToIndex(Core.WebRtcSetting);
            _cmbWebRtc.SelectedIndexChanged += (s, e) => ApplyWebRtc();
            sec.Controls.Add(_cmbWebRtc);

            _lblWebRtcHelp = new Label
            {
                Text = "?",
                Location = new Point(Metrics.Padding + 286, wr + 2),
                Size = new Size(18, 20),
                ForeColor = Skin.Cur.Info,
                Font = Fonts.Symbol,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Help,
            };
            sec.Controls.Add(_lblWebRtcHelp);

            _btnWebRtcTest = UI.Button("检测", Metrics.Padding + 310, wr, 56, 24);
            _btnWebRtcTest.Click += async (s, e) => await RunWebRtcTestAsync();
            sec.Controls.Add(_btnWebRtcTest);

            _chkWatch = UI.Check("持续巡查", Metrics.Padding + 380, wr + 1, 84);
            _chkWatch.CheckedChanged += (s, e) => ToggleWatch();
            sec.Controls.Add(_chkWatch);

            _pulseWatch = new PulseDot
            {
                Location = new Point(Metrics.Padding + 466, wr + 6),
            };
            sec.Controls.Add(_pulseWatch);

            _lblWatch = new Label
            {
                Text = "未启动",
                Location = new Point(Metrics.Padding + 482, wr + 3),
                Size = new Size(124, 20),
                ForeColor = Skin.Cur.TextMuted,
                Font = Fonts.Small,
            };
            sec.Controls.Add(_lblWatch);

            sec.Controls.Add(UI.Caption("间隔", Metrics.Padding + 600, wr + 3, 40));
            _cmbInterval = UI.Combo(Metrics.Padding + 640, wr, 78);
            _cmbInterval.Items.AddRange(new object[] { "30 秒", "1 分钟", "5 分钟", "15 分钟" });
            _cmbInterval.SelectedIndex = Math.Max(0, Math.Min(3, Core.WatchIntervalIndex));
            _cmbInterval.SelectedIndexChanged += (s, e) =>
            {
                Core.WatchIntervalIndex = _cmbInterval.SelectedIndex;
                Core.SaveSettings();   // 构造期，日志区还没建好，失败就算了
                if (_chkWatch.Checked) StartWatch();
            };
            sec.Controls.Add(_cmbInterval);

            // 自动修复开关（巡查发现问题时自动改配置，限频 5 分钟/项）
            _chkAutoHeal = UI.Check("自动修复", Metrics.Padding + 730, wr + 1, 84);
            _chkAutoHeal.Checked = Core.AutoHealEnabled;
            _chkAutoHeal.CheckedChanged += (s, e) =>
            {
                Core.AutoHealEnabled = _chkAutoHeal.Checked;
                AutoHeal.Reset();                       // 清掉冷却状态
                Core.SaveSettings();
                Log(Core.AutoHealEnabled
                    ? "自动修复已开启：巡查发现配置被改回时自动修正"
                    : "自动修复已关闭：巡查只报告不修改",
                    Skin.Cur.TextMuted);
            };
            sec.Controls.Add(_chkAutoHeal);

            // 单项还原行
            int ry = wr + 32;
            sec.Controls.Add(UI.Caption("单项还原", Metrics.Padding, ry, 62));
            var restores = new[]
            {
                Tuple.Create("时区→北京", Core.RestoreTarget.Timezone, 86),
                Tuple.Create("语言→系统", Core.RestoreTarget.Language, 86),
                Tuple.Create("WebRTC 关闭", Core.RestoreTarget.WebRtc, 100),
                Tuple.Create("DNS→国内", Core.RestoreTarget.Dns, 86),
                Tuple.Create("关 TUN", Core.RestoreTarget.Tun, 74),
                Tuple.Create("关系统代理", Core.RestoreTarget.Proxy, 88),
            };
            int bx = Metrics.Padding + 68;
            foreach (var r in restores)
            {
                var btn = UI.Button(r.Item1, bx, ry, r.Item3, 24);
                var target = r.Item2;
                btn.Click += (s, e) => DoRestore(target);
                sec.Controls.Add(btn);
                bx += r.Item3 + 6;
            }

            // 实测按钮组
            var probeY = ry + 28;
            _btnDnsLeak = UI.Button("实测 DNS 泄露", Metrics.Padding + 68, probeY, 116, 24);
            _btnDnsLeak.BackColor = Skin.Cur.InfoDim;
            _btnDnsLeak.ForeColor = Skin.Cur.Info;
            _btnDnsLeak.Click += async (s, e) => await RunDnsLeakTestAsync();
            sec.Controls.Add(_btnDnsLeak);

            _btnIpRisk = UI.Button("出口 IP 画像", Metrics.Padding + 190, probeY, 106, 24);
            _btnIpRisk.BackColor = Skin.Cur.SuccessDim;
            _btnIpRisk.ForeColor = Skin.Cur.Success;
            _btnIpRisk.Click += async (s, e) => await RunIpRiskAsync();
            sec.Controls.Add(_btnIpRisk);

            _btnClaudeExit = UI.Button("Claude 出口", Metrics.Padding + 302, probeY, 92, 24);
            _btnClaudeExit.BackColor = Skin.Cur.WarningDim;
            _btnClaudeExit.ForeColor = Skin.Cur.Warning;
            _btnClaudeExit.Click += async (s, e) => await RunClaudeExitAsync();
            sec.Controls.Add(_btnClaudeExit);

            _btnNodeScan = UI.Button("节点体检", Metrics.Padding + 400, probeY, 76, 24);
            _btnNodeScan.BackColor = Skin.Cur.InfoDim;
            _btnNodeScan.ForeColor = Skin.Cur.Info;
            _btnNodeScan.Click += (s, e) => ToggleNodeScan();
            sec.Controls.Add(_btnNodeScan);

            var lblProbe = Hint("机房/住宅 · 真实解析器 · Claude 线路",
                Metrics.Padding + 484, probeY + 4, 340);
            sec.Controls.Add(lblProbe);

            // ---- IPv6 开关行 ----
            var v6Y = probeY + 30;
            sec.Controls.Add(UI.Caption("IPv6", Metrics.Padding, v6Y + 4, 60));

            _lblV6 = new Label
            {
                Text = "…",
                Location = new Point(Metrics.Padding + 60, v6Y + 4),
                Size = new Size(230, 22),
                ForeColor = Skin.Cur.TextMuted,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = false,
                UseCompatibleTextRendering = false,
                Padding = new Padding(3, 0, 0, 0),
            };
            sec.Controls.Add(_lblV6);

            _btnV6Off = UI.Button("关闭", Metrics.Padding + 296, v6Y, 68, 24);
            _btnV6Off.BackColor = Skin.Cur.DangerDim;
            _btnV6Off.ForeColor = Skin.Cur.Danger;
            _btnV6Off.Click += async (s, e) => await ToggleIpv6Async(false);
            sec.Controls.Add(_btnV6Off);

            _btnV6On = UI.Button("恢复", Metrics.Padding + 368, v6Y, 68, 24);
            _btnV6On.BackColor = Skin.Cur.SuccessDim;
            _btnV6On.ForeColor = Skin.Cur.Success;
            _btnV6On.Click += async (s, e) => await ToggleIpv6Async(true);
            sec.Controls.Add(_btnV6On);

            _btnV6Doc = UI.Button("为什么要关？", Metrics.Padding + 440, v6Y, 96, 24);
            _btnV6Doc.BackColor = Skin.Cur.InfoDim;
            _btnV6Doc.ForeColor = Skin.Cur.Info;
            _btnV6Doc.Click += (s, e) => Ipv6Doc.Show(this);
            sec.Controls.Add(_btnV6Doc);

            sec.Controls.Add(Hint("只关物理网卡，Clash 的 TUN 不动（机场 IPv6 节点仍可用）",
                Metrics.Padding + 542, v6Y + 4, 380));

            // 操作区变高了
            sec.Size = new Size(sec.Width, 312);

            // 操作区高度要够
            sec.Size = new Size(sec.Width, 282);
        }

        static Label Hint(string text, int x, int y, int w)
        {
            return new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 18),
                ForeColor = Skin.Cur.TextMuted,
                Font = Fonts.Small,
                // 不用 AutoEllipsis —— 它会裁掉首字符（见 UiKit.Caption 的注释）
                AutoEllipsis = false,
            };
        }

        // =====================================================================
        // 日志区
        // =====================================================================
        void BuildLogSection()
        {
            // 日志区占满剩余高度。
            // 不能用 Metrics.WindowH（那是「期望」尺寸），
            // 必须用窗口实际高度 —— 小屏上窗口被压缩过。
            int top = 566;
            int h = Math.Max(120, ClientSize.Height - top - Metrics.Gap * 2);
            var sec = UI.Section("日志", Metrics.Gap, top,
                ClientSize.Width - Metrics.Gap * 3, h);
            sec.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(sec);

            _log = new RichTextBox
            {
                Location = new Point(Metrics.Padding, 22),
                Size = new Size(sec.Width - Metrics.Padding * 2, h - 62),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Skin.Cur.Bg0,
                ForeColor = Skin.Cur.TextSecondary,
                Font = Fonts.Mono,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                DetectUrls = false,
            };
            sec.Controls.Add(_log);

            int by = h - 34;

            // 教程按钮放最左边，醒目且不和其它按钮挤
            _btnTutorial = UI.Button("📖 使用教程", Metrics.Padding, by, 100, 24);
            _btnTutorial.BackColor = Skin.Cur.InfoDim;
            _btnTutorial.ForeColor = Skin.Cur.Info;
            _btnTutorial.Click += (s, e) => Tutorial.Show(this);
            sec.Controls.Add(_btnTutorial);

            _btnDiagnose = UI.Button("诊断", sec.Width - 348, by, 72, 24);
            _btnDiagnose.Click += (s, e) => RunDiagnosis(true);
            sec.Controls.Add(_btnDiagnose);

            _btnElevate = UI.Button("以管理员身份重启", sec.Width - 268, by, 128, 24);
            _btnElevate.BackColor = Skin.Cur.WarningDim;
            _btnElevate.ForeColor = Skin.Cur.Warning;
            _btnElevate.Click += (s, e) => RelaunchElevated();
            sec.Controls.Add(_btnElevate);

            _btnDnsTest = UI.Button("DNS 检测", sec.Width - 132, by, 84, 24);
            _btnDnsTest.Click += (s, e) => OpenUrl("https://ip.net.coffee/dns/");
            sec.Controls.Add(_btnDnsTest);

            _btnTheme = UI.Button(Core.ThemeName == "dark" ? "亮色" : "暗色",
                sec.Width - 396, by, 44, 24);
            _btnTheme.Click += (s, e) => ToggleTheme();
            sec.Controls.Add(_btnTheme);

            _btnClearLog = UI.Button("清空", sec.Width - 42, by, 42, 24);
            _btnClearLog.Click += (s, e) => _log.Clear();
            sec.Controls.Add(_btnClearLog);

            foreach (var b in new[] { _btnDiagnose, _btnElevate, _btnDnsTest, _btnClearLog, _btnTheme })
                b.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

            _btnTutorial.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        }
    }
}