# Used by the setup: puts the blocking service into Windows, or takes it out with -Remove, and with -Everything also what it left with the users of this PC. Needs administrator rights.
param([switch]$Remove, [switch]$Everything)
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

# The setup only knows the user who removes the app. Without the key, a certificate that is still trusted somewhere is worth nothing.
function Remove-Traces {
    if (Test-Path $exe) { Start-Process $exe -ArgumentList '--forget' -Wait -WindowStyle Hidden }
    foreach ($profile in Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\S-1-*' | Where-Object PSChildName -match '^S-1-(5-21|12-1)-') {
        $folder = Join-Path $profile.ProfileImagePath 'AppData\Local\AdBlockerGhost'
        # rd does not follow links to other places.
        if (Test-Path -LiteralPath $folder) { & cmd.exe /d /c rd /s /q "$folder" }
        $side = "Registry::HKEY_USERS\$($profile.PSChildName)\Software\Microsoft\Windows\CurrentVersion\Internet Settings"
        if ("$((Get-ItemProperty -LiteralPath $side -ErrorAction SilentlyContinue).AutoConfigURL)" -like 'http://127.0.0.1:*/ad-blocker-ghost.pac') { Remove-ItemProperty -LiteralPath $side AutoConfigURL }
    }
}

# Asks the blocker itself, so that it also works before Windows does.
function Get-Address([string]$name, [string[]]$at) {
    $where = if ($at) { @{ Server = $at } } else { @{} }
    try { (Resolve-DnsName $name -Type A -DnsOnly -ErrorAction Stop @where).IPAddress } catch { }
}

# Who has switched blocking off, or allowed this server, still gets it after an update. That must not look like a fault.
function Test-MayBlock([string]$name) {
    try { $saved = Get-Content -Raw (Join-Path $env:ProgramData 'AdBlockerGhost\choices.json') -ErrorAction Stop | ConvertFrom-Json } catch { return $true }
    if ($saved.On -eq $false) { return $false }
    -not ($saved.Choices.PSObject.Properties.Name | Where-Object { $_ -and ($name -eq $_ -or $name.EndsWith(".$_")) })
}

try {
    # Without internet, only the blocker itself can be tried.
    $online = -not $Remove -and [bool](Get-Address 'www.microsoft.com')
    Remove-Blocker
    if ($Remove) { if ($Everything) { try { Remove-Traces } catch { } }; exit 0 }
    New-Service -Name $service -BinaryPathName "`"$exe`"" -DisplayName 'Ad Blocker & Porn Blocker' `
        -Description 'Blocks advert and tracking servers on this PC.' -StartupType Automatic | Out-Null
    & sc.exe failure $service reset= 86400 actions= restart/2000/restart/10000/restart/60000 | Out-Null
    Start-Service $service
    # The internet has to work through it, otherwise everything goes back at once.
    $works = $false
    $blocks = Test-MayBlock 'securepubads.g.doubleclick.net'
    foreach ($try in 1..15) {
        Start-Sleep 1
        $works = if (-not $blocks) { (Get-Service $service).Status -eq 'Running' -and (-not $online -or ((Get-Address 'www.microsoft.com') -and (Get-Address 'www.microsoft.com' '127.0.0.1'))) }
        elseif ($online) { (Get-Address 'www.microsoft.com') -and (Get-Address 'securepubads.g.doubleclick.net') -contains '0.0.0.0' }
        else { (Get-Address 'securepubads.g.doubleclick.net' '127.0.0.1') -contains '0.0.0.0' }
        if ($works) { break }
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
