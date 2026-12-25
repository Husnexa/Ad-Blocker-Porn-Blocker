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
function Get-Dns { (Get-DnsClientServerAddress | Sort-Object InterfaceIndex, AddressFamily | ForEach-Object { "$($_.InterfaceIndex)=$($_.ServerAddresses -join ',')" }) -join ' ' }
function Get-ProxyFile { "$((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings').AutoConfigURL)" }
function Get-Roots { @(Get-ChildItem Cert:\LocalMachine\Root | Where-Object Subject -match 'Porn Blocker') }
function Test-Key { [Security.Cryptography.CngKey]::Exists('Ad Blocker Ghost root', [Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider, [Security.Cryptography.CngKeyOpenOptions]::MachineKey) }
# What a real Chrome shows, through the proxy file and the certificate as Windows has them now. A warning about the certificate would show neither word.
function Get-Page {
    $out = "$env:TEMP\page.txt"; $profile = "$env:TEMP\page-$([guid]::NewGuid())"
    $p = Start-Process 'C:\Program Files\Google\Chrome\Application\chrome.exe' "--headless=new --disable-gpu --no-first-run --user-data-dir=$profile --timeout=15000 --dump-dom https://example.com/" -RedirectStandardOutput $out -PassThru
    if (-not $p.WaitForExit(40000)) { $p.Kill() }
    Get-Content $out -Raw
}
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

# An adapter that is not plugged in when the app is removed: only Windows' note about it is there.
$gone = "HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{$([guid]::NewGuid())}"
$dnsBefore = Get-Dns
Test-That 'before: the web can be reached' { (Get-Web) -eq 200 }
$first = if ($Older) { $Older } else { $Setup }
Test-That 'setup ends without an error' { (Invoke-Program (Resolve-Path $first).Path '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS="pages,desktop"') -eq 0 }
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

Test-That 'one certificate is trusted' { (Get-Roots).Count -eq 1 }
Test-That 'its key belongs to Windows' { Test-Key }
Test-That 'ordinary users can only read the folder of the service' { -not ((Get-Acl $shared).Access | Where-Object { $_.IdentityReference -notmatch 'SYSTEM|Administrators' -and "$($_.FileSystemRights)" -match 'Write|Modify|Full|Create|Append' }) }
Test-That 'the proxy file is set' { Wait-Until { (Get-ProxyFile) -match '/ad-blocker-ghost\.pac$' } }
Test-That 'Chrome opens a page through it, without a warning, and it is cleaned' { Wait-Until { $page = Get-Page; $page -match 'Example Domain' -and $page -match 'adsbygoogle' } 3 }

if ($Older) {
    $root = (Get-Roots).Thumbprint
    Test-That 'the update takes the place of the older version' { (Get-Version "$app\AdBlocker.exe") -lt (Get-Version $Setup) }
    $before = Get-Dns
    Test-That 'the update ends without an error' { (Invoke-Program (Resolve-Path $Setup).Path '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART') -eq 0 }
    Test-That 'the new version is there' { (Get-Version "$app\AdBlocker.exe") -eq (Get-Version $Setup) }
    Test-That 'the service runs again' { Wait-Until { (Get-Service AdBlockerGhost).Status -eq 'Running' } }
    Test-That 'the choices are kept' { Wait-Until { (Send-Word 'look').Adult } }
    Test-That 'an advert server is blocked after the update' { Wait-Until { (Get-Address 'securepubads.g.doubleclick.net') -contains '0.0.0.0' } }
    Test-That 'an 18+ site is blocked after the update' { Wait-Until { (Get-Address 'pornhub.com') -contains '0.0.0.0' } }
    Test-That 'the web can be reached after the update' { (Get-Web) -eq 200 }
    Test-That 'the certificate stays the same' { (Get-Roots).Count -eq 1 -and (Get-Roots).Thumbprint -eq $root }
    Test-That 'Chrome opens a cleaned page after the update' { $null = Wait-Until { (Get-ProxyFile) -match 'ghost' }; Wait-Until { (Get-Page) -match 'adsbygoogle' } 3 }
    Test-That 'the DNS stays with the app' { (Get-Dns) -eq $before }
    $null = Send-Word 'off'
    Test-That 'switched off, adverts have their address' { Wait-Until { $a = Get-Address 'securepubads.g.doubleclick.net'; $a -and $a -notcontains '0.0.0.0' } 20 }
    Test-That 'setup while it is switched off ends without an error' { (Invoke-Program (Resolve-Path $Setup).Path '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART') -eq 0 }
    Test-That 'the service runs, and it stays switched off' { Wait-Until { (Get-Service AdBlockerGhost).Status -eq 'Running' -and -not (Send-Word 'look').On } }
    $null = Send-Word 'on'
    Test-That 'switched on again, an advert server is blocked' { Wait-Until { (Get-Address 'securepubads.g.doubleclick.net') -contains '0.0.0.0' } 20 }
    Test-That 'Windows lists it once after the update' { @(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object DisplayName -match 'Ad Blocker & Porn Blocker').Count -eq 1 }
}

$null = New-Item $gone; Set-ItemProperty $gone NameServer '127.0.0.1,10.0.0.1'
Test-That 'removing ends without an error' { (Invoke-Program "$app\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART') -eq 0 }
Test-That 'its folder is gone' { Wait-Until { -not (Test-Path $app) } }
Test-That 'its data is gone' { -not (Test-Path $own) -and -not (Test-Path $shared) }
Test-That 'its service is gone' { -not (Get-Service AdBlockerGhost -ErrorAction SilentlyContinue) }
Test-That 'its certificate is gone' { @(Get-ChildItem Cert:\CurrentUser\Root, Cert:\LocalMachine\Root | Where-Object Subject -match 'Porn Blocker').Count -eq 0 }
Test-That 'its key is gone' { -not (Test-Key) }
Test-That 'its proxy file is gone' { (Get-ProxyFile) -notmatch 'ad-blocker-ghost' }
Test-That 'an adapter that was not plugged in is put back too' { "$((Get-ItemProperty $gone).NameServer)" -eq '' }
Remove-Item $gone
Test-That 'the DNS is as before' { (Get-Dns) -eq $dnsBefore }
Test-That 'the web can be reached without it' { (Get-Web) -eq 200 }
if ($script:bad) { "$script:bad FAILED"; exit 1 }
'ALL OK'
