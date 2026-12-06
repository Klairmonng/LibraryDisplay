# Repaints the normal Windows wallpaper. Use after the Display was killed in wallpaper mode (debugger stop,
# Stop-Process, crash) and its last frame is stuck behind the desktop icons.
Add-Type -Namespace LibraryDisplayTools -Name Wallpaper -MemberDefinition '[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(uint action, uint param, System.Text.StringBuilder value, uint flags);'
$path = New-Object System.Text.StringBuilder 1024
[void][LibraryDisplayTools.Wallpaper]::SystemParametersInfo(0x73, 1024, $path, 0) # SPI_GETDESKWALLPAPER
[void][LibraryDisplayTools.Wallpaper]::SystemParametersInfo(0x14, 0, $path, 0)    # SPI_SETDESKWALLPAPER
"Wallpaper repainted: $path"
