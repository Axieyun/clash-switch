# Windows PowerShell 5.1. -Live runs only the read-only diagnostic button.
param([switch]$Live,[string]$Preview)
$ErrorActionPreference = 'Stop'
$exe=(Resolve-Path (Join-Path $PSScriptRoot '..\dist\ClashSwitch.exe')).Path
$a=[Reflection.Assembly]::LoadFrom($exe)
Add-Type -AssemblyName System.Windows.Forms
[Windows.Forms.Application]::EnableVisualStyles()
[ClashSwitch.Core]::Initialize($null)
function Assert-Condition($ok,[string]$name){
    if(!$ok){throw $name}
    "PASS $name"
}
$s=[ClashSwitch.Core+StatusInfo]::new()
$s.TunConfigEnabled=$true
$s.TunAdapterExists=$true
$s.TunState='开启'
$s.TunName='Meta'
$s.ProxyEnabled=$true
$s.ProxyServer='127.0.0.1:7897'
$s.Timezone='Pacific Standard Time'
$s.BrowserLang='en-US,en'
$ex=[ClashSwitch.ExitInfo]::new()
function Get-Diagnosis { [ClashSwitch.Core]::Diagnose($s,$ex) -join ' ' }
Assert-Condition ((Get-Diagnosis) -match '出口查询不完整') 'unknown exit'
$ex.Ok=$true
$ex.Country='SG'
$ex.Ip='192.0.2.1'
$ex.Timezone='Asia/Singapore'
$report=Get-Diagnosis
Assert-Condition ($report -match '系统时区' -and $report -match '浏览器首选语言') 'timezone and language mismatch'
$s.Timezone='Singapore Standard Time'
$s.BrowserLang='en-SG,en'
Assert-Condition ((Get-Diagnosis) -notmatch '系统时区|浏览器首选语言') 'matching timezone and language'
$s.TunState='关闭'
Assert-Condition ((Get-Diagnosis) -match '网卡 Meta 未运行') 'down adapter'
$s.TunAdapterExists=$false
Assert-Condition ((Get-Diagnosis) -match '未找到运行中') 'missing adapter'
$s.TunReadFailed=$true
$s.ProxyReadFailed=$true
Assert-Condition ((Get-Diagnosis) -match '无法读取内核.*无法读取系统代理') 'unknown state'
$static=[Reflection.BindingFlags]'NonPublic,Static'
$dns=[ClashSwitch.Core].GetMethod('IsLocalDns',$static)
foreach($n in 15,16,19,20,31,32){
    $found=$dns.Invoke($null,@([ipaddress]"172.$n.0.1"))
    Assert-Condition ($found -eq ($n -ge 16 -and $n -le 31)) "DNS range 172.$n"
}
# Exercise the real form without its startup timers, tray or mode-changing actions.
$compiler = New-Object Microsoft.CSharp.CSharpCodeProvider
$options = New-Object CodeDom.Compiler.CompilerParameters
$options.GenerateInMemory=$true
$options.ReferencedAssemblies.AddRange([string[]]@($exe,'System.dll','System.Windows.Forms.dll','System.Drawing.dll'))
$code=@"
public sealed class DiagnosisForm : ClashSwitch.MainForm {
    protected override void OnLoad(System.EventArgs e) {}
    protected override void OnVisibleChanged(System.EventArgs e) {}
}
"@
$compiled=$compiler.CompileAssemblyFromSource($options,$code)
$compiler.Dispose()
if($compiled.Errors.HasErrors){throw ($compiled.Errors -join ' ')}
$ui=$compiled.CompiledAssembly.CreateInstance('DiagnosisForm')
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
function Get-Widget([string]$name){[ClashSwitch.MainForm].GetField($name,$flags).GetValue($ui)}
try {
    $ui.ShowInTaskbar=$false
    $ui.Opacity=0
    $ui.Show()
    $initial=$ui.Size
    $button=Get-Widget _btnDiagnose
    $log=Get-Widget _log
    $footer=Get-Widget _secLog
    $bar=Get-Widget _statusBar
    $upper=Get-Widget _upper
    $elevate=Get-Widget _btnElevate
    $dnsTest=Get-Widget _btnDnsTest
    $action=Get-Widget _secAction
    foreach($size in @($initial,[Drawing.Size]::new(900,620),[Drawing.Size]::new(1010,720),[Drawing.Size]::new(1500,1024),$initial)){
        $ui.Size=$size
        [Windows.Forms.Application]::DoEvents()
        $upper.PerformLayout()
        [Windows.Forms.Application]::DoEvents()
        foreach($admin in $true,$false){
            $elevate.Visible=!$admin
            [Windows.Forms.Application]::DoEvents()
            $right=if($admin){$dnsTest.Left}else{$elevate.Left}
            $ok=$right-$button.Right -eq 8 -and $footer.Bottom -le $bar.Top -and $button.Bottom -lt $footer.Height -and $log.Bottom -lt $button.Top -and $upper.Bottom -lt $footer.Top
            Assert-Condition $ok "footer $size elevated=$admin"
        }
        # AutoScrollPosition is negative when scrolled; recover the content bottom.
        $contentBottom=$action.Bottom-$upper.AutoScrollPosition.Y
        Assert-Condition ($upper.VerticalScroll.Visible -eq ($contentBottom -gt $upper.ClientSize.Height) -and $action.Width -le $upper.ClientSize.Width -and (Get-Widget _btnV6Off).Bottom -lt $action.Height) "upper panels $size"
    }
    $elevate.Visible=$false
    if($Live){
        $log.Clear()
        (Get-Widget _txtCountry).Text='ZZ'
        [Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Forms.WindowsFormsSynchronizationContext]::new())
        $button.PerformClick()
        Assert-Condition (!$button.Enabled -and (Get-Widget _diagnosing)) 'button enters busy state'
        $button.PerformClick()
        $limit=[DateTime]::UtcNow.AddSeconds(125)
        while((Get-Widget _diagnosing) -and [DateTime]::UtcNow -lt $limit){
            [Windows.Forms.Application]::DoEvents()
            Start-Sleep -Milliseconds 60
        }
        [Windows.Forms.Application]::DoEvents()
        $log.Text
        Assert-Condition ($button.Enabled -and (Get-Widget _btnProxy).Enabled -and (Get-Widget _btnDnsLeak).Enabled -and ([regex]::Matches($log.Text,'开始只读诊断')).Count -eq 1) 'no duplicate run and controls restored'
        Assert-Condition ($log.Text -match '诊断结果' -and $log.Text -match 'DNS' -and $log.Text -notmatch '手动指定|192\.0\.2\.1|诊断未完成 ') 'fresh exit and read-only DNS result'
    }
    if($Preview){
        $bitmap=[Drawing.Bitmap]::new($ui.Width,$ui.Height)
        try{$ui.DrawToBitmap($bitmap,[Drawing.Rectangle]::new(0,0,$ui.Width,$ui.Height));$bitmap.Save($Preview,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
    }
}finally{$ui.Dispose()}
