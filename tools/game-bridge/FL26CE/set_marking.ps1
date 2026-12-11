# Puts "tight marking" on one opponent for the user's side, in the running game's memory, at the match menu (elevated).
#   set_marking.ps1 -SquadJson squad.json [-ProcessId <id>]      -ProcessId: another process (checking the script, no game)
# The squad file's user side has "mark": { place, name } (the opponent's formation place, 1-10) and "formation.places".
# Where it goes (HANDOFF_GAME_PLAN.md section 6): a tactic record starts with the formation (three versions of 11 positions and
# 11 depth/width pairs, as set_formations.ps1 wrote them), Defence1's {instruction, target} is 0x7C into it, and the other
# side's record is 0x248 further on (home first). Exit codes: 0 written or nothing asked | 1 not written
param([Parameter(Mandatory)][string]$SquadJson, [int]$ProcessId = 0)
$ErrorActionPreference = 'Stop'
function Log([string]$m) { "$((Get-Date).ToString('HH:mm:ss')) $m"; "$((Get-Date).ToString('yyyy-MM-dd HH:mm:ss')) $m" | Add-Content "$PSScriptRoot\set_marking.log" -Encoding UTF8 }

try {
  $sq = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json
  $side = [string]$sq.user_side
  $mark = $sq.$side.mark
  if (-not $mark) { exit 0 }
  $place = [int]$mark.place
  if ($place -lt 1 -or $place -gt 10) { throw "place $place is not an outfield place" }
  $places = @($sq.$side.formation.places)
  if ($places.Count -ne 11) { throw 'the squad file gives no formation for your side' }

  $version = New-Object byte[] 33
  for ($k = 0; $k -lt 11; $k++) { $version[$k] = [byte]$places[$k][0]; $version[11 + 2 * $k] = [byte]$places[$k][1]; $version[12 + 2 * $k] = [byte]$places[$k][2] }
  $pattern = [byte[]]($version + $version + $version)

  Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public class Marking {
  [StructLayout(LayoutKind.Sequential)] public struct MBI { public IntPtr Base, AllocBase; public uint AllocProtect; public ushort Partition; public IntPtr Size; public uint State, Protect, Type; }
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
  [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr read);
  [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr written);
  [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr a, out MBI m, IntPtr n);
  const int Between = 0x248, Slots = 0x6C, Defence1 = 0x7C, Chunk = 4 << 20;
  IntPtr h;
  public Marking(int pid) { h = OpenProcess(0x0438, false, pid); if (h == IntPtr.Zero) throw new Exception("cannot open process " + pid); }
  bool Read(long a, byte[] b, int n) { IntPtr got; return ReadProcessMemory(h, (IntPtr)a, b, (IntPtr)n, out got) && (long)got == n; }

  // a formation block, whosever it is: the keeper's position and spot, and three versions alike
  bool IsRecord(long a) {
    var b = new byte[99];
    if (!Read(a, b, 99) || b[0] != 0 || b[11] != 3 || b[12] != 52) return false;
    for (int i = 0; i < 33; i++) if (b[i] != b[33 + i] || b[i] != b[66 + i]) return false;
    return true;
  }
  // the four {instruction, target} slots read as such
  bool SaneSlots(long record) {
    var b = new byte[32];
    if (!Read(record + Slots, b, 32)) return false;
    for (int i = 0; i < 4; i++) if (BitConverter.ToUInt32(b, i * 8) > 63 || BitConverter.ToUInt32(b, i * 8 + 4) > 10) return false;
    return true;
  }
  public List<long> Records(byte[] pattern, bool home) {
    var found = new List<long>(); var buf = new byte[Chunk + 128]; long a = 0; MBI m;
    while (VirtualQueryEx(h, (IntPtr)a, out m, (IntPtr)Marshal.SizeOf(typeof(MBI))) != IntPtr.Zero) {
      long start = (long)m.Base, size = (long)m.Size; if (size <= 0) break;
      if (m.State == 0x1000 && (m.Protect & 0xCC) != 0 && (m.Protect & 0x100) == 0) {
        for (long o = 0; o < size; o += Chunk) {
          int own = (int)Math.Min(Chunk, size - o), len = (int)Math.Min(Chunk + 128, size - o);
          if (!Read(start + o, buf, len)) continue;
          for (int i = 0; i < own && i + pattern.Length <= len; i++) {
            if (buf[i + 11] != 3 || buf[i + 12] != 52 || buf[i] != 0) continue;
            int j = 0; while (j < pattern.Length && buf[i + j] == pattern[j]) j++;
            if (j != pattern.Length) continue;
            long record = start + o + i;
            if (IsRecord(record + (home ? Between : -Between)) && SaneSlots(record)) found.Add(record);
          }
        }
      }
      a = start + size; if (a >= 0x7FFFFFFF0000L) break;
    }
    return found;
  }
  public bool Set(long record, uint instruction, uint target) {
    var b = new byte[8]; BitConverter.GetBytes(instruction).CopyTo(b, 0); BitConverter.GetBytes(target).CopyTo(b, 4);
    IntPtr done; if (!WriteProcessMemory(h, (IntPtr)(record + Defence1), b, (IntPtr)8, out done)) return false;
    var back = new byte[8]; if (!Read(record + Defence1, back, 8)) return false;
    for (int i = 0; i < 8; i++) if (back[i] != b[i]) return false;
    return true;
  }
}
'@

  if (-not $ProcessId) { $game = Get-Process -Name 'FL_20*' -ErrorAction SilentlyContinue | Select-Object -First 1; if (-not $game) { throw 'the game is not running' }; $ProcessId = $game.Id }
  $t = Get-Date
  $m = New-Object Marking($ProcessId)
  $records = $m.Records($pattern, ($side -eq 'home'))
  # a team has three records, and the game keeps a second copy of them; many more would mean the wrong thing was matched
  if ($records.Count -eq 0) { throw 'your side''s tactics were not found in the game' }
  if ($records.Count -gt 24) { throw "$($records.Count) places look like your side's tactics: not writing" }
  $TightMarking = 14
  $written = @($records | Where-Object { $m.Set($_, $TightMarking, $place) }).Count
  if ($written -ne $records.Count) { throw "written to $written of $($records.Count) records only" }
  Log ("tight marking on $($mark.name) (their place $place): $written records, {0:N1} s: {1}" -f ((Get-Date) - $t).TotalSeconds, (($records | ForEach-Object { $_.ToString('X') }) -join ' '))
  exit 0
} catch {
  Log "marking not set: $($_.Exception.Message)"
  exit 1
}
