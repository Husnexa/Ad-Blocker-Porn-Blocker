# Builds everything into dist, and with -Setup also the setup and its checksum into release. Changes nothing on the PC.
param([switch]$Setup, [string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dist = Join-Path $root 'dist'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
# Another version than the one in the projects is only for trying an update.
[string[]]$older = if ($Version) { "-p:Version=$Version" } else { @() }
foreach ($project in 'AdBlocker.Service', 'AdBlocker.Pages', 'AdBlocker') {
    & dotnet publish (Join-Path $root "src\$project") -c Release -r win-x64 --self-contained true -p:SatelliteResourceLanguages=en -p:DebugType=none @older -o $dist -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw "$project was not built." }
}
Get-ChildItem $dist -Filter *.pdb | Remove-Item
# The folder of whoever builds this must not be in what others download.
foreach ($file in Get-ChildItem $dist -Filter 'AdBlocker*') {
    $text = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($file.FullName))
    if ($text.Contains($root) -or $text.Contains($root.Replace('\', '/'))) { throw "$($file.Name) names the folder $root." }
}
New-Item -ItemType Directory (Join-Path $dist 'lists') | Out-Null
Copy-Item (Join-Path $root 'lists\stevenblack\hosts') (Join-Path $dist 'lists\stevenblack-hosts.txt')
New-Item -ItemType Directory (Join-Path $dist 'lists\adult') | Out-Null
Copy-Item (Join-Path $root 'lists\adult\sites.bin'), (Join-Path $root 'lists\adult\SOURCES.txt') (Join-Path $dist 'lists\adult')
Copy-Item (Join-Path $PSScriptRoot 'install.ps1'), (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY.md'), (Join-Path $root 'src/AdBlocker.Pages/Eye/LICENSE-Marqo') $dist
'{0:N1} MB in dist' -f ((Get-ChildItem $dist -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)

if ($Setup) {
    $version = if ($Version) { $Version } else { ([xml](Get-Content (Join-Path $root 'src\AdBlocker\AdBlocker.csproj'))).Project.PropertyGroup.Version }
    $iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 is needed for the setup.' }
    & $iscc /Q "/DVersion=$version" (Join-Path $root 'installer\setup.iss')
    if ($LASTEXITCODE -ne 0) { throw 'The setup was not built.' }
    $file = Get-Item (Join-Path $root "release\Ad-Blocker-Porn-Blocker-Setup-$version.exe")
    $sum = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $root 'release\SHA256SUMS.txt'), "$sum  $($file.Name)`n")
    '{0:N1} MB: {1}' -f ($file.Length / 1MB), $file.Name
}
