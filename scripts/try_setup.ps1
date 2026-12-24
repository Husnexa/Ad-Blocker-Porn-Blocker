# Installs the setup on a PC without the app, looks whether it works, removes it and looks for what is left.
# Meant for the clean Windows of GitHub Actions. It changes the PC, so it stops where the app is installed already.
# With -Older that version is installed first and then updated, as the app does it: the choices have to stay.
param([Parameter(Mandatory)][string]$Setup, [string]$Older)
$ErrorActionPreference = 'Stop'
$app = "$env:ProgramFiles\Ad Blocker Porn Blocker"
$own = "$env:LOCALAPPDATA\AdBlockerGhost"; $shared = "$env:ProgramData\AdBlockerGhost"
if ((Get-Service AdBlockerGhost -ErrorAction SilentlyContinue) -or (Test-Path $app)) { throw 'The app is installed here. Run this only on a test PC.' }
$script:bad = 0
function Test-That([string]$what, [scriptblock]$is) {
    $ok = $false; $why = ''
    try { $ok = [bool](& $is) } catch { $why = " ($_)" }
    if (-not $ok) { $script:bad++ }
    '{0} {1}{2}' -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what, $why
}
function Wait-Until([scriptblock]$is, [int]$seconds = 60) {
    for ($i = 0; $i -lt $seconds; $i++) { try { if (& $is) { return $true } } catch { }; Start-Sleep 1 }
    $false
}
# Three parts: Windows does not take 1.2.0 and 1.2.0.0 for the same.
function Get-Version([string]$file) { $v = [Version](Get-Item $file).VersionInfo.FileVersion.Trim(); [Version]"$($v.Major).$($v.Minor).$($v.Build)" }
function Get-Address([string]$name) { Clear-DnsClientCache; (Resolve-DnsName $name -Type A -DnsOnly -ErrorAction Stop).IPAddress }
function Get-Dns { (Get-DnsClientServerAddress -AddressFamily IPv4 | Sort-Object InterfaceIndex | ForEach-Object { "$($_.InterfaceIndex)=$($_.ServerAddresses -join ',')" }) -join ' ' }
function Get-Web { (Invoke-WebRequest 'https://example.com' -UseBasicParsing -TimeoutSec 20).StatusCode }
function Send-Word([string]$word) {
    $pipe = New-Object IO.Pipes.NamedPipeClientStream('.', 'AdBlocker.Ghost', 'InOut')
    try {
        $pipe.Connect(5000)
        $bytes = [Text.Encoding]::UTF8.GetBytes("{`"Do`":`"$word`"}`n"); $pipe.Write($bytes, 0, $bytes.Length); $pipe.Flush()
        (New-Object IO.StreamReader($pipe)).ReadLine() | ConvertFrom-Json
    } finally { $pipe.Dispose() }
}
# WaitForExit, because Start-Process -Wait would also wait for the app that the setup starts.
function Invoke-Program([string]$file, [string]$with) {
    $p = Start-Process $file $with -PassThru
    $null = $p.Handle
    if (-not $p.WaitForExit(300000)) { throw "$file did not end." }
    $p.ExitCode
}

$dnsBefore = Get-Dns
Test-That 'before: the web can be reached' { (Get-Web) -eq 200 }
$first = if ($Older) { $Older } else { $Setup }
Test-That 'setup ends without an error' { (Invoke-Program (Resolve-Path $first).Path '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS="desktop"') -eq 0 }
Test-That 'the service runs' { Wait-Until { (Get-Service AdBlockerGhost).Status -eq 'Running' } }
Test-That 'an advert server is blocked' { Wait-Until { (Get-Address 'securepubads.g.doubleclick.net') -contains '0.0.0.0' } }
Test-That 'an ordinary site has its address' { (Get-Address 'example.com') -notcontains '0.0.0.0' }
Test-That 'the web can be reached with the app' { (Get-Web) -eq 200 }
Test-That '18+ is off at first' { -not (Send-Word 'look').Adult }
Test-That '18+ on blocks such a site' { $null = Send-Word 'adult-on'; Wait-Until { (Get-Address 'pornhub.com') -contains '0.0.0.0' } 20 }
Test-That 'the program starts and stays' {
    if (-not (Get-Process AdBlocker -ErrorAction SilentlyContinue)) { Start-Process "$app\AdBlocker.exe" '--quiet' }
    Start-Sleep 8; [bool](Get-Process AdBlocker)
}
Test-That 'Windows lists it once' { @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object DisplayName -match 'Ad Blocker & Porn Blocker').Count -eq 1 }

if ($Older) {
    Test-That 'the update takes the place of the older version' { (Get-Version "$app\AdBlocker.exe") -lt (Get-Version $Setup) }
    $before = Get-Dns
    Test-That 'the update ends without an error' { (Invoke-Program (Resolve-Path $Setup).Path '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART') -eq 0 }
    Test-That 'the new version is there' { (Get-Version "$app\AdBlocker.exe") -eq (Get-Version $Setup) }
    Test-That 'the service runs again' { Wait-Until { (Get-Service AdBlockerGhost).Status -eq 'Running' } }
    Test-That 'the choices are kept' { Wait-Until { (Send-Word 'look').Adult } }
    Test-That 'an advert server is blocked after the update' { Wait-Until { (Get-Address 'securepubads.g.doubleclick.net') -contains '0.0.0.0' } }
    Test-That 'an 18+ site is blocked after the update' { Wait-Until { (Get-Address 'pornhub.com') -contains '0.0.0.0' } }
    Test-That 'the web can be reached after the update' { (Get-Web) -eq 200 }
    Test-That 'the DNS stays with the app' { (Get-Dns) -eq $before }
    Test-That 'Windows lists it once after the update' { @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object DisplayName -match 'Ad Blocker & Porn Blocker').Count -eq 1 }
}

Test-That 'removing ends without an error' { (Invoke-Program "$app\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART') -eq 0 }
Test-That 'its folder is gone' { Wait-Until { -not (Test-Path $app) } }
Test-That 'its data is gone' { -not (Test-Path $own) -and -not (Test-Path $shared) }
Test-That 'its service is gone' { -not (Get-Service AdBlockerGhost -ErrorAction SilentlyContinue) }
Test-That 'its certificate is gone' { @(Get-ChildItem Cert:\CurrentUser\Root, Cert:\LocalMachine\Root | Where-Object Subject -match 'Porn Blocker').Count -eq 0 }
Test-That 'its proxy file is gone' { "$((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings').AutoConfigURL)" -notmatch 'ad-blocker-ghost' }
Test-That 'the DNS is as before' { (Get-Dns) -eq $dnsBefore }
Test-That 'the web can be reached without it' { (Get-Web) -eq 200 }
if ($script:bad) { "$script:bad FAILED"; exit 1 }
'ALL OK'
