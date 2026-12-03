# Synthesises real mouse/keyboard input on the wallpaper monitor to verify forwarding (M0 spike A2).
# Safety: aborts unless the point under the cursor is the desktop shell; types only if our process owns focus.
param([Parameter(Mandatory)][int]$TargetPid, [int]$MonX = 1920, [int]$MonY = 6, [int]$W = 1920, [int]$H = 1080, [string]$Text = (-join ([int[]](0x41F,0x43E,0x434,0x20,0x438,0x433,0x43E,0x442,0x43E) | ForEach-Object { [char]$_ })))
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text;
public static class SpikeInput {
  [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Explicit)] public struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public MOUSEINPUT mi; [FieldOffset(8)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
  public static void Mouse(uint flags, uint data) { var i = new INPUT { type = 0 }; i.mi.dwFlags = flags; i.mi.mouseData = data; SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))); }
  public static void Unicode(char c) { var d = new INPUT { type = 1 }; d.ki.wScan = c; d.ki.dwFlags = 4; var u = new INPUT { type = 1 }; u.ki.wScan = c; u.ki.dwFlags = 6; SendInput(2, new[] { d, u }, Marshal.SizeOf(typeof(INPUT))); }
  public static void MoveTo(int x, int y) {
    // MOUSEEVENTF_MOVE | ABSOLUTE | VIRTUALDESK; coordinates normalised to 0..65535 over the virtual screen.
    int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
    var i = new INPUT { type = 0 }; i.mi.dx = (int)((x - vx) * 65535.0 / (vw - 1)); i.mi.dy = (int)((y - vy) * 65535.0 / (vh - 1));
    i.mi.dwFlags = 0x0001 | 0x8000 | 0x4000; SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))); }
  [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
  public static uint ForegroundPid() { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return p; }
  public static string ClassAt(int x, int y) { var sb = new StringBuilder(128); GetClassName(WindowFromPoint(new POINT { X = x, Y = y }), sb, 128); return sb.ToString(); }
}
"@
$x = [int]($MonX + $W * 0.62); $y = [int]($MonY + $H * 0.55)
$cls = [SpikeInput]::ClassAt($x, $y)
if ($cls -notin @('SysListView32', 'SHELLDLL_DefView', 'WorkerW', 'Progman')) { "ABORT: point ($x,$y) is over '$cls', not the desktop"; exit 1 }
"desktop class at point: $cls"
$orig = New-Object SpikeInput+POINT; [void][SpikeInput]::GetCursorPos([ref]$orig)
try {
  [SpikeInput]::MoveTo($x, $y); Start-Sleep -Milliseconds 300
  [SpikeInput]::Mouse(0x0002, 0); [SpikeInput]::Mouse(0x0004, 0); "sent: left click"; Start-Sleep -Milliseconds 400
  for ($i = 0; $i -lt 3; $i++) { [SpikeInput]::Mouse(0x0800, 120); Start-Sleep -Milliseconds 120 }; "sent: wheel up x3"
  [SpikeInput]::Mouse(0x0002, 0)
  for ($i = 1; $i -le 15; $i++) { [SpikeInput]::MoveTo($x + $i * 20, $y); Start-Sleep -Milliseconds 25 }
  [SpikeInput]::Mouse(0x0004, 0); "sent: drag 300px"; Start-Sleep -Milliseconds 400
  [SpikeInput]::MoveTo($x, $y); Start-Sleep -Milliseconds 150
  [SpikeInput]::Mouse(0x0020, 0); [SpikeInput]::Mouse(0x0040, 0); "sent: middle click (open pop-up)"; Start-Sleep -Milliseconds 1200
  $fg = [SpikeInput]::ForegroundPid()
  if ($fg -eq $TargetPid) { foreach ($c in $Text.ToCharArray()) { [SpikeInput]::Unicode($c); Start-Sleep -Milliseconds 40 }; "typed into pop-up: $Text" }
  else { "SKIP typing: foreground pid $fg is not the spike ($TargetPid)" }
} finally { [void][SpikeInput]::SetCursorPos($orig.X, $orig.Y) }
