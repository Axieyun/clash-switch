param([string]$Exe=(Join-Path $PSScriptRoot '..\..\dist\VergeDns.exe'))
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$probe=$a.GetType('ClashSwitch.DnsLeakProbe')
function Test-Region([string]$codes,[bool]$leaked,[bool]$conclusive,[string]$via='内核/Windows/网页'){
    $r=[Activator]::CreateInstance($probe.GetNestedType('Result'))
    $r.RequireCore=$true
    $r.UserCc='hk'
    if ($codes) {
        foreach($cc in $codes.Split(',')){
            $x=[Activator]::CreateInstance($probe.GetNestedType('Resolver'))
            $x.Via=$via
            $x.Cc=$cc
            $r.Resolvers.Add($x)
        }
    }
    $r.GetType().GetMethod('Evaluate',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($r,@())
    if($r.Leaked -ne $leaked -or $r.Conclusive -ne $conclusive){throw "unexpected verdict $codes $via"}
    "PASS $codes $via $($r.Verdict)"
}
Test-Region 'sg,JP,us' $false $true
Test-Region 'sg,hk' $true $true
Test-Region 'CN' $true $true
Test-Region 'HK,cn,zz' $true $true
Test-Region 'SG,qq' $false $false
Test-Region 'SG,xx' $false $false
Test-Region 'SG,' $false $false
Test-Region '' $false $false
Test-Region 'SG' $false $false '内核/网页'
Test-Region 'HK' $true $true 'Windows'
