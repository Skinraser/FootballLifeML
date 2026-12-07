# Converts real_squads.lua (exported by two_clubs.lua) to the squad json format of run_match.ps1 -SquadJson.
param([string]$In = 'C:\Games\spfl26\FL26CE\real_squads.lua', [string]$Out = 'C:\Games\spfl26\FL26CE\squad_example.json')
$sides = @{}; $cur = ''
foreach ($l in Get-Content $In -Encoding UTF8) {
  if ($l -match '^  ([AB]) = \{ club = "([^"]*)"') { $cur = $Matches[1]; $sides[$cur] = [ordered]@{ name = $Matches[2]; players = @() } }
  elseif ($cur -and $l -match 'id = (\d+), pos = (\d+), name = "([^"]*)", short = "([^"]*)", abil = \{ ([\d,]+) \}') {
    $sides[$cur].players += [ordered]@{ id = [int]$Matches[1]; name = $Matches[3]; short = $Matches[4]; pos = [int]$Matches[2]; abil = [int[]]($Matches[5] -split ',') }
  }
}
$o = [ordered]@{ home = $sides['A']; away = $sides['B'] }
[IO.File]::WriteAllText($Out, ($o | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding($false)))
"written $Out : home $($sides['A'].players.Count) players, away $($sides['B'].players.Count) players"
