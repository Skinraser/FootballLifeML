# DISCOVERY (one-off): finds the formation field by diffing the game's whole writable memory across formation changes made by hand.
# Attaches to the running game (needs an ELEVATED process). Takes a snapshot each time a signal file appears in discover\ :
#   m1 (formation X), m1b (the same, a while later: shows what changes by itself), m2 (formation Y), m3 (formation Z); 'mdone' ends it.
# Snapshots are discover\mem_<name>.bin (several GB each); the candidates are listed by discover_memdiff_report.ps1 (not elevated).
param([string]$RunnerDir = 'C:\Games\spfl26\FL26CE')
$ErrorActionPreference = 'Stop'
$out = Join-Path $RunnerDir 'discover'; $log = Join-Path $out 'memlog.txt'
function L($m) { Add-Content -Path $log -Value ("{0} {1}" -f (Get-Date -f HH:mm:ss), $m) -Encoding UTF8 }
Add-Type -CompilerParameters (New-Object System.CodeDom.Compiler.CompilerParameters -Property @{ CompilerOptions = '/unsafe' }) -TypeDefinition @'
using System; using System.IO; using System.Runtime.InteropServices;
public class Mem {
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, int p);
  [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, int n, out IntPtr r);
  [StructLayout(LayoutKind.Sequential)] struct MBI { public IntPtr Base, AllocBase; public uint AllocProt; public IntPtr Size; public uint State, Prot, Type; }
  [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr a, out MBI m, IntPtr len);
  // file: repeated { long base, long size, bytes }
  public static long Dump(int pid, string path) {
    IntPtr h = OpenProcess(0x10 | 0x400, false, pid); long addr = 0, total = 0; MBI m; int chunk = 4 << 20; byte[] buf = new byte[chunk];
    using (var fs = new BufferedStream(new FileStream(path, FileMode.Create), 1 << 22)) using (var bw = new BinaryWriter(fs)) {
      while (VirtualQueryEx(h, (IntPtr)addr, out m, (IntPtr)Marshal.SizeOf(typeof(MBI))) != IntPtr.Zero) {
        long b0 = (long)m.Base, sz = (long)m.Size; addr = b0 + sz; if (sz <= 0) break;
        bool w = (m.Prot & 0x04) != 0 || (m.Prot & 0x08) != 0 || (m.Prot & 0x40) != 0 || (m.Prot & 0x80) != 0;
        if (m.State != 0x1000 || !w || (m.Prot & 0x100) != 0 || m.Type != 0x20000) continue;   // private memory only
        for (long off = 0; off < sz; off += chunk) {
          int n = (int)Math.Min(chunk, sz - off); IntPtr rd;
          if (!ReadProcessMemory(h, (IntPtr)(b0 + off), buf, n, out rd) || (int)rd != n) continue;
          bw.Write(b0 + off); bw.Write((long)n); bw.Write(buf, 0, n); total += n;
        }
      }
    }
    return total;
  }
}
'@
$g = Get-Process -Name 'FL_2027' -ErrorAction Stop | Select-Object -First 1
Get-ChildItem $out -Filter 'mem_*.bin' | Remove-Item -Force -ErrorAction SilentlyContinue
Get-ChildItem $out -Filter 'm*' -File | Where-Object { $_.Name -match '^(m1|m1b|m2|m3|mdone)$' } | Remove-Item -Force
L "attached to FL_2027 $($g.Id); waiting for m1 / m1b / m2 / m3 / mdone"
$deadline = (Get-Date).AddMinutes(60)
while ((Get-Date) -lt $deadline) {
  if (Test-Path (Join-Path $out 'mdone')) { L 'mdone'; break }
  foreach ($t in 'm1', 'm1b', 'm2', 'm3') {
    $f = Join-Path $out $t; $o = Join-Path $out "mem_$t.bin"
    if ((Test-Path $f) -and -not (Test-Path $o)) { $t0 = Get-Date; $n = [Mem]::Dump($g.Id, $o); L ("snapshot $t : {0:N0} MB in {1:N1} s" -f ($n / 1MB), ((Get-Date) - $t0).TotalSeconds) }
  }
  if (-not (Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue)) { L 'the game was closed'; break }
  Start-Sleep -Milliseconds 500
}
L 'end'
