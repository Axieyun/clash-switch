using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using ClashSwitch;

// Both switch execution and the result readback are simulated.
// Never start the tray, startup checks or the system-changing steps of a mode switch.
sealed class DisplayTests : MainForm
{
    static readonly BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    [DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr window, [Out] int[] rect);
    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr window);
    protected override void OnLoad(EventArgs e) {}
    protected override void OnVisibleChanged(EventArgs e) {}
    protected override Core.StatusInfo ReadSwitchStatus() {
        return new Core.StatusInfo { TunConfigEnabled=true, TunAdapterExists=true, TunState="开启", AutoRoute="开启" };
    }
    bool response;
    int clicks;
    protected override bool ExecuteSwitch(SwitchMode mode, SwitchOptions opts, Action<string> log)
    {
        clicks++;
        Thread.Sleep(120);
        return response;
    }
    T Field<T>(string name) { return (T)typeof(MainForm).GetField(name,flags).GetValue(this); }
    Control C(string name) { return Field<Control>("_"+name); }
    void Call(string name, params object[] args) { typeof(MainForm).GetMethod(name,flags).Invoke(this,args); }
    static void Assert(bool ok, string note) { if (!ok) throw new Exception(note); }
    void CheckLayout()
    {
        PerformLayout();
        Call("Relayout");
        int dpi=Field<int>("_displayDpi");
        int[] box=new int[4];
        Assert(GetWindowRgnBox(Handle,box)==0,"unexpected window region");
        var log=C("secLog"); var bar=C("statusBar");
        Assert(log.Bottom<=bar.Top && bar.Bottom<=ClientSize.Height && bar.Top>0,"status hidden");
        Assert(C("log").Bottom<C("btnDiagnose").Top && C("btnDiagnose").Bottom<log.Height,"footer clipped");
        Assert(C("btnClearLog").Right<log.Width && C("btnTutorial").Right<C("btnTheme").Left,"footer overlap");
        Assert(C("btnOpenDir").Right<C("secAction").Width && C("btnV6On").Bottom<C("secAction").Height,"action clipped");
        foreach(string name in new[]{"btnProxy","btnLocal","btnDiagnose","btnDnsTest","btnOpenDir","btnClearLog","btnV6Doc","btnTheme","btnTutorial","btnHideExit","btnDnsLeak"}) {
            var ctrl=C(name);
            var sz=TextRenderer.MeasureText(ctrl.Text,ctrl.Font,new Size(9999,9999),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
            Assert(sz.Width<ctrl.Width && sz.Height<=ctrl.Height,"text clipped "+name+" "+sz+" "+ctrl.Size);
        }
        Console.WriteLine("PASS dpi={0} outer={1} status={2} clientH={3} footerButtonY={4} region=none",dpi,Size,bar.Bounds,ClientSize.Height,log.Top+C("btnDiagnose").Bottom);
    }
    async Task TestButton(string name,bool result,string expected)
    {
        Console.WriteLine("testing "+name+" "+expected);
        response=result;
        int previous=clicks;
        var b=(Button)C(name);
        b.PerformClick();
        Assert(!b.Enabled && b.Text.Contains("切换中"),"progress: "+b.Text);
        b.PerformClick();
        for(int i=0;i<250 && !b.Enabled;i++)await Task.Delay(40);
        Assert(b.Enabled && b.Text.Contains(expected) && clicks==previous+1,"button: "+b.Text);
        Console.WriteLine("PASS "+b.Text+" calls=1");
    }
    async Task Run(string preview)
    {

        Call("ApplyWindowCorners");
        await Task.Delay(100);
        Console.WriteLine("OS={0} real DPI={1}",Environment.OSVersion.Version,GetDpiForWindow(Handle));
        int actual=GetDpiForWindow(Handle);
        Assert(actual==Field<int>("_displayDpi"),"wrong initial dpi");
        CheckLayout();
        var initial=Bounds;
        foreach(var screen in Screen.AllScreens) {
            var w=screen.WorkingArea;
            Location=new Point(w.Left+6,w.Top+6);
            await Task.Delay(180);
            Console.WriteLine("screen={0} real DPI={1}",w,GetDpiForWindow(Handle));
            Assert(Field<int>("_displayDpi")==GetDpiForWindow(Handle),"moved dpi");
            CheckLayout();
        }
        Location=initial.Location;
        await Task.Delay(200);
        var area=Screen.FromControl(this).WorkingArea;
        foreach (int dpi in new[] {96,120,144,168,192,96,actual}) {
            foreach(int width in new[]{900,1120}) {
                int height=width==900?620:960;
                var rect=new Rectangle(area.Left,area.Top,width*dpi/96,height*dpi/96);
                Call("ApplyDisplay",dpi,rect,area);
                CheckLayout();
            }
        }
        ((CheckBox)C("chkTz")).Checked=true;
        ((CheckBox)C("chkLang")).Checked=true;
        await TestButton("btnProxy",false,"切换失败");
        await TestButton("btnProxy",true,"切换成功");
        await Task.Delay(500);
        Assert(C("btnProxy").Text.Contains("切换成功"),"heartbeat lost result");
        CheckLayout();
        if (!String.IsNullOrEmpty(preview)) {
            using(var bmp=new Bitmap(Width,Height)) {
                DrawToBitmap(bmp,new Rectangle(0,0,Width,Height));
                bmp.Save(preview,System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        // Simulated TUN remains up. Requesting local in the stub cannot turn it off.
        await TestButton("btnLocal",true,"未确认生效");
        Assert(!C("btnProxy").Text.Contains("切换成功"),"stale mode indicator");
    }
    [STAThread] public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (sender,evt) => {
            var ex=(Exception)evt.ExceptionObject;
            Console.Error.WriteLine("UNHANDLED "+ex.GetType().FullName);
            try { Console.Error.WriteLine(ex.Message+" "+ex.StackTrace); } catch {}
        };
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Core.Initialize(null);
        int rc=1;
        using(var t = new DisplayTests()) {
            t.ShowInTaskbar=false;
            t.Opacity=0;
            t.Show();
            t.BeginInvoke(new Action(async () => {
                try {
                    await t.Run(args.Length==0?null:args[0]);
                    rc=0;
                } catch(Exception ex) { Console.Error.WriteLine(ex.ToString()); }
                finally { Application.ExitThread(); }
            }));
            Application.Run();
        }
        return rc;
    }
}
