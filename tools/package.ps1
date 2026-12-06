# Exports the Windows app into .\dist\LibraryDisplay\ and, with -Install, installs it for the current user.
# Usage:  .\tools\package.ps1             # export only
#         .\tools\package.ps1 -Installer  # export + dist\LibraryDisplaySetup-<version>.exe to give to others (Inno Setup 6)
#         .\tools\package.ps1 -Install    # export, copy to %LOCALAPPDATA%\Programs\LibraryDisplay, add shortcuts
# Needs Godot 4.7.2 .NET and its Windows export templates in %APPDATA%\Godot\export_templates\4.7.2.stable.mono\
# (see docs/setup.md).
param([switch] $Install, [switch] $Installer)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$godot = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'
$templates = Join-Path $env:APPDATA 'Godot\export_templates\4.7.2.stable.mono\windows_release_x86_64.exe'
if (-not (Test-Path $templates)) { throw "Export templates missing: $templates (see docs/setup.md)" }

$dist = Join-Path $root 'dist\LibraryDisplay'
if (Test-Path $dist) { Remove-Item -Recurse -Force $dist }
New-Item -ItemType Directory -Force $dist | Out-Null
$exe = Join-Path $dist 'LibraryDisplay.exe'

# Without these, MSBuild/compiler server processes started by the export keep the output pipe open for minutes.
$env:MSBUILDDISABLENODEREUSE = '1'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'
$env:UseSharedCompilation = 'false'
$ErrorActionPreference = 'Continue' # Godot writes progress to stderr
& $godot --headless --path (Join-Path $root 'game') --export-release 'Windows Desktop' $exe 2>&1 |
    Select-String 'ERROR|error|WARNING|Exception|export' | ForEach-Object { $_.Line }
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $exe)) { throw "Export failed: $exe not written" }
# The SIL OFL requires the licence to travel with the bundled fonts; Godot does not export .txt files.
$licenses = Join-Path $dist 'licenses'
New-Item -ItemType Directory -Force $licenses | Out-Null
Copy-Item (Join-Path $root 'game\assets\fonts\OFL-*.txt') $licenses
"Exported $exe ($([math]::Round((Get-ChildItem $dist -Recurse | Measure-Object Length -Sum).Sum / 1MB)) MB in $dist)"

if ($Installer) {
    $iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
        Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 not found: winget install JRSoftware.InnoSetup --scope user' }
    $presets = Get-Content (Join-Path $root 'game\export_presets.cfg') -Raw
    if ($presets -notmatch 'application/product_version="(\d+\.\d+\.\d+)') { throw 'product_version missing in export_presets.cfg' }
    $version = $Matches[1]
    Get-ChildItem (Join-Path $root 'dist') -Filter 'LibraryDisplaySetup-*.exe' -ErrorAction SilentlyContinue | Remove-Item
    & $iscc /Q "/DAppVersion=$version" "/DSourceDir=$dist" (Join-Path $root 'installer\LibraryDisplay.iss')
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)" }
    $setup = Join-Path $root "dist\LibraryDisplaySetup-$version.exe"
    "Installer: $setup ($([math]::Round((Get-Item $setup).Length / 1MB)) MB)"
}

if (-not $Install) { return }

$target = Join-Path $env:LOCALAPPDATA 'Programs\LibraryDisplay'
$running = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($target, [StringComparison]::OrdinalIgnoreCase) }
if ($running) { throw "Library Display is running from $target. Quit it from the tray icon (and close the Manager), then run again." }

New-Item -ItemType Directory -Force $target | Out-Null
robocopy $dist $target /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copy to $target failed (robocopy $LASTEXITCODE)" }
$installed = Join-Path $target 'LibraryDisplay.exe'

$shell = New-Object -ComObject WScript.Shell
function New-AppShortcut([string] $path, [string] $arguments, [string] $description) {
    $link = $shell.CreateShortcut($path)
    $link.TargetPath = $installed
    $link.Arguments = $arguments
    $link.WorkingDirectory = $target
    $link.IconLocation = "$installed,0"
    $link.Description = $description
    $link.Save()
    "Shortcut: $path"
}

$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Library Display'
New-Item -ItemType Directory -Force $startMenu | Out-Null
New-AppShortcut (Join-Path $startMenu 'Library Display.lnk') '' 'Your books as a 3D library on your second monitor'
New-AppShortcut (Join-Path $startMenu 'Library Display Manager.lnk') '-- --manager' 'Add, edit and organise books'
New-AppShortcut (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Library Display.lnk') '' 'Your books as a 3D library on your second monitor'
"Installed to $target"

exit 0 # robocopy leaves 1 ("files copied") in $LASTEXITCODE
