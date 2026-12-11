# The game's table files: 3 flag bytes, "WESYS", packed and plain length, zlib stream. Dot-sourced.
function Read-Wesys([string]$path) {
  $raw = [IO.File]::ReadAllBytes($path)
  $in = New-Object IO.MemoryStream($raw, 18, ($raw.Length - 18))
  $ds = New-Object IO.Compression.DeflateStream($in, [IO.Compression.CompressionMode]::Decompress)
  $out = New-Object IO.MemoryStream; $ds.CopyTo($out); $ds.Dispose()
  $plain = $out.ToArray()
  if ($plain.Length -ne [BitConverter]::ToUInt32($raw, 12)) { throw "$path did not unpack" }
  return @{ Flags = [byte[]]$raw[0..2]; Plain = $plain }
}
function Write-Wesys([string]$path, $table) {
  [byte[]]$plain = $table.Plain
  $packed = New-Object IO.MemoryStream
  $ds = New-Object IO.Compression.DeflateStream($packed, [IO.Compression.CompressionMode]::Compress, $true); $ds.Write($plain, 0, $plain.Length); $ds.Dispose()
  [uint32]$a = 1; [uint32]$b = 0
  foreach ($x in $plain) { $a = ($a + $x) % 65521; $b = ($b + $a) % 65521 }
  $adler = [BitConverter]::GetBytes([uint32]($b * 65536 + $a)); [Array]::Reverse($adler)
  $zlib = New-Object IO.MemoryStream
  $zlib.WriteByte(0x78); $zlib.WriteByte(0xDA); $body = $packed.ToArray(); $zlib.Write($body, 0, $body.Length); $zlib.Write($adler, 0, 4)
  $z = $zlib.ToArray()
  $file = New-Object IO.MemoryStream
  $file.Write($table.Flags, 0, 3); $magic = [Text.Encoding]::ASCII.GetBytes('WESYS'); $file.Write($magic, 0, 5)
  $file.Write([BitConverter]::GetBytes([uint32]$z.Length), 0, 4); $file.Write([BitConverter]::GetBytes([uint32]$plain.Length), 0, 4); $file.Write($z, 0, $z.Length)
  [IO.File]::WriteAllBytes($path, $file.ToArray())
}
