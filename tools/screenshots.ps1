# Renders the review screenshots (spec §9) into .\screenshots\ and builds a contact sheet.
# Usage:  .\tools\screenshots.ps1                 # all scenarios
#         .\tools\screenshots.ps1 idle closeup    # just these
param([Parameter(ValueFromRemainingArguments = $true)][string[]] $Scenarios)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$godot = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'
if (-not $Scenarios) {
    $Scenarios = 'idle', 'closeup', 'focus', 'focus-low', 'click-focus', 'drag-hold', 'drag',
                 'multi', 'last', 'empty', 'glide', 'click-sign',
                 'mood-midnight', 'mood-dusk', 'mood-forest', 'mood-ember', 'mood-slate',
                 'hover', 'pull-mid', 'inspect', 'inspect-turned', 'open', 'open-kindle', 'open-audio',
                 'search', 'travel', 'travel-arrive', 'seethrough', 'seethrough-wallpaper'
}

$out = Join-Path $root 'screenshots'
New-Item -ItemType Directory -Force $out | Out-Null
dotnet build (Join-Path $root 'game\LibraryDisplay.csproj') --nologo -v q | Out-Null

$failed = @()
foreach ($scenario in $Scenarios) {
    $png = Join-Path $out "$scenario.png"
    $ErrorActionPreference = 'Continue' # Godot writes errors to stderr; report them, do not stop
    & $godot --path (Join-Path $root 'game') -- --screenshot $scenario --out $png 2>&1 |
        Select-String 'SCREENSHOT|CLICK|DRAG|DROP|HOVER|PULL|INSPECT|OPEN|SEARCH|TRAVEL|EDITIONS|CONFIRM|SAVE|ERR|WRN|Exception' | ForEach-Object { $_.Line }
    if ($LASTEXITCODE -ne 0) { $failed += $scenario }
    $ErrorActionPreference = 'Stop'
}

# Contact sheet: two columns of 640x360 thumbnails.
Add-Type -AssemblyName System.Drawing
$shots = @($Scenarios | ForEach-Object { Join-Path $out "$_.png" } | Where-Object { Test-Path $_ })
if (-not $shots) { Write-Error "No screenshots made (failed: $($failed -join ', '))" } # an empty sheet throws "Parameter is not valid"
$rows = [math]::Ceiling($shots.Count / 2)
$sheet = New-Object System.Drawing.Bitmap 1280, ([int]($rows * 360))
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$font = New-Object System.Drawing.Font 'Segoe UI', 14
for ($i = 0; $i -lt $shots.Count; $i++) {
    $img = [System.Drawing.Image]::FromFile($shots[$i])
    $x = ($i % 2) * 640; $y = [math]::Floor($i / 2) * 360
    $g.DrawImage($img, $x, $y, 640, 360)
    $g.DrawString([IO.Path]::GetFileNameWithoutExtension($shots[$i]), $font, [System.Drawing.Brushes]::White, $x + 8, $y + 6)
    $img.Dispose()
}
$g.Dispose()
$sheet.Save((Join-Path $out 'contact-sheet.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$sheet.Dispose()

if ($failed) { Write-Error "Failed: $($failed -join ', ')" }
Write-Host "Screenshots in $out (contact-sheet.png)"
