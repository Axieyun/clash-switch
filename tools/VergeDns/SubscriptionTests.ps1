# Run with Windows PowerShell while Verge is running. Never touch the actual profile.
param([string]$Exe=(Join-Path $PSScriptRoot '..\..\dist\VergeDns.exe'))
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFile((Resolve-Path $Exe).Path)
$g=$a.GetType('ClashSwitch.DnsGuard')
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$instance=[Reflection.BindingFlags]'Instance,NonPublic'
$folder=Join-Path ([IO.Path]::GetTempPath()) ('switch-test-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($folder)
$g.GetField('Home',$flags).SetValue($null,$folder)
[ClashSwitch.Core]::ConfigDir=$folder
$runtime=Join-Path $folder 'clash-verge.yaml'
$profiles=Join-Path $folder 'profiles.yaml'
$watchType=$g.GetNestedType('Watcher',[Reflection.BindingFlags]'NonPublic')
$watch=[Activator]::CreateInstance($watchType,$true)
$start=[DateTime]::UtcNow
$script:runs=0
$action=[Func[bool]]{$script:runs++;return $true}
function Test-Tick([int]$seconds,[int]$expected){
    $key=$g.GetMethod('WatchKey',$flags).Invoke($null,@())
    $watchType.GetMethod('Tick',$instance).Invoke($watch,@($key,$start.AddSeconds($seconds),$action))
    if($script:runs -ne $expected){throw "t=$seconds got $script:runs expected $expected"}
}
try {
    Test-Tick 0 0
    [IO.File]::WriteAllText($runtime,'mode: rule')
    [IO.File]::WriteAllText($profiles,'current: test')
    Test-Tick 1 0
    Test-Tick 10 1
    Test-Tick 120 1
    [IO.File]::SetLastWriteTimeUtc($profiles,$start.AddSeconds(121))
    Test-Tick 121 1
    [IO.File]::SetLastWriteTimeUtc($runtime,$start.AddSeconds(125))
    Test-Tick 125 1
    Test-Tick 132 1
    Test-Tick 134 2
    Test-Tick 240 2
    'PASS subscription and runtime updated together, one check after settling'
    [IO.File]::SetLastWriteTimeUtc($runtime,$start.AddSeconds(241))
    Test-Tick 241 2
    Test-Tick 250 3
    Test-Tick 280 3
    'PASS runtime-only change and no repeated checks'
    [IO.File]::SetLastWriteTimeUtc($profiles,$start.AddSeconds(281))
    Test-Tick 281 3
    Test-Tick 290 4
    Test-Tick 380 4
    'PASS profiles-only update'
} finally {
    [IO.File]::Delete($runtime)
    [IO.File]::Delete($profiles)
    [IO.Directory]::Delete($folder,$false)
}
