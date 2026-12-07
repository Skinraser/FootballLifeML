# Mutes the controllers inside the RUNNING game only: XInputGetState in the game's memory is made to report an idle pad.
# No files or devices change; -Off puts the original bytes back, and closing the game undoes it too. Needs an elevated process.
#   pad_mute.ps1 -On | -Off      -On again also patches XInput libraries loaded since; a watchdog removes the mute after 420 s
#   pad_mute.ps1 -Daemon -Since <time>   waits (already compiled and ready) for the Sider "MatchEnd" result newer than <time>, then
#                                        mutes at once: starting a PowerShell and compiling at full time left the pad live for 2 s
param([switch]$On, [switch]$Off, [switch]$Watchdog, [string]$Stamp = '', [switch]$Daemon, [string]$Since = '')
$ErrorActionPreference = 'Stop'
$saved = Join-Path $PSScriptRoot 'pad_mute.json'
$log = Join-Path $PSScriptRoot 'pad_mute.log'
function Log($m) { Add-Content $log ("{0} {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff'), $m); $m }
# each mute has its own watchdog: an earlier one (the launch's) must not end a later mute (the one at full time)
if ($Watchdog) { Start-Sleep 420; if ((Test-Path $saved) -and (Get-Content $saved -Raw | ConvertFrom-Json).stamp -eq $Stamp) { Log 'watchdog'; & powershell -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -Off }; exit 0 }
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class PM {
  [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint a, bool inherit, int pid);
  [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr got);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr put);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool VirtualProtectEx(IntPtr h, IntPtr a, IntPtr n, uint p, out uint old);
  [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr h, IntPtr a, IntPtr n);
  [DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr h);
  [DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr h);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr LoadLibraryEx(string path, IntPtr f, uint flags);
  [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", CharSet = CharSet.Ansi)] public static extern IntPtr ByName(IntPtr m, string name);
  [DllImport("kernel32.dll", EntryPoint = "GetProcAddress")] public static extern IntPtr ByOrdinal(IntPtr m, IntPtr ordinal);
  public static byte[] Read(IntPtr h, long a, int n) { byte[] b = new byte[n]; IntPtr got; if (!ReadProcessMemory(h, (IntPtr)a, b, (IntPtr)n, out got) || got.ToInt64() != n) throw new Exception("read failed " + Marshal.GetLastWin32Error()); return b; }
  public static void Patch(IntPtr h, long a, byte[] b) {
    uint old, tmp; IntPtr put;
    if (!VirtualProtectEx(h, (IntPtr)a, (IntPtr)b.Length, 0x40, out old)) throw new Exception("protect failed " + Marshal.GetLastWin32Error());
    bool ok = WriteProcessMemory(h, (IntPtr)a, b, (IntPtr)b.Length, out put);
    VirtualProtectEx(h, (IntPtr)a, (IntPtr)b.Length, old, out tmp); FlushInstructionCache(h, (IntPtr)a, (IntPtr)b.Length);
    if (!ok) throw new Exception("write failed " + Marshal.GetLastWin32Error());
  }
}
'@
# Pad 0 answers "connected, nothing pressed" (so the game shows no disconnect), pads 1-3 "not connected":
#   test ecx,ecx ; jnz other ; xor eax,eax ; mov [rdx],rax ; mov [rdx+8],rax ; ret ; other: mov eax,1167 ; ret
$stub = [byte[]](0x85, 0xC9, 0x75, 0x0A, 0x31, 0xC0, 0x48, 0x89, 0x02, 0x48, 0x89, 0x42, 0x08, 0xC3, 0xB8, 0x8F, 0x04, 0x00, 0x00, 0xC3)
$g = Get-Process FL_2027 -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $g) { Remove-Item $saved -ErrorAction SilentlyContinue; Log 'game not running'; exit 1 }
$h = [PM]::OpenProcess(0x1F0FFF, $false, $g.Id)
if ($h -eq [IntPtr]::Zero) { Log 'cannot open the game (not elevated?)'; exit 2 }
try {
  if ($Daemon) {
    $since = [datetime]$Since; $limit = (Get-Date).AddHours(3); $bridge = 'C:\Games\SP Football Life 2027\SiderAddons\bridge\result.json'; $hit = $false
    Log "waiting for the match end (after $($since.ToString('HH:mm:ss')))"
    while ((Get-Date) -lt $limit -and -not $g.HasExited) {
      $f = Get-Item $bridge -ErrorAction SilentlyContinue
      if ($f -and $f.LastWriteTime -gt $since) {
        try { if ((Get-Content $bridge -Raw | ConvertFrom-Json).reason -eq 'MatchEnd') { $hit = $true; break } } catch { $null = $_ }
      }
      Start-Sleep -Milliseconds 40
    }
    if (-not $hit) { exit 0 }
    $On = $true
  }
  if ($Off) {
    if (-not (Test-Path $saved)) { Log 'nothing to restore'; exit 0 }
    $s = Get-Content $saved -Raw | ConvertFrom-Json
    if ($s.pid -ne $g.Id) { Remove-Item $saved; Log 'the game was restarted since: nothing to restore'; exit 0 }
    [void][PM]::NtSuspendProcess($h)
    try { foreach ($p in $s.patches) { [PM]::Patch($h, [long]$p.address, [Convert]::FromBase64String($p.original)) } } finally { [void][PM]::NtResumeProcess($h) }
    Remove-Item $saved; Log "pad back on ($(@($s.patches).Count) function(s) restored)"; exit 0
  }
  if ($On) {
    $stamp = [guid]::NewGuid().ToString('N')
    $old = @()          # functions already muted in this game: their saved originals are kept, never read again
    if (Test-Path $saved) { $s = Get-Content $saved -Raw | ConvertFrom-Json; if ($s.pid -eq $g.Id) { $old = @($s.patches); $stamp = $s.stamp } }
    $patches = @(); $seen = @{}; foreach ($p in $old) { $seen[[long]$p.address] = $true }
    foreach ($m in ($g.Modules | Where-Object { $_.ModuleName -match '^xinput.*\.dll$' })) {
      $mine = [PM]::LoadLibraryEx($m.FileName, [IntPtr]::Zero, 1)          # mapped without running it, only to find the exports
      if ($mine -eq [IntPtr]::Zero) { Log "cannot map $($m.FileName)"; continue }
      foreach ($f in @([PM]::ByName($mine, 'XInputGetState'), [PM]::ByOrdinal($mine, [IntPtr]100))) {
        if ($f -eq [IntPtr]::Zero) { continue }
        $rva = $f.ToInt64() - $mine.ToInt64()
        if ($rva -lt 0 -or $rva -ge $m.ModuleMemorySize) { continue }       # forwarded to another module
        $a = $m.BaseAddress.ToInt64() + $rva
        if ($seen[$a]) { continue }; $seen[$a] = $true
        $patches += [pscustomobject]@{ module = $m.FileName; address = $a; original = [Convert]::ToBase64String([PM]::Read($h, $a, $stub.Length)) }
      }
    }
    if (-not $patches) { if ($old) { exit 0 }; Log 'no XInput function found in the game'; exit 3 }
    ([ordered]@{ pid = $g.Id; stamp = $stamp; patches = @($old) + $patches } | ConvertTo-Json -Depth 4) | Set-Content $saved -Encoding UTF8   # saved BEFORE writing
    [void][PM]::NtSuspendProcess($h)
    try { foreach ($p in $patches) { [PM]::Patch($h, $p.address, $stub) } } finally { [void][PM]::NtResumeProcess($h) }
    if (-not $old) { Start-Process powershell -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Watchdog', '-Stamp', $stamp }
    Log ("pad muted: " + (($patches | ForEach-Object { '{0}@{1:X}' -f (Split-Path $_.module -Leaf), $_.address }) -join ', ')); exit 0
  }
  Log 'use -On or -Off'
} finally { [void][PM]::CloseHandle($h) }
