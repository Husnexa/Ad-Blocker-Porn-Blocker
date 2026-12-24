# The setup on a network that only has a name server with an IPv6 address. Takes the other servers out of Windows' notes,
# so only for the throw-away Windows of GitHub Actions.
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Only for GitHub Actions.' }
$bad = 0
function Test-That([string]$what, [scriptblock]$is, [int]$seconds = 1) {
    $ok = $false; $why = ''
    for ($i = 0; $i -lt $seconds -and -not $ok; $i++) { if ($i) { Start-Sleep 1 }; try { $ok = [bool](& $is); $why = '' } catch { $why = " ($_)" } }
    if (-not $ok) { $script:bad++ }
    '{0} {1}{2}' -f $(if ($ok) { 'ok  ' } else { 'FAIL' }), $what, $why
}
function Get-Address([string]$name) { Clear-DnsClientCache; (Resolve-DnsName $name -Type A -DnsOnly -ErrorAction Stop).IPAddress }
function Invoke-Program([string]$file, [string]$with) {
    $p = Start-Process $file $with -PassThru; $null = $p.Handle
    if (-not $p.WaitForExit(300000)) { throw "$file did not end." }
    $p.ExitCode
}

# A name server with an IPv6 address on this PC, which asks the real one.
$net = (Get-NetRoute -DestinationPrefix '0.0.0.0/0' | Sort-Object RouteMetric | Select-Object -First 1).InterfaceIndex
$guid = (Get-NetAdapter -InterfaceIndex $net).InterfaceGuid
$real = (Get-DnsClientServerAddress -InterfaceIndex $net -AddressFamily IPv4).ServerAddresses[0]
$here = 'fd53::53'
$null = New-NetIPAddress -InterfaceIndex $net -IPAddress $here -PrefixLength 64 -SkipAsSource $true
Start-Sleep 4
@"
import socket, threading
door = socket.socket(socket.AF_INET6, socket.SOCK_DGRAM); door.bind(('$here', 53))
def one(q, who):
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); s.settimeout(5)
    try: s.sendto(q, ('$real', 53)); door.sendto(s.recv(4096), who)
    except OSError: pass
    finally: s.close()
while True:
    try: q, who = door.recvfrom(4096)
    except OSError: continue
    threading.Thread(target=one, args=(q, who), daemon=True).start()
"@ | Set-Content "$env:TEMP\names.py" -Encoding ascii
$server = Start-Process python "$env:TEMP\names.py" -PassThru -WindowStyle Hidden
Set-DnsClientServerAddress -InterfaceIndex $net -ServerAddresses $here
$given = Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces' | Get-ItemProperty | Where-Object DhcpNameServer | Select-Object PSPath, DhcpNameServer
$given | ForEach-Object { Remove-ItemProperty $_.PSPath DhcpNameServer }
$null = netsh interface ipv4 set dnsservers $net source=dhcp
function Get-V6 { (Get-DnsClientServerAddress -InterfaceIndex $net -AddressFamily IPv6).ServerAddresses -join ',' }

Test-That 'before: no server with an IPv4 address' { -not (Get-DnsClientServerAddress -InterfaceIndex $net -AddressFamily IPv4).ServerAddresses } 10
Test-That 'before: names are found, adverts too' { (Get-V6) -eq $here -and (Get-Address 'example.com') -and (Get-Address 'securepubads.g.doubleclick.net') -notcontains '0.0.0.0' } 10
Test-That 'setup ends without an error' { (Invoke-Program (Resolve-Path $Setup).Path '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS=""') -eq 0 }
Test-That 'the blocker comes first, the old server second' { (Get-V6) -eq "::1,$here" } 60
Test-That 'an advert server is blocked' { (Get-Address 'securepubads.g.doubleclick.net') -contains '0.0.0.0' } 30
Test-That 'an ordinary site has its address' { (Get-Address 'example.com') -notcontains '0.0.0.0' } 10
"servers: $(Get-V6)"
Test-That 'removing ends without an error' { (Invoke-Program "$env:ProgramFiles\Ad Blocker Porn Blocker\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART') -eq 0 }
Test-That 'the old server is back' { (Get-V6) -eq $here } 30
Test-That 'and names are found with it' { (Get-Address 'securepubads.g.doubleclick.net') -notcontains '0.0.0.0' } 10
# Without its own servers this PC could not tell GitHub that it is done.
$given | ForEach-Object { Set-ItemProperty $_.PSPath DhcpNameServer $_.DhcpNameServer }
Set-DnsClientServerAddress -InterfaceIndex $net -ResetServerAddresses
Stop-Process $server.Id
Test-That 'this PC has its own servers again' { (Get-DnsClientServerAddress -InterfaceIndex $net -AddressFamily IPv4).ServerAddresses -contains $real -and (Get-Address 'github.com') } 20
if ($bad) { "$bad FAILED"; exit 1 }
'ALL OK'
