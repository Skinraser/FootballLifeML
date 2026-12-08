# DISCOVERY (one-off): with the game on the "change tactical scheme" list, presses Down once at a time and saves a screenshot of each
# step (cap\w0.png ...), so every formation's slot layout is on file. Elevated only (the game runs as administrator).
param([int]$Steps = 16, [string]$Out = 'C:\Games\spfl26\FL26CE\discover\cap')
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class SW {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [StructLayout(LayoutKind.Sequential)] public struct KI { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] public struct MI { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Explicit, Size = 32)] public struct U { [FieldOffset(0)] public MI mi; [FieldOffset(0)] public KI ki; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public U u; }
  [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] i, int size);
  public static void Key(ushort vk, ushort sc, uint f) { INPUT[] a = new INPUT[1]; a[0].type = 1; a[0].u.ki.wVk = vk; a[0].u.ki.wScan = sc; a[0].u.ki.dwFlags = f; SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
  public static void Tap(ushort vk, ushort sc, uint f) { Key(vk, sc, f); System.Threading.Thread.Sleep(50); Key(vk, sc, f | 2); }
  public static void Focus(IntPtr h) { uint pid; uint fg = GetWindowThreadProcessId(GetForegroundWindow(), out pid); uint me = GetCurrentThreadId(); if (fg != 0) AttachThreadInput(me, fg, true); ShowWindow(h, 9); BringWindowToTop(h); SetForegroundWindow(h); if (fg != 0) AttachThreadInput(me, fg, false); }
  public static bool Front(int pid) { uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p); return p == (uint)pid; }
}
'@
[void][SW]::SetProcessDPIAware()
New-Item -ItemType Directory -Force $Out | Out-Null
$g = Get-Process -Name 'FL_20*' -ErrorAction Stop | Select-Object -First 1
$t = 0; while (-not [SW]::Front($g.Id) -and $t -lt 30) { [SW]::Focus($g.MainWindowHandle); Start-Sleep -Milliseconds 300; $t++ }
if (-not [SW]::Front($g.Id)) { 'game not in front; nothing sent'; exit 1 }
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
for ($i = 0; $i -lt $Steps; $i++) {
  if (-not [SW]::Front($g.Id)) { "lost focus at step $i"; exit 1 }
  if ($i -gt 0) { [SW]::Tap(0x26, 0x48, 1) }          # Up (the list ends at 5-3-2, which is where the walk starts)
  Start-Sleep -Milliseconds 1500
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $gr = [System.Drawing.Graphics]::FromImage($bmp); $gr.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size); $gr.Dispose()
  $bmp.Save((Join-Path $Out "w$i.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
"done: $Steps steps"

