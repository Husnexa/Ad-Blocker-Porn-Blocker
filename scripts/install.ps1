# Used by the setup: puts the blocking service into Windows, or takes it out with -Remove. Needs administrator rights.
param([switch]$Remove)
$ErrorActionPreference = 'Stop'
$service = 'AdBlockerGhost'
$exe = Join-Path $PSScriptRoot 'AdBlocker.Service.exe'

$me = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Please run this as administrator.' }
# A program with rights over Windows must not lie where any program can replace it.
if (-not $PSScriptRoot.StartsWith($env:ProgramFiles + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Only from Program Files. Please use the setup.' }

function Remove-Blocker {
    if (Get-Service $service -ErrorAction SilentlyContinue) {
        Stop-Service $service -Force -ErrorAction SilentlyContinue
        & sc.exe delete $service | Out-Null
    }
    # The service puts the internet setting back when it stops; this is for the case that it could not.
    if (Test-Path $exe) { Start-Process $exe -ArgumentList '--put-back' -Wait -WindowStyle Hidden }
}

try {
    Remove-Blocker
    if ($Remove) { exit 0 }
    New-Service -Name $service -BinaryPathName "`"$exe`"" -DisplayName 'Ad Blocker & Porn Blocker' `
        -Description 'Blocks advert and tracking servers on this PC.' -StartupType Automatic | Out-Null
    & sc.exe failure $service reset= 86400 actions= restart/2000/restart/10000/restart/60000 | Out-Null
    Start-Service $service
    # The internet has to work through it, otherwise everything goes back at once.
    $works = $false
    foreach ($try in 1..5) {
        Start-Sleep 1
        try {
            Resolve-DnsName 'www.microsoft.com' -Type A -DnsOnly -ErrorAction Stop | Out-Null
            $advert = Resolve-DnsName 'securepubads.g.doubleclick.net' -Type A -DnsOnly -ErrorAction Stop
            if ($advert.IPAddress -contains '0.0.0.0') { $works = $true; break }
        } catch { }
    }
    if (-not $works) { throw 'The internet did not work through the blocker.' }
    exit 0
}
catch {
    $reason = "$_"
    try { Remove-Blocker } catch { }
    [IO.File]::WriteAllText((Join-Path $env:TEMP 'ad-blocker-ghost-setup.txt'), $reason)
    exit 1
}
