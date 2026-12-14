$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out = [IO.Directory]::CreateDirectory("$root\dist").FullName
$src = (Get-ChildItem "$root\src\*.cs" -Exclude DnsLeakProbe.cs).FullName
$refs = '/r:System.Management.dll,System.Web.Extensions.dll,System.Net.Http.dll,System.Windows.Forms.dll,System.Drawing.dll'
& $csc /nologo /codepage:65001 /define:DNS_GUARD /main:ClashSwitch.DnsGuard $refs "/out:$out\VergeDns.exe" $src "$PSScriptRoot\DnsGuard.cs" "$PSScriptRoot\DnsLeakProbe.cs" "$PSScriptRoot\VergeRuntime.cs"
if ($LASTEXITCODE) { throw 'VergeDns build failed' }
& $csc /nologo /codepage:65001 $refs "/out:$out\GuardTests.exe" "$PSScriptRoot\GuardTests.cs" "$PSScriptRoot\DnsGuard.cs"
if ($LASTEXITCODE) { throw 'GuardTests build failed' }
