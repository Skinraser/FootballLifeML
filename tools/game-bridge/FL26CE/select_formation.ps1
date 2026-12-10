# Picks a club's formation in the game's own menus (match menu -> "План игры" -> "Готовые тактики" -> "Смена тактической схемы"),
# so the game plays the formation the career app chose. Dot-sourced by run_match.ps1, which has Send-Keys and Read-Region; the game
# has to be at the MATCH MENU, and is back there afterwards. Only the side the pad is given to can be changed (the other side plays
# the game's default, 4-3-3).
#   Select-GameFormation -Side home|away -Index <row in the game's list, 0 = first> -Name '4-2-3-1'
# Returns '' when the formation is set (checked by reading the label off the pitch), otherwise what went wrong.
# The game's list (a row each, no wrap-round): 0 4-3-3, 1 4-2-3-1, 2 4-1-4-1, 3 4-3-2-1, 4 4-2-2-2, 5 4-3-1-2, 6 4-2-1-3, 7 4-1-2-3,
# 8 3-2-4-1, 9 3-2-3-2, 10 3-3-2-2, 11 3-2-2-3, 12 5-2-2-1, 13 5-2-1-2, 14 5-3-2   (labels read off the lineup screen, 2026-12-07)

# a screen's heading: the red bar under the club names (left half for the home side's pad, right half for the away side's)
function Read-Heading([string]$shot) { (Read-Region $shot 100 118 450 34 $true 'ru') + ' | ' + (Read-Region $shot 820 118 450 34 $true 'ru') }
# the list shows four rows ("4-5-1 ( 4-2-3-1 )"); after Up x16 and Down x index the cursor is on row min(index, 3). True when that row names the formation
function Test-ListRow([string]$shot, [int]$index, [string]$name) {
  $y0 = 678 + 35 * [math]::Min($index, 3)
  foreach ($dy in 0, -6, 6, -12, 12) {
    $txt = (Read-Region $shot 825 ($y0 + $dy) 300 36 $false 'en-US') + ' ' + (Read-Region $shot 105 ($y0 + $dy) 300 36 $false 'en-US')      # the away side's list is on the right half, the home side's on the left
    if (($txt -replace '\s', '') -match [regex]::Escape("($name)")) { return $true }
  }
  return $false
}# the tile in the middle of the match menu's row is the one in focus
function Read-FocusedTab([string]$shot) { Read-Region $shot 680 760 240 40 $false 'ru' }

# waits (screens load for a few seconds) until the heading matches; returns the last screenshot, or $null
function Wait-Heading([string]$rx, [int]$tries = 8) {
  for ($i = 0; $i -lt $tries; $i++) { $shot = Send-Keys '' 900; if ((Read-Heading $shot) -match $rx) { return $shot } }
  return $null
}
function Select-GameFormation([string]$Side, [int]$Index, [string]$Name) {
  try {
    # 1. the "План игры" tile
    $shot = Send-Keys '' 600
    if ((Read-Heading $shot) -match '(?i)план|игры|готов|тактик|смен|схем') { $shot = Send-Keys 'Esc' 2500 }      # left in a sub-menu by an earlier try: one step back
    $found = $false
    for ($round = 0; $round -lt 2 -and -not $found; $round++) {
      for ($i = 0; $i -lt 8; $i++) {
        $tab = Read-FocusedTab $shot
        if ($tab -match '(?i)план|игры') { $found = $true; break }
        $shot = Send-Keys 'Right' 700
      }
      if (-not $found) { $shot = Send-Keys ((1..12 | ForEach-Object { 'Left' }) -join ',') 120 }
    }
    if (-not $found) { return 'the "Game plan" tile of the match menu was not found' }
    $null = Send-Keys 'Enter' 2500
    if (-not (Wait-Heading '(?i)план|игры')) { return 'the game plan screen did not open' }
    Start-Sleep -Seconds 2                                 # the tiles come up after the heading
    # 2. "Готовые тактики" is the second tile: its caption shows when it is in focus
    $shot = $null
    for ($i = 0; $i -lt 4; $i++) {
      $shot = Send-Keys 'Right' 1500
      if ((Read-Region $shot 830 770 660 46 $true 'ru') -match '(?i)готов|тактик') { break }
    }
    $null = Send-Keys 'Enter' 2500
    if (-not (Wait-Heading '(?i)готов|тактик')) { Send-Keys 'Esc,Esc' 1500 | Out-Null; return 'the ready tactics screen did not open' }
    # 3. "Смена тактической схемы" is its first row
    $null = Send-Keys 'Enter' 2500
    if (-not (Wait-Heading '(?i)смен|схем')) { Send-Keys 'Esc,Esc,Esc' 1500 | Out-Null; return 'the tactical scheme list did not open' }
    # the list ends at both ends: all the way up, then down to the row
    $keys = @((1..16 | ForEach-Object { 'Up' }) + @(if ($Index -gt 0) { 1..$Index | ForEach-Object { 'Down' } }))
    $null = Send-Keys ($keys -join ',') 160
    Start-Sleep -Milliseconds 1200
    $shot = Send-Keys '' 600
    if (-not (Test-ListRow $shot $Index $Name)) { Send-Keys 'Esc,Esc,Esc' 1500 | Out-Null; return "the list row at the cursor is not '$Name'" }
    $null = Send-Keys 'Enter' 2500
    $shot = Send-Keys '' 800
    $stillList = (Read-Heading $shot) -match '(?i)смен|схем'
    # 4. back to the match menu
    $null = Send-Keys 'Esc' 2000
    $null = Send-Keys 'Esc' 2500
    $shot = Send-Keys '' 800
    $tab = Read-FocusedTab $shot
    if ($stillList) { return 'the list was still open after confirming' }
    if ($tab -notmatch '(?i)план|игры') { return "back out of the menus, the match menu shows '$tab' in focus" }
    return ''
  } catch { return 'formation selection failed: ' + $_.Exception.Message }
}